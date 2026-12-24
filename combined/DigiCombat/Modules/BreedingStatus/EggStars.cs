// Breeding Status, egg stars (Star Level System): with its setting "EggLevelDeterminedByItemQuality" on, a hatchling
// should get its egg's quality as its level, but in Star Level System 1.37.1 that level gets lost: the hatchling's own
// Awake already queued a setup without a level, and the queue (CreatureSetupQueue.Enqueue) drops the egg's second request
// for the same creature. The chick then rolled random stars, or had none with "TamesSkipRandomLevelRoll" on (Anna-Drea,
// 2026-12-24). This writes the egg's level on the hatchling just before, where that first setup reads it (a saved level
// counts as rolled): what Star Level System itself does for live-born young. It decides nothing else: with its setting
// off, or for creatures without a saved level already, everything stays as Star Level System does it.
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace BreedingStatus
{
    internal static class EggStars
    {
        private const string StarLevelSystemGuid = "MidnightsFX.StarLevelSystem";

        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<bool> _byQuality; // Star Level System's own setting (it keeps the server's value in it)

        private static readonly AccessTools.FieldRef<EggGrow, ItemDrop> EggItem = AccessTools.FieldRefAccess<EggGrow, ItemDrop>("m_item");
        private static readonly AccessTools.FieldRef<Character, ZNetView> View = AccessTools.FieldRefAccess<Character, ZNetView>("m_nview");
        private static readonly AccessTools.FieldRef<Character, int> Level = AccessTools.FieldRefAccess<Character, int>("m_level");

        internal static void Bind(DigiCore.ModuleConfig config)
        {
            _enabled = config.Bind("General", "Eggs pass on their stars", true,
                "With Star Level System and its setting EggLevelDeterminedByItemQuality on: a chick or asksvin hatchling really gets " +
                "its egg's stars (an egg of quality 6 = 5 stars). Star Level System 1.37.1 loses them. Does nothing without that mod.");
        }

        internal static void Patch(Harmony harmony, ManualLogSource log)
        {
            if (!Chainloader.PluginInfos.ContainsKey(StarLevelSystemGuid)) return;
            _byQuality = AccessTools.Field(AccessTools.TypeByName("StarLevelSystem.common.ValConfig"), "EggLevelDeterminedByItemQuality")
                ?.GetValue(null) as ConfigEntry<bool>;
            var hatch = AccessTools.Method(AccessTools.TypeByName("StarLevelSystem.modules.LevelSystem.LevelPatches+SetChildLevel"),
                "ControlEggSpawnLevelInheritance", new[] { typeof(Character), typeof(EggGrow) });
            if (_byQuality == null || hatch == null)
            {
                log.LogInfo("Eggs pass on their stars: off, this Star Level System handles eggs in another way.");
                return;
            }
            harmony.Patch(hatch, prefix: new HarmonyMethod(typeof(EggStars).GetMethod(nameof(BeforeHatch), BindingFlags.NonPublic | BindingFlags.Static)));
        }

        // By position: the hatchling, the egg.
        private static void BeforeHatch(Character __0, EggGrow __1)
        {
            if (!_enabled.Value || !_byQuality.Value || __0 == null || __1 == null) return;
            var quality = EggItem(__1)?.m_itemData?.m_quality ?? 0;
            var view = View(__0);
            if (quality < 1 || view == null || !view.IsValid() || !view.IsOwner()) return;
            var zdo = view.GetZDO();
            if (zdo.GetInt(ZDOVars.s_level) > 0) return; // already has its level
            zdo.Set(ZDOVars.s_level, quality);
            Level(__0) = quality;
        }
    }
}
