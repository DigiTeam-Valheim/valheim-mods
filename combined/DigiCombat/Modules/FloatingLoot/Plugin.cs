// Dropped items float on water instead of sinking, using the same floating behaviour as wood.
// Kept light: items that appear far above any water (mountains, inland) do not get it, since each floating item costs
// a little physics work every frame. Excluded items keep sinking.
// Only real items in the world (2026-12-21: sea animals floated and glitched, a player's report). ItemDrop.Awake also runs
// when a mod clones an item prefab to build something new (Jotunn clones with networking off); the float added to such a
// clone stayed on the mod's prefab, and a sea creature made from it floated forever. Now only an object with a live
// network ID (a real drop, saved or new) gets it, and never one with creature parts (Character, AI, Fish, tameable).
// The game updates every float in one loop (MonoUpdaters.FixedUpdate) BEFORE ships, fish, creature AI and characters, with
// no error catching: one float that throws (its collider gone after we added it, e.g. a model swapped by another mod) skips
// all of those for that physics step, every step. That fits KursatK1's report (vanilla fish half out of the water, sea
// serpents glitching 50 m up, fine with Floating Loot off). So our floats look their collider up again when it is gone,
// remove themselves when there is none, and an error from one of ours is caught (logged once with the item's name) instead
// of breaking the loop.
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace FloatingLoot
{
    public class Plugin : DigiCore.DigiModule
    {
        public const string Guid = "digi.valheim.floatingloot";
        public const string Name = "Digi's Floating Loot";
        public const string Version = "1.0.1";

        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<string> _excluded;
        private static ConfigEntry<float> _maxHeight;
        private static HashSet<string> _excludedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static Floating _template;
        private static readonly HashSet<int> Ours = new HashSet<int>(); // instance IDs of the floats this mod added
        private static readonly HashSet<string> Reported = new HashSet<string>();
        private static readonly AccessTools.FieldRef<Floating, Collider> FloatCollider = AccessTools.FieldRefAccess<Floating, Collider>("m_collider");

        // The plugin ID changed from pieter.valheim.* to digi.valheim.*: carry the old settings file over once.
        private void MigrateConfig()
        {
            var old = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, Guid.Replace("digi.valheim.", "pieter.valheim.") + ".cfg");
            if (System.IO.File.Exists(Config.ConfigFilePath) || !System.IO.File.Exists(old)) return;
            System.IO.File.Copy(old, Config.ConfigFilePath);
            Config.Reload();
        }


        private void Awake()
        {
            MigrateConfig();
            _enabled = Config.Bind("General", "Enabled", true, "Dropped items float on water instead of sinking (items dropped after you turn it on).");
            _excluded = Config.Bind("General", "Excluded items", "",
                "Items that should still sink, comma-separated, by their internal name (the one the spawn console command uses), e.g. \"Coins, IronScrap\".");
            _maxHeight = Config.Bind("General", "Max height above water (m)", 50f,
                new ConfigDescription("Items that drop higher than this above sea level do not float (they will not reach water anyway; saves performance). 0 = all items float.", new AcceptableValueRange<float>(0f, 500f)));
            _excluded.SettingChanged += (_, __) => ParseExcluded();
            ParseExcluded();
            Log = Logger;
            PatchModule(typeof(Plugin));
        }

        private static void ParseExcluded() =>
            _excludedSet = new HashSet<string>((_excluded.Value ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0),
                StringComparer.OrdinalIgnoreCase);

        [HarmonyPatch(typeof(ItemDrop), "Awake")]
        [HarmonyPrefix]
        private static void ItemAwake(ItemDrop __instance)
        {
            if (!_enabled.Value) return;
            var go = __instance.gameObject;
            if (go.GetComponent<Floating>() != null || go.GetComponent<IWaterInteractable>() != null) return;
            if (go.GetComponent<Rigidbody>() == null || go.GetComponentInChildren<Collider>() == null) return;
            var view = go.GetComponent<ZNetView>();
            if (view == null || !view.IsValid()) return; // a prefab being cloned, not an item in the world
            if (go.GetComponent<Character>() != null || go.GetComponent<BaseAI>() != null || go.GetComponent<Fish>() != null ||
                go.GetComponent<Tameable>() != null) return;
            // Only what the game lists as an item (the same lookup ItemDrop.Awake does): another mod's decorative sea life or
            // props built with an ItemDrop are not in that list (KursatK1's "non-interactable fishes", 2026-12-21).
            var prefabName = Utils.GetPrefabName(go);
            if (ObjectDB.instance == null || ObjectDB.instance.GetItemPrefab(prefabName) == null) return;
            if (_excludedSet.Count > 0 && _excludedSet.Contains(prefabName)) return;
            // Measured against sea level (all oceans, lakes and rivers share it), so items on a dock or shore qualify.
            if (_maxHeight.Value > 0f && ZoneSystem.instance != null &&
                go.transform.position.y - ZoneSystem.instance.m_waterLevel > _maxHeight.Value) return;

            var floating = go.AddComponent<Floating>();
            Ours.Add(floating.GetInstanceID());
            var template = Template();
            if (template == null) return;
            floating.m_waterLevelOffset = template.m_waterLevelOffset;
            floating.m_forceDistance = template.m_forceDistance;
            floating.m_force = template.m_force;
            floating.m_balanceForceFraction = template.m_balanceForceFraction;
            floating.m_damping = template.m_damping;
            floating.m_impactEffects = template.m_impactEffects;
        }

        // Before each float update: a float of ours whose collider is gone looks it up again, or stops floating.
        [HarmonyPatch(typeof(Floating), "CustomFixedUpdate")]
        [HarmonyPrefix]
        private static bool KeepCollider(Floating __instance)
        {
            if (FloatCollider(__instance) != null || !Ours.Contains(__instance.GetInstanceID())) return true;
            var collider = __instance.GetComponentInChildren<Collider>();
            if (collider != null)
            {
                FloatCollider(__instance) = collider;
                return true;
            }
            Stop(__instance, "its collider is gone");
            return false;
        }

        // An error from one of our floats ends there: the game's loop goes on with ships, fish and creatures.
        [HarmonyPatch(typeof(Floating), "CustomFixedUpdate")]
        [HarmonyFinalizer]
        private static Exception CatchOurs(Floating __instance, Exception __exception)
        {
            if (__exception == null || __instance == null || !Ours.Contains(__instance.GetInstanceID())) return __exception;
            Stop(__instance, __exception.GetType().Name + ": " + __exception.Message);
            return null;
        }

        private static void Stop(Floating floating, string why)
        {
            Ours.Remove(floating.GetInstanceID());
            var name = floating != null ? Utils.GetPrefabName(floating.gameObject) : "?";
            if (Reported.Add(name)) Log?.LogWarning($"Floating Loot: {name} stops floating ({why}).");
            if (floating != null) UnityEngine.Object.Destroy(floating);
        }

        private static BepInEx.Logging.ManualLogSource Log;

        // Wood's floating settings, or any item's that floats in vanilla.
        private static Floating Template()
        {
            if (_template != null || ObjectDB.instance == null) return _template;
            var wood = ObjectDB.instance.GetItemPrefab("Wood");
            if (wood != null && wood.TryGetComponent(out _template)) return _template;
            foreach (var item in ObjectDB.instance.m_items)
                if (item != null && item.TryGetComponent(out _template)) return _template;
            return null;
        }
    }
}
