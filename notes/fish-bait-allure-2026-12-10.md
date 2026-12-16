# SCUM fishing bait catch multipliers (mined 2026-12-10)

Source: base-game `pakchunk0-WindowsNoEditor.pak` (11 base `FishingBait_*` blueprints) and
`pakchunk0_s43-WindowsNoEditor.pak` (Specialist Angler DLC baits, `SpecialistAnglerPack`),
read with SCUM Modding Studio's `pkg props --json` (the map is `_baitCatchingChanceMultiplier`).
Clean-room: base-game facts only. The `_ES` variants were not read.

## What the game stores

Each bait blueprint holds `_baitCatchingChanceMultiplier`, a map from `EFishSpecies` to a float.
The bait does not affect every fish the same way. Values below are the mined floats, shown as
percentages (x100). A missing species key means the paks have no entry for that bait and species;
the paks don't say whether that means the default 1.0 or "never catchable".

Note: the wiki allure figures already in `data/fish/fish.json` are on the same 0..100 scale, and
most pairs match these values exactly.

## Base baits (x100)

| Bait | Amur | Bass | Bleak | Carp | Catfish | Chub | Crucian | Dentex | Orata | Pike | Prussian | Ruffe | Sardine | Tuna |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Bread | 20 | - | 100 | 20 | - | 100 | 20 | - | - | - | 20 | 100 | 20 | - |
| Bleak | - | 100 | - | - | 40 | - | - | 80 | 60 | 100 | - | - | - | 60 |
| Boilies (BoiliesPrm1) | - | 50 | - | 40 | 100 | - | 40 | - | - | - | 40 | - | - | 100 |
| Cheese | - | - | - | 80 | 0 | - | 85 | - | 80 | - | 80 | - | - | - |
| Corn | - | - | 40 | 100 | 50 | 40 | 100 | - | 60 | - | 100 | 40 | 30 | - |
| Cricket | 80 | 100 | - | - | 80 | - | 30 | 80 | 100 | 80 | 30 | - | - | 80 |
| Grasshopper | 80 | 100 | - | - | 80 | - | 30 | 80 | 100 | 80 | 30 | - | - | 80 |
| Meat | 80 | 100 | - | - | 80 | - | 30 | 80 | 100 | 80 | 30 | - | - | 80 |
| Red Worm | 80 | 100 | - | - | 80 | - | 30 | 80 | 100 | 80 | 30 | - | - | 80 |
| Sardine | - | - | - | - | - | - | - | 100 | - | - | - | - | - | 100 |
| Worm | - | - | - | - | 20 | 20 | - | - | - | - | - | - | 100 | - |

## Specialist Angler DLC baits (x100)

| Bait | Species with entries |
|---|---|
| Boilies (Specialist) | Bass 50, Catfish 100, Tuna 100, Carp 40, Prussian 40, Crucian 40 |
| Cricket (Specialist) | Orata 100, Bass 100, Pike 80, Catfish 80, Amur 80, Dentex 80, Prussian 30, Crucian 30, Tuna 80 |
| Grasshopper (Specialist) | same as Cricket (Specialist) |
| Meat (Specialist) | Dentex 80, Catfish 80, Pike 80, Bass 100, Amur 80, Orata 100, Prussian 30, Crucian 30, Tuna 80 |
| Red Worm (Specialist) | same as Meat (Specialist) |

## Wiki (`fish.json`) vs mined

Pairs where both sides have a value: most match exactly. These differ:

| Species | Bait | Wiki | Mined |
|---|---|---|---|
| Bass | Bleak | 80 | 100 |
| Catfish | Cheese | 100 | 0 |
| Catfish | Corn | 60 | 50 |
| Chub | Bread | 20 | 100 |
| Chub | Worm | 100 | 20 |
| Crucian Carp | Cheese | 80 | 85 |
| Orata | Grasshopper | 10 | 100 |
| Sardine | Bread | 100 | 20 |
| Sardine | Worm | 1 | 100 |

The Chub and Sardine Worm rows look swapped. Several wiki pairs have no mined entry (for example
Amur with Corn, Chub with Cheese, Ruffe with Worm), and two mined pairs (Crucian and Prussian
Carp with Cricket) have no wiki value.

## Open questions

- Whether a missing species key means the default 1.0 or "not catchable". Catfish with Cheese is
  an explicit 0, so at least some gaps may be real.
- The multiplier scales the catch chance. Its exact combination with the species' time-of-day
  activity and water type is in the game code, which we have not read.
- The time-of-day chart shown in the wiki image does not match the mined curves for several
  species (Bleak, Chub, Ruffe in particular). See `notes/fishing-data-2026-11-28.md`.

## How this was produced

- SCUM Modding Studio CLI built from the local clone at
  `D:\Projects\Claude\modding\SCUM-Modding-Studio` (that clone has uncommitted changes from other
  work; this dump only reads paks).
- `pak unpack -i <prefix>` for the base baits from `pakchunk0_s5`, and for the Angler baits from
  `pakchunk0_s43`, then `pkg props --json` per blueprint.
