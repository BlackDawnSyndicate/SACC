# Fish bait catch default: progress log (2026-12-10)

**Question:** When a fish species has no entry in a bait's `_baitCatchingChanceMultiplier` map, does the game
use 1.0, 0, or something else? Where is that default in the code?

Related: `notes/fish-bait-allure-2026-12-10.md` (the mined bait tables), `notes/fishing-data-2026-11-28.md`.

## Done

1. **Bait data mined** (base + Specialist Angler DLC). Per-species multipliers are in the bait-allure notes.
   - Base baits: `pakchunk0_s5`. Angler baits: `pakchunk0_s43` (the `pakchunk100` pack holds only animations and UI).
   - Dumped with SCUM Modding Studio's `pkg props --json` after building the CLI from the local clone.
2. **Only the bait blueprints reference the property name.** A search of every pak found no Blueprint that reads
   `_baitCatchingChanceMultiplier`, so the reader is probably native C++ in `SCUM.exe`.
3. **Property name found in `SCUM.exe`.** It is an ASCII literal at file offset 0x6680CB0. It is referenced
   from reflection descriptors in `.rdata`, which are in turn referenced from property-list arrays.
4. **Reflection layout confirmed from the local UE 4.27.2 source.** `D:\UE4.27.2\UE_4.27\Engine\Source\Runtime\CoreUObject\Public\UObject\UObjectGlobals.h`,
   about lines 2290–2530. For `FMapPropertyParams` (shipping build, no metadata): NameUTF8 +0x00,
   RepNotifyFuncUTF8 +0x08, PropertyFlags +0x10 (u64), Flags +0x18 (u8), ObjectFlags +0x1C (u32),
   ArrayDim +0x20 (i32), Offset +0x24 (i32), MapFlags +0x28 (u8).
5. **Map offset decoded.** The `_baitCatchingChanceMultiplier` descriptor in the binary decodes to
   ArrayDim = 1 and Offset = 0x820 (2080), which is 8-byte aligned as a `TMap` needs. This is read from the binary,
   not confirmed at runtime.
6. **Local UE 4.27.2 install already present.** `D:\UE4.27.2\UE_4.27` is 41 GB with `Engine\Source` (about 74,000
   headers) and `UE4Editor.exe`. No download is needed.
7. **Scan for offset-0x820 accesses.** About 570 `[reg+0x820]` hits in `.text` (file range 0x600–0x5917600).
   Narrowing to hits with a float 1.0 constant nearby leaves 37. The first few checked were decoding artifacts.

## Roadblocks

- **0x820 is a common field offset.** Hits from unrelated classes swamp the search. No symbols in `SCUM.exe`,
  so the hits can't be named.
- **Linear disassembly from arbitrary offsets misaligns** and produces false instruction sequences. Any hit has
  to be decoded from a verified instruction boundary.
- **No direct path from the descriptor to the reader.** The descriptor is referenced by generated reflection code,
  not by the catch logic.
- **Whether the default is 1.0 or 0 is still unknown.** The paks don't say what happens when a species key is missing.
- **Environment note:** `pak list` on some packs returns 0 for paths that unpack fine with `-i`. Use `-i` with a
  folder prefix.

## Next steps (in order of expected payoff)

1. **Runtime test (cheapest, definitive).** Catch one species with a bait that has no entry, and compare the
   catch rate with a bait that does. Expect 1.0 if the rates are similar, 0 if it's never caught.
2. **Constructor route in the binary.** Find the bait class's constructor or default-object setup that writes the
   map at 0x820 (the `TMap` initialisation code), then the functions called from there. The reader should be
   nearby in the class's vtable.
3. **Vtable route.** Locate the bait class vtable via the `Default__FishingBait_*_C` class object, then list its
   virtual functions and check which read offset 0x820.

## Tools and paths

- CLI (built from clone): `D:\Projects\Claude\modding\SCUM-Modding-Studio\artifacts\bin\ScumStudio.Cli\release\scumstudio.exe`
  - `pak unpack <pak> -o <dir> -i <prefix>`
  - `pkg props <file-without-ext> --json`
- Unpacked bait assets (scratch, not durable): `...\scratchpad\bait\`, `...\scratchpad\angler43\`.
- `SCUM.exe`: `G:\steam\steamapps\common\SCUM\SCUM\Binaries\Win64\SCUM.exe` (139 MB, read-only use).
- Scan helpers were inline Python with `capstone` 5.0.7 (installed). Not saved.

## Status

The catch default is **not yet determined**. The layout, the map offset and the property name are confirmed
to the level described above. The runtime test is the fastest way to a result.

## Side notes from this session (not fishing)

- **CVE-2026-142748 (".NET Framework RCE", Tenable, Dec 2026):** affects .NET Framework ASP.NET runtime
  compilation, not .NET 8. This host has .NET Framework 4.8.1 at build 4.8.9221 (fix is 4.8.9366 or later) and
  no IIS (no W3SVC or WAS service, no `inetinfo.exe`), so exposure is low; apply the December .NET Framework
  update. The bundled .NET 8 SACC/SCUM app is not affected. Source is Tenable's secondary summary.
