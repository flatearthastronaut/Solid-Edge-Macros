# Fixture Circuit Inspector v0.1

Use this read-only Solid Edge macro to trace the colored passages in one mounting plate and check the modeled hardware at the openings. Fixture Circuit Checker v0.4 remains a separate clearance tool.

## Inspect an assembly

1. Open the assembly. Make sure the plate, clamp spacers, locator block and clamps are active. Finish editing in place before running the macro.
2. Run **Compiled Executables\Fixture Circuit Inspector v0.1.exe**. Choose the mounting plate and press **Inspect**. The optional `-inspect` argument starts a scan of the first listed part. Mounting plates appear first.
3. Use **Issues only** to see errors and items for review. Click an O-ring row to zoom to the **cyan** plate opening and **magenta** mating recess. A transfer row highlights the feed in the spacer or block. A plug row targets the seat in the plate. Use the arrow keys to step through results.
4. Pick a color or select a result, then press **Trace circuit** to see the connected plate faces in **yellow**. Use **Restore view** to return to the starting camera. The Inspector only removes its own highlights.
5. Run **Inspect** again after changing any parts, placements, file links or colors. Use **Load active file** after changing documents. **Cancel** discards an incomplete scan.

A standalone part can show traces and candidate seats. Open its assembly for hardware verification. The macro never saves, relinks, activates or repairs components.

## Reading the results

| Status | Meaning |
| --- | --- |
| Error | A required modeled item is missing, unresolved, misplaced, duplicated or incompatible, a feed cannot be followed from its pocket, or the trace encounters conflicting circuit colors or no opening. |
| Review | An unsupported opening, disconnected color group, possible breakout or unverified joint needs inspection. Check design intent and the mating parts. |
| Matched | The indicated model evidence agrees with a recognized check. A transfer match covers alignment. The O-ring has its own row. |
| Traced | A colored group reaches a recognized supply and outlet through connected plate faces. Check the hardware rows separately. |

A saved placement can survive a missing file. An O-ring requires a resolved part, usable bounds, matching family, axis and center at the correct pocket. The placement test uses a 0.002 in CAD matching allowance. It does not set a drawing tolerance. A file error describes the assembly loaded on this computer. Check broken links before ordering parts.

## Scope of the first test version

- Uses the actual face and edge topology of one active, single-body top-level part. Green, red, blue and violet bores start the traces. The search follows shared edges through unpainted steps, cones and drill tips. It stops on planar faces with more than two edges. This boundary rule is designed for machined plates. Complex cavities, grooves, slotted holes or intersecting exterior cuts can split or merge paths incorrectly.
- Recognizes the stepped hydraulic and air inlets and the CLR-0460-832-TBC and JNA010-W coupler models. A library part is identified by its filename or occurrence name and its placement convention.
- Checks #2 and #4 SAE access plugs using spotface diameter, entry taper, tapped bore, native thread and the actual shoulder plane. It accepts a pattern's thread only if the input holes agree. A 6 mm Koenig (CV) seat requires a native .238 in counterdrill with a tapered step to a smaller bore. The MB-850-060 datum follows the modeled seat depth. Check a deliberately fitted SAE accessory separately if it replaces a plug.
- For .1875 in transfers, checks .375 x .052 in P4300 face-seal pockets, .094 or .188 in feeds and matching 14-6209-01 clamp openings. The transfer parts and clamps must be top-level occurrences. The air plunger seal can be nested. BOM-excluded and reference components do not supply missing seals. Multiple placements of the same part are checked independently.
- The banjo feed needs manual review of the screw and downstream seals. Purchased clamp internals, valve operation, seal material, compression, pressure capability and actual leak tightness are outside this CAD check. Verify intended destinations against the design schematic. A missing color, absent branch or completely omitted part may leave no geometry to trace.

## Build and verify

Use the installed Solid Edge 2026 interop libraries and 64-bit .NET Framework compiler. Run `Test.cmd` for synthetic tests and `Build.cmd` for the executable, icons and ZIP in **Compiled Executables**. The optional `Test.cmd -live` and `Test.cmd -window` checks use the original open 17729 assembly with the unresolved P4300 links. They intentionally expect that example's original findings. Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\WindowLifecycle.ps1` after packaging, with the Inspector closed, to test duplicate launch, close, replacement and relaunch.
