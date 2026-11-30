# SCUM fishing data model (mined 2026-11-28)

Mined clean-room from the stock paks via SCUM Modding Studio's CLI (`asset ls`, `pak unpack`,
`pkg props`), reading `G:\steam\steamapps\common\SCUM\SCUM\Content\Paks`. Base-game facts only.

## How the game decides what spawns where

Fishing is **runtime-procedural**, not a placed list of spots. The persistent level `The_Island`
holds a single `BP_GlobalAquaticLifeManager`; it spawns fish schools (`BP_FishSchool` /
`BPC_FishSchool_<species>`) and the visual `BP_FishingZoneIndicator_*` markers over the water at
runtime. There is **no authored array of fishing-spot coordinates** (unlike the 474 `HuntingBiomes`
circles baked into `The_Island_LevelStaticData`).

What *is* authored:

1. **Per-species rules** — a custom `FishSpeciesData` asset per species (`/Game/ConZ_Files/
   Characters/Animals2/Fish/SpeciesData/SpeciesData_<Name>`). Fields: `FishSpecies`,
   `FishWaterType` (the gate), `MaxDepth`, `MinMass`/`MaxMass`, `MaxLength`,
   `TimeOfDayPercentageCurve` (→ `Fish_<Name>_TOD` curve: when that fish is active).
2. **Water type** — `EFishType` has exactly two values: **Freshwater** and **Saltwater**. That is
   the primary "where" gate: saltwater fish in the sea, freshwater fish inland.
3. **Zone qualities** — the `BP_FishingZoneIndicator_*` variants classify a patch of water:
   `Lake`, `River`, `Estuary`, size `Small`/`Medium`/`Large`, `Radioactive`, `NoJumpingFish`.
   These are *qualities of a water body*, not fish water types. Species variants attach to them:
   - `_Activity_Spot` — same species, higher `MinMass` (an "active" patch gives bigger fish).
   - `_Trophy` — the biggest class of that species.
   - `_Radioactive` — e.g. `SpeciesData_Carp_Radioactive` (still Freshwater; heavier; its caught
     item is `Fish_Carp_Radioactive_C`) — the irradiated water around the C_0 nuclear plant.
   - Joke catches with no water type: `Dildo`, `Grenade`.

So: **water type (fresh/salt) gates the species; zone quality + time-of-day decide size and timing.**
Radioactive is a *place* (nuclear-plant water), not a water type.

## Per-species requirements (base variants)

| Species | Water | MinMass | MaxMass | MaxLength |
|---|---|---|---|---|
| Amur (grass carp) | Freshwater | 2 | 5 | 95 |
| Bass | Freshwater | 2 | 3 | 40 |
| Bleak | Freshwater | 0.1 | 0.3 | 25 |
| Carp | Freshwater | 5 | 10 | 80 |
| Catfish | Freshwater | 5 | 50 | 160 |
| Chub | Freshwater | 2 | 4 | 70 |
| Crucian carp | Freshwater | 0.5 | 2 | 65 |
| Pike | Freshwater | 2 | 15 | 55 |
| Prussian carp | Freshwater | 0.2 | 2 | 35 |
| Ruffe | Freshwater | 0.1 | 0.3 | 20 |
| Dentex | Saltwater | 8 | 16 | 160 |
| Orata (sea bream) | Saltwater | 2 | 6 | 70 |
| Sardine | Saltwater | 0.1 | 0.15 | 15 |
| Tuna | Saltwater | 10 | 50 | 150 |

`MaxDepth` is 3000 (cm) for every species. `_Activity_Spot`/`_Trophy`/`_Radioactive` variants raise
the mass numbers but keep the species' water type.

## The spatial side (for the map features, still to mine)

The water bodies themselves ARE authored, so "what water is where" is mineable:
- **Rivers/streams**: `WaterSplines` sublevel — `ConZWaterSplineRiver_*` actors with `SplineComponent`s.
- **Lakes / sea**: aquatic volumes (`AquaticVolumes` holds bounds; the actual water volumes need a
  further look — candidates under `/Game/ConZ_Files/Maps/The_Island/` and the aquatic manager).
- **Freshwater vs saltwater vs radioactive by location**: not a single authored tag seen yet; likely
  derived (sea = coastline out; inland = fresh; radioactive = C_0 nuclear-plant water). Needs a
  dedicated mining pass before we can colour water by type on the map.

## Assets of interest
- `/Game/ConZ_Files/Characters/Animals2/Fish/SpeciesData/SpeciesData_*` — the rules (above).
- `/Game/ConZ_Files/Characters/Animals2/Fish/SpeciesData/Fish_*_TOD` — time-of-day curves.
- `/Game/ConZ_Files/Characters/Animals2/Spawner/BP_GlobalAquaticLifeManager` — the runtime spawner.
- `/Game/ConZ_Files/Characters/Animals2/Markers/Fishing/BP_FishingZoneIndicator_*` — zone-quality markers.
- `/Game/ConZ_Files/Maps/The_Island/WaterSplines` — authored rivers/streams.
