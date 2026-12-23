# DigiTeam Valheim mods

The source code of DigiTeam's BepInEx mods for Valheim, open source under the GPLv3. Download the mods from
their official pages: [Thunderstore](https://thunderstore.io/c/valheim/p/DigiTeam/) or
[Hexium](https://valheim.hexium.gg) (team DigiTeam). Questions, bugs and ideas:
[our Discord](https://discord.gg/haSwxPa9GU).

## What is here
- `combined/`: the combined mods, each one plugin with many sub-mods that can be switched on and off in F1
  ("0 - Sub-mods"): Crafting and Automation (`DigiCrafting`), Building Tweaks (`DigiBuilding`), Combat and Loot
  (`DigiCombat`), Epic Loot Addons (`DigiEpicLoot`), World and Performance (`DigiWorld`), Inventory and QoL (`DigiQoL`).
  Each sub-mod lives in `Modules/<Name>/`; its file header says what it does and why.
- `standalone/`: Auto Map Pins (`DigiMapPins`), Planting Tools (`DigiPlanting`), Portal List (`DigiPortalList`),
  Ultimate Builder (`DigiCreative`).
- `core/`: code shared by the mods (`DigiCore`: the sub-mod switches and settings; `DigiShared`, `DigiStorage`).

## Building
.NET SDK 8 and a Valheim install with BepInEx. Each project expects the game in its `ValheimDir`
(`C:\Program Files (x86)\Steam\steamapps\common\Valheim`); Epic Loot Addons also needs Epic Loot 0.16.3 in the
game's `BepInEx\plugins`. Then `dotnet build -c Release` in a mod's folder.

## Contributing
Pull requests and issues are welcome. This repository is an export of our main source, so accepted changes are ported by
hand, tested in the game and credited in the changelog. Maintained by [Digi4269](https://github.com/Digi4269).

## License
[GNU General Public License v3.0](LICENSE): you may use, change and share this code. If you share your version, share its
source under the same license and keep the copyright notices. [COPYRIGHT.md](COPYRIGHT.md) adds the permission to combine
it with Valheim and other mods. Some pictures and one sub-mod come from others, under their own licenses:
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
