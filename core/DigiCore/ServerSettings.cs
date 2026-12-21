// Server-wide settings: a sub-mod marks some of its settings with ServerWide(...) (DigiModule) and reads them with
// ServerSettings.Get(entry). On a client connected to a server that runs the same sub-mod, Get gives the SERVER's value
// (the player's own value stays in their config, unused while connected); in single player, on the host and on a server
// without the sub-mod it gives the player's own value. First for Recycle Tab's share of materials and Epic Loot Fixes'
// Weightless on shoulder items (2026-12-02, Anna-Drea's server: players got around its portal rules).
// How: one routed RPC per sub-mod, named by the sub-mod's own ID (the same in a combined mod and its Hexium single, so a
// server with one and a client with the other still match). The client asks right after it joined (ZNet.RPC_PeerInfo
// adds the server to the routed RPC on both sides); the server answers the asker, and sends to everybody when one of the
// settings changes. Values travel as BepInEx's own text form, named "<section without the sub-mod's name>/<key>".
// DigiCore is compiled into every plugin DLL, so this class (and its patches) exists once per DLL: fine, each sub-mod's
// RPC is its own. ZRoutedRpc.Register throws on a name it already has (a sub-mod switched off and on, a hot reload):
// the old handler is taken out first.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace DigiCore
{
    public static class ServerSettings
    {
        private sealed class Group
        {
            public string Owner, Rpc;
            public ManualLogSource Log;
            public readonly List<KeyValuePair<string, ConfigEntryBase>> Entries = new List<KeyValuePair<string, ConfigEntryBase>>();
            public readonly HashSet<ConfigFile> Files = new HashSet<ConfigFile>();
        }

        private const int Ask = 0, Values = 1;
        private static readonly Dictionary<string, Group> Groups = new Dictionary<string, Group>();
        // The server's values, only while this game is a client of a server that sent them.
        private static readonly Dictionary<ConfigEntryBase, object> Remote = new Dictionary<ConfigEntryBase, object>();
        private static readonly System.Reflection.FieldInfo FunctionsField = AccessTools.Field(typeof(ZRoutedRpc), "m_functions");
        private static Harmony _harmony;

        private static IDictionary Functions(ZRoutedRpc rpc) => FunctionsField?.GetValue(rpc) as IDictionary;

        // The value that counts: the server's while connected to one that sent it, else the player's own.
        public static T Get<T>(ConfigEntry<T> entry)
        {
            if (entry == null) return default(T);
            return Remote.Count > 0 && Remote.TryGetValue(entry, out var value) && value is T typed && IsClient() ? typed : entry.Value;
        }

        // True while the server's value is used for this setting (for a hint in the mod's own window).
        public static bool FromServer(ConfigEntryBase entry) => entry != null && Remote.ContainsKey(entry) && IsClient();

        private static bool IsClient() => ZNet.instance != null && !ZNet.instance.IsServer();

        internal static void Add(string owner, ManualLogSource log, string name, ConfigEntryBase entry)
        {
            if (string.IsNullOrEmpty(owner) || entry == null) return;
            if (!Groups.TryGetValue(owner, out var group))
            {
                group = new Group { Owner = owner, Rpc = "DigiServerSettings " + owner, Log = log };
                Groups[owner] = group;
            }
            if (group.Entries.Any(e => e.Value == entry)) return;
            group.Entries.Add(new KeyValuePair<string, ConfigEntryBase>(name, entry));
            if (group.Files.Add(entry.ConfigFile))
            {
                entry.ConfigFile.SettingChanged += Changed;
                entry.ConfigFile.ConfigReloaded += Reloaded;
            }
            Patch();
            Register(group);
            // Switched on in a running game as a client: ask now (the join already went by).
            if (IsClient() && ZNet.instance.GetServerPeer() != null) Send(group, Ask, 0L);
        }

        // The sub-mod is switched off or unloaded: its settings are its own again, its RPC goes.
        internal static void Remove(string owner)
        {
            if (owner == null || !Groups.TryGetValue(owner, out var group)) return;
            Groups.Remove(owner);
            foreach (var pair in group.Entries) Remote.Remove(pair.Value);
            foreach (var file in group.Files)
                if (!Groups.Values.Any(g => g.Files.Contains(file)))
                {
                    file.SettingChanged -= Changed;
                    file.ConfigReloaded -= Reloaded;
                }
            if (ZRoutedRpc.instance != null) Functions(ZRoutedRpc.instance)?.Remove(group.Rpc.GetStableHashCode());
            if (Groups.Count == 0)
            {
                try { _harmony?.UnpatchSelf(); }
                catch (Exception e) { group.Log?.LogWarning("Server-wide settings, unpatch: " + e.Message); }
                _harmony = null;
            }
        }

        private static void Patch()
        {
            if (_harmony != null) return;
            _harmony = new Harmony("digi.serversettings." + Guid.NewGuid().ToString("N"));
            _harmony.Patch(AccessTools.Method(typeof(ZNet), "Awake"), postfix: new HarmonyMethod(typeof(ServerSettings), nameof(ZNetAwake)));
            _harmony.Patch(AccessTools.Method(typeof(ZNet), "RPC_PeerInfo"), postfix: new HarmonyMethod(typeof(ServerSettings), nameof(Joined)));
        }

        // A new game or connection: no server values yet; the RPCs go into the new ZRoutedRpc.
        private static void ZNetAwake()
        {
            Remote.Clear();
            foreach (var group in Groups.Values.ToList()) Register(group);
        }

        // Runs on both sides; only the client asks (the server's peer was just added to the routed RPC).
        private static void Joined()
        {
            if (!IsClient() || ZNet.instance.GetServerPeer() == null) return;
            foreach (var group in Groups.Values.ToList()) Send(group, Ask, 0L);
        }

        private static void Register(Group group)
        {
            var rpc = ZRoutedRpc.instance;
            if (rpc == null) return;
            Functions(rpc)?.Remove(group.Rpc.GetStableHashCode());
            rpc.Register<ZPackage>(group.Rpc, (sender, package) => Receive(group, sender, package));
        }

        // target 0: the server (Ask) or everybody (Values).
        private static void Send(Group group, int kind, long target)
        {
            var rpc = ZRoutedRpc.instance;
            if (rpc == null) return;
            var package = new ZPackage();
            package.Write(kind);
            if (kind == Values)
            {
                package.Write(group.Entries.Count);
                foreach (var pair in group.Entries)
                {
                    package.Write(pair.Key);
                    package.Write(pair.Value.GetSerializedValue());
                }
            }
            if (kind == Ask) rpc.InvokeRoutedRPC(group.Rpc, package); // to the server
            else rpc.InvokeRoutedRPC(target, group.Rpc, package);
        }

        private static void Receive(Group group, long sender, ZPackage package)
        {
            try
            {
                if (!Groups.TryGetValue(group.Owner, out var current) || current != group || ZNet.instance == null) return;
                var kind = package.ReadInt();
                if (kind == Ask)
                {
                    if (ZNet.instance.IsServer()) Send(group, Values, sender);
                    return;
                }
                if (kind != Values || !IsClient()) return;
                var count = package.ReadInt();
                var told = new List<string>();
                for (var i = 0; i < count; i++)
                {
                    var name = package.ReadString();
                    var text = package.ReadString();
                    var entry = group.Entries.FirstOrDefault(e => e.Key == name).Value;
                    if (entry == null) continue; // a setting this version does not have
                    var value = TomlTypeConverter.ConvertToValue(text, entry.SettingType);
                    var range = entry.Description?.AcceptableValues;
                    if (range != null && !range.IsValid(value)) value = range.Clamp(value);
                    Remote[entry] = value;
                    told.Add(name + " = " + text);
                }
                if (told.Count > 0) group.Log?.LogInfo("The server's settings count here: " + string.Join(", ", told));
            }
            catch (Exception e)
            {
                group.Log?.LogWarning("Could not read the server's settings: " + e.Message);
            }
        }

        // The server (or host) changed one: everybody gets the group's values again.
        private static void Changed(object sender, SettingChangedEventArgs args)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || args?.ChangedSetting == null) return;
            foreach (var group in Groups.Values.ToList())
                if (group.Entries.Any(e => e.Value == args.ChangedSetting)) Send(group, Values, ZRoutedRpc.Everybody);
        }

        private static void Reloaded(object sender, EventArgs args)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
            foreach (var group in Groups.Values.ToList())
                if (group.Files.Contains(sender as ConfigFile)) Send(group, Values, ZRoutedRpc.Everybody);
        }
    }
}
