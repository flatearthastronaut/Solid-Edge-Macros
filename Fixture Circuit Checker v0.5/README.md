# Fixture Circuit Checker v0.5

This release combines clearance measurements and circuit inspection in one read-only Solid Edge window. The original v0.4 Checker and v0.1 Inspector are separate builds. Close v0.4 before starting v0.5. The two Checkers share a single-instance guard, so a second launch brings the running Checker forward.

## Start here

Click **How to Use this Macro** or press **F1** for illustrated instructions, checking rules and the result key. You can keep it open beside the checker while using the controls. **Quick guide** gives a one-screen refresher.

1. Open the fixture assembly. Activate its mounting plate and the spacers, locator blocks and clamps used by the feeds. Finish editing in place before checking.
2. Run **Compiled Executables\Fixture Circuit Checker v0.5.exe**. The active document loads automatically. Select the mounting plate and click **Run checks**. **Cancel** discards incomplete results.
3. On **Overview**, click a total to open the related results. Click a path row to show every connected plate face in yellow. The color selector applies to all three tabs.
4. Open **Clearances** for gaps or **Circuit integrity** for traces and hardware. Click a result to zoom in. Cyan marks the plate passage. Magenta marks the other feature or mating recess. The arrow keys step through results.
5. Click **Restore view** to clear the highlights and return to the starting camera. The checker releases its own preview on close and respects a later manual camera adjustment. **Quick guide** shows illustrated examples.
6. Run again after any edit, placement change or file repair. **Load active file** refreshes the part list when switching documents.

A standalone, single-body part supports measurements and plate tracing. Assembly hardware needs the assembly. An inactive, modified, unsupported or unreadable component can limit coverage. The macro does not activate, repair, update or save CAD files.

## Review clearances

- Both limits default to **0.250 in**. One applies to different recognized circuits, the other to passages near other bores. Holes of the same circuit color are exempt. A gap exactly at its limit is acceptable.
- The table uses native minimum distances or a shared edge. **Contact** means touching or intersecting faces. Check for an intentional connection. **Review** means a positive gap below the target. **Unmeasured** means a candidate could not be measured. Hover for details.
- Enter new limits to filter the measured results immediately. A target beyond the previously measured range requires **Run checks**. Each scan measures at least 0.500 in for both limits.
- Drag the slider or use **Highlight all** for a temporary shared cutoff from 0.000 to 0.500 in. Both sides of each qualifying measured pair appear in magenta. **Restore view** returns to the two configured limits. The overview always uses the configured limits.
- Either circuit filter shows a pair between two colors. The overall clearance total counts it once. Contacts and below-target gaps are separate from circuit integrity errors.

## Review circuit integrity

**Issues only** keeps errors and items for review. Choose **Plugs**, **O-rings**, **Trace**, **Transfers** or **Inlets** to narrow the list. **Trace circuit** follows the group containing the selected face even if another branch has the same paint color.

| Result | What to check |
| --- | --- |
| Error | A required modeled item is absent, unresolved, misplaced, duplicated or incompatible, a pocket has no unique feed, or the connected group has conflicting colors or no opening. |
| Review | Check design intent for an unknown opening, missing inlet, disconnected branch, potential breakout or unverified joint. |
| Matched | The indicated hardware or alignment check agrees with the model. A transfer can align even when its separate O-ring row reports an error. |
| Traced | The colored plate faces reach a recognized inlet and outlet. Read the hardware results for that path separately. |

A broken file link can leave a name and placement in the assembly. Confirm file availability before ordering parts. The checker requires a recognized ring family, resolved geometry, usable bounds, axis and center at the correct seat. The 0.002 in matching allowance compares CAD placements only.

## Coverage

- Uses one active top-level part. Green, red, blue and violet bore styles seed the traces. Shared edges carry the search through unpainted bore steps, tapers and drill points. Planes with more than two edges stop traversal. This rule is intended for drilled plates. Complex grooves, cavities or exterior cuts may split or merge paths incorrectly.
- Recognizes the stepped hydraulic and air inlets, CLR-0460-832-TBC and JNA010-W models, #2 and #4 SAE plugs, and MB-850-060 Koenig (CV) plugs. Checks supported seat geometry, native thread or counterdrill evidence, position and direction using the modeled shoulder or depth. Mixed pattern inputs require review if their thread evidence disagrees.
- Checks .1875 in transfers to .375 x .052 in P4300 glands, .094 or .188 in feeds and 14-6209-01 clamp openings. Transfer parts and clamps must be top-level components. The air plunger seal can be nested.
- Check the banjo screw and downstream seals separately. Confirm intended destinations against the fixture schematic. Absent branches can leave no surfaces to trace. The inspection cannot verify purchased component internals, seal compression, valve operation, pressure capability or leak tightness.

## Build and test

The build uses the installed Solid Edge 2026 interop libraries and the x64 .NET Framework compiler. Run `Test.cmd -Window` for offline regressions. The optional `Test.cmd -Live` and `Test.cmd -WindowLive` use the open original 17729 example with six unresolved seal links and the unresolved air coupler. Mutations in the tests use detached data only. Run `Build.cmd` to produce the executable, artwork and ZIP. With both Checkers closed, run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\WindowLifecycle.ps1` to validate the package. The optional startup argument `-inspect` scans the first listed part automatically.
