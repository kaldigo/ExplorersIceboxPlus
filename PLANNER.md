# Explorer's Icebox planner

Modified 2026-12-15. [Publisher feed](https://raw.githubusercontent.com/LeontopodiumNivale14/MyDalamudPlugins/main/pluginmaster.json) lists 1.0.0.0. This fork uses [upstream a71380e](https://github.com/LeontopodiumNivale14/Explorers-Icebox/tree/a71380ec2660125bff9ab6c0df3465dcef56bef7), version 1.1.0.3, Dalamud API 15. See [AGPL](LICENSE.md).

## Use

Install Explorer's Icebox from the [Dalamud feed](https://raw.githubusercontent.com/kaldigo/DalamudPlugins/main/pluginmaster.json) alongside vnavmesh. This build uses the original ExplorersIcebox ID, settings and commands. Use one source at a time. If you installed the retired Plus build, disable it first. Its separate settings are left untouched. On your own island open `/icebox` or `/explorersicebox`.

* **Stockpile** defaults to 200 per material including seeds. Clear Use to exclude an item. Set an override from 0 to 999 or enter -1 to inherit the global target.
* **Progression** defaults to currently obtainable materials for all unpaid steps. Full shows locked and manual items too. Next selects the earliest unpaid step with a material cost. Expand Remaining work to choose a landmark per empty plot. The defaults are Windmill, Tree Fort, Bathhouse, Windmill and Tree Fort. Select only designs you intend to unlock.
* Start queues one built-in lap. Stop cancels it. Both modes bypass selling, maximum loops and repeat settings. A stalled lap, missing navigation, or no reachable deficits stops the run. Restart after unlocking more. Crafting, construction, quests, XP, currency and granary expeditions remain manual.

## Mapping v1, ranks 1–20

[Progression.cs](ExplorersIcebox/Planner/Progression.cs) maps the [rank order and Pathfinder fees](https://ffxiv.consolegameswiki.com/wiki/Island_Progression) onto the installed Lumina sheets. MJIProgress supplies ten vision titles and objectives. The seven AktKua quests have manual objectives. Their building and craft prerequisites are charged once under the relevant island steps. Tutorial seed, capture and feed supplies have no extra fixed gathering charge. Repeatable consumables and optional rebuilds are excluded. Full includes both automation tool sets, all four workshops and two granaries at V, cabin V, and five landmark slots.

* MJIRecipe → MJIRecipeMaterial → MJIItemPouch resolves 19 permanent crafts. MJIBuilding and MJILandmark use pouch indices directly. Pouch zero is palm leaf. MJIFarmPastureRank rank data Unknown1 gives expansion fees. MJIVillageDevelopment Unknown6 links builder keys to paid stages.
* Completion uses island key flags, development, facility levels, landmark IDs, vision and quest progress. Workshop/granary levels are zero-based on occupied plots. The planner cross-checks occupied levels against appearances and MJIBuilding plot models, including paid construction. Progression shows paid tiers highest first. Hover over that line for the raw granary and model readings.
* MJIGatheringItem Unknown0 → MJIGatheringTool Unknown0 selects key flags. The permanent hatchet anchors the first bit. Care eligibility or active care also counts after handing in the respective worker tools. Pouch visibility does not determine whether an item can be gathered. Flight uses the zone flag or active flight, with rank 10 and quest 4645 as a fallback. Mount, [diving](https://ffxiv.consolegameswiki.com/wiki/In_Soroban_We_Trust) (2484), Mountain Hollow (progress 35) and Mother Lode (42) also gate routes.
* The scheduler estimates useful units per second over repeat batches. It uses path distance at 6/10/20 yalms per second on foot, mounted or flying, 2.5 seconds per node and 8 seconds for a return. These are estimates. It re-reads inventory after each lap.

## Checks

Run `dotnet build ExplorersIcebox.sln -c Release`, then `dotnet run --project Checks` (optional `-- "path to game\sqpack"`). 46 offline checks passed using the Release DLL, its 24 embedded loops and local game sheets. Includes YAML persistence, locks, shared ingredients, route cost, stopping and complete simulated runs. NuGet reports advisories for the inherited ImageSharp 3.1.12 and YamlDotNet 18.0.0 dependencies.

No live Dalamud or in-game test. Verify the UI, island flags, inventory timing, return and movement on a small target before an extended run.
