// Epic Loot Fixes, no Weightless on shoulder items: Epic Loot lets capes and backpacks (Adventure Backpacks sit in the
// shoulder slot) roll "Weightless", and a weightless backpack carries any amount for free (Anna-Drea, 2026-12-02). With
// the switch on (default) the effect is not allowed on a shoulder item: it is left out of the Enchant and Augment lists,
// loot rolls, shard and rune sockets and the effects carried into a crafted item. Items that already have it keep it.
// Done in the requirement check every effect goes through (MagicItemEffectRequirements.CheckRequirements, the one with
// "out RequirementFailure"; Epic Loot 0.16 added a parameter at the end, so it is found by that out parameter). Every
// effect caller passes the effect's type there (the effect definition, sockets, crafting carry-over).
// Server-wide (DigiCore ServerSettings): on a server with this sub-mod the server's switch counts for every player.
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using EpicLoot;
using HarmonyLib;

namespace EpicLootFixes
{
    internal static class ShoulderWeightless
    {
        private const string Weightless = "Weightless"; // MagicEffectType.Weightless
        private static ConfigEntry<bool> _blocked;

        internal static ConfigEntry<bool> Bind(DigiCore.ModuleConfig config)
        {
            _blocked = config.Bind("Weightless", "No Weightless on shoulder items", true,
                "Capes and backpacks (Adventure Backpacks) cannot get the Weightless enchantment: it is not in the Enchant " +
                "or Augment lists, loot does not roll it, and no shard or rune puts it on them. Items that already have it " +
                "keep it. Off: Epic Loot's own rules. Server-wide: on a server with this mod the server's value counts " +
                "for every player.");
            return _blocked;
        }

        internal static void Patch(Harmony harmony, ManualLogSource log)
        {
            var target = AccessTools.GetDeclaredMethods(typeof(MagicItemEffectRequirements)).FirstOrDefault(m =>
                m.Name == "CheckRequirements" && m.GetParameters().Any(p => p.ParameterType == typeof(RequirementFailure).MakeByRefType()));
            // The postfix takes its arguments by name: all three must still be there.
            var names = target?.GetParameters().Select(p => p.Name).ToList();
            if (names != null && names.Contains("itemData") && names.Contains("failure") && names.Contains("magicEffectType"))
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(ShoulderWeightless), nameof(NotOnShoulders)));
            else
                log.LogWarning("No Weightless on shoulder items is off: this Epic Loot version has no effect requirement check we know.");
        }

        private static void NotOnShoulders(ItemDrop.ItemData itemData, string magicEffectType, ref bool __result, ref RequirementFailure failure)
        {
            if (!__result || magicEffectType != Weightless || itemData?.m_shared == null ||
                itemData.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Shoulder || !DigiCore.ServerSettings.Get(_blocked)) return;
            __result = false;
            failure = RequirementFailure.ItemTypeNotAllowed;
        }
    }
}
