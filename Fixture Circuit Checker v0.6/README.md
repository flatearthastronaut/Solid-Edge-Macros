# Fixture Circuit Checker v0.6

This separate build traces hydraulic and air circuits across selected Solid Edge assembly occurrences. Close any older Fixture Circuit Checker before launching v0.6. All versions share a single-instance guard. Launching again brings the running window forward.

## Start here

1. Open the assembly and finish any in-place edit. Run **Compiled Executables\Fixture Circuit Checker v0.6.exe**.
2. Open the parts list. **Select circuit parts** picks visible occurrences where the initial read detected a colored bore. **All Visible Parts** includes inactive parts and uncolored mates. Both buttons apply to the whole list even when search hides rows. Check individual rows for a manual selection. Click **OK**, then **Run checks**.
3. In **Overview**, click a path to highlight all its connected faces in yellow. Hover over **Parts** for participating occurrences. Use the part and circuit filters on any tab.
4. In **Circuit integrity**, choose **Connections**. Click a joint to zoom to the two mating faces in cyan and magenta. The connection and its O-ring have separate rows. Select an opening and click **Trace circuit** to see the whole path.
5. In **Clearances**, click a row to see the closest pair within that component. **Restore view** clears the preview and restores the starting camera. The checker respects subsequent manual camera changes.
6. **How to Use this Macro** or **F1** opens six illustrated topics. **Quick guide** provides a one-screen reminder. Use **Load active file** after switching files. Rerun after geometry, hardware or placement changes. Cancel discards partial results.

The checker uses the current Solid Edge document. It does not edit or save CAD geometry or change visibility. A standalone part supports local clearance and tracing. Assembly hardware and joint checks require an assembly.

## All Visible Parts

The picker shows each occurrence's visibility and availability. A dot shows the first detected circuit style. Inactive parts are marked for activation. **Run checks** refreshes which top-level parts are visible in Solid Edge when **All Visible Parts** is selected. Hidden parts and hidden connection hardware are excluded in this mode. Show the required plugs, fittings and rings before checking. A hidden seal can otherwise appear to be missing.

Manual selection allows hidden occurrences. Show them before previewing their faces. Manual scans use the assembly hardware inventory, including hidden installed items. Editing the checkmarks switches to manual selection. Reload the active file after a document change.

The checker temporarily activates components when it needs their geometry and returns them to their previous activation state after scanning or previewing. It can reuse one solid for repeated occurrences of the same file. Each occurrence keeps its own placement, connections and results. **Cancel** stops after the current Solid Edge operation and discards unfinished results.

## Circuit colors

Apply a distinct Solid Edge face or feature style to the drilled cylindrical walls of each circuit. Use the same style along that circuit. Custom styles appear by name with swatches from Solid Edge. Styles are matched by name without regard to case. Assembly overrides, outside cylindrical surfaces and styles matching the body, part or thread defaults do not identify a passage.

Counterbores, countersinks, spotfaces, plug seats, face-seal recesses and drill tips may be plain. Paint on an entrance alone does not establish the color of the underlying drill. The checker recognizes a split drill wall from its common axis and shared geometry.

If no colored passage is found, or a detected circuit drill lacks color, the scan pauses before clearance measurement. Click a listed drill to zoom to it in yellow. Choose **Close** to stop, correct the colors in Solid Edge and reload the file.

To continue the current scan, click **Allow Un-colored Holes**. **No** and closing the small warning return to the missing drill list. **Yes** continues with the same parts and an amber reminder on the results. This choice expires after one run. It does not assign colors or change the model. Traces and clearance checks start from colored passages. Without any colored passages, the checker reports that no circuit traces or passage clearances could be calculated.

The checker looks for uncolored branches on connected paths, including selected mates, and independent paths with a recognized fluid opening. Ordinary screw holes and uncolored hardware do not require paint. A completely uncolored isolated drilling without identifiable port, plug or seal geometry can be indistinguishable from an ordinary hole. Compare with the circuit schematic.

## Review clearances

- Both limits default to **0.250 in**. Each part is measured independently. One limit applies to different recognized circuits, the other to passages near other bores. Holes of the same circuit color are exempt. A gap exactly at its limit is acceptable.
- The table uses native minimum distances or a shared edge. **Contact** means touching or intersecting faces. Check for an intentional connection. **Review** means a positive gap below the target. **Unmeasured** means a candidate could not be measured. Hover for details.
- Enter new limits to filter the measured results immediately. A target beyond the previously measured range requires **Run checks**. Each scan measures at least 0.500 in for both limits.
- Drag the slider or use **Highlight all** for a temporary shared cutoff from 0.000 to 0.500 in. Both sides of each qualifying measured pair appear in magenta. **Restore view** returns to the two configured limits. The overview always uses the configured limits.
- Either circuit filter shows a pair between two colors. The overall clearance total counts it once. Contacts and below-target gaps are separate from circuit integrity errors.
- At recognized SAE #2, #4, #6, #8 and #10 ports, clearance starts at the tapped bore and continues through the drilling. The outer spotface wall, floor, entry chamfers and short entrance land are excluded on both sides of a measurement. Plug and fitting checks still use the complete geometry. The checker retains openings with conflicting thread information or an ambiguous entrance. A coaxial step may inherit a single circuit color for clearance. This inference cannot satisfy the drill color check. Exterior rounds identified by multiple surrounding planes are excluded.

## Review circuit integrity

**Issues only** keeps errors and items for review. Choose **Color conflicts** to inspect different styles on the same physically connected path. **Fittings**, **Plugs**, **O-rings**, **Trace**, **Transfers** and **Inlets** narrow the list by feature. **Trace circuit** follows the group containing the selected face even if another branch has the same paint color.

- **Dead ends** shows paths with no external opening and assembly paths with no possible supply and delivery pair after the ends are accounted for. A seated plug closes an opening. A joint inside a path continues it. Neither supplies fluid. Click the trace to highlight all connected faces in yellow. Unresolved ends remain under **For review**.
- **Missing mates** shows exposed face-seal ports. Click a row to inspect its recess. A single port can have a matched O-ring, a missing mating component and a dead-end trace. Select both parts to check the joint. An unselected component whose range could cover the seal leads to review only. In **All Visible Parts**, hidden components cannot serve as mates.

| Result | What to check |
| --- | --- |
| Error | A required modeled item is absent, unresolved, misplaced, duplicated or incompatible, a pocket has no unique feed or mating surface, or a circuit has conflicting colors or a dead end. |
| Review | Check design intent for an unknown opening, unknown supply, inconsistent color, possible block-off or unverified joint. |
| Matched | The indicated hardware or alignment check agrees with the model. A transfer can align even when its separate O-ring row reports an error. |
| Traced | The path has recognized endpoints. External ports do not establish flow direction. Read the hardware results for that path separately. |

A broken file link can leave a name and placement in the assembly. Confirm file availability before ordering parts. The checker requires a recognized ring family, resolved geometry, usable bounds, axis and center at the correct seat. The 0.002 in matching allowance compares CAD placements only.

## Coverage and limits

- The scanner supports single-solid top-level .par occurrences. Reference, excluded, suppressed, missing and assembly-specific components are outside this selection. Each occurrence keeps its own placement and face IDs. Hardware can also be read inside accessible subassemblies. The macro does not trace through unselected subassembly internals.
- Colored bore walls seed paths. Shared edges connect unpainted steps, tapers and drill points. Broad faces and shared spotface floors stop traversal. Independently drilled branches keep distinct traces even if they have the same color.
- Opposing cylindrical mouths on flat faces are compared in assembly coordinates. Faces must be normal to a local part axis, but parts can be rotated in the assembly. Matching requires unique opposing openings with center separation at most .002 in and axes within the parallel check. Misaligned or ambiguous candidates stay separate. A blind pocket or a solid face found by a ray through a recognized gland is a possible block-off for review. Verify the whole sealing land.
- Conflicting main-bore colors flag possible cross-feed. A different color confined to an access seat, tap or smaller fragment of the same cylinder gets a separate color review. A single trace never proves that every intended port was drilled.
- Checks supported SAE #2, #4, #6, #8 and #10 seats, #4 straight and elbow fittings with known mounting datums, CLR and JNA inlets, and MB-850 Koenig 5, 6, 7, 8, 10 and 12 mm seats. The #2 HP5ON, #8 and #10 models use their own bearing-face offsets. A compatible stepped bore and matching installed hardware can establish a placement match on a copied feature with missing native metadata. Check the thread or hole type separately in that case.
- An imported plug can have a readable placement and an invalid solid. The checker reports the invalid body separately for visible, active plug models. Inspect this solid even if the placement matches. The legacy .500 and .438 OD face-ring files also require compatible axis-aligned model bounds and .052 in thickness.
- Checks .052 in deep face-seal pockets for .375, .438, .500 and .625 OD rings, including .440 pockets for .438 OD rings. Checks .1875 transfers into supported spacers, clamp feeds and modeled plunger seals. The library names, datum locations, axes and centers must agree. Repeated instances need separate hardware.
- Compare with the fixture schematic. Check unrecognized openings, external components, nonstandard seats, interrupted faces, banjo screws, and downstream seals manually. The software does not certify seal compression, leak tightness, pressure capability or valve operation.

## Build and test

Run `Test.cmd -PlugAssembly -PlugWindow` with the original Circuit Checker Test Assembly.asm active. The test checks default selection and **All Visible Parts**, then exercises both filters, zoom, highlight colors and view restoration. Expect 16 plug placements and three rings matched, 11 fully plugged paths, three blind face-seal paths and three missing mates. The original 2_HP5ON-S_1.par reports an invalid solid in Solid Edge. All 20 occurrences participate in the assembly check. The 19 valid solids are available for passage scanning. The local CAD specimen stays out of the release and repository.

Use Solid Edge 2026 interop libraries and the x64 .NET Framework compiler. Run `Test.cmd -Window` for offline regression tests. `Test.cmd -WindowLive` exercises the original Assembly 21922.asm with the base plate and front, LH and RH manifolds selected. `Test.cmd -WindowAll` uses the visible part inventory. On the unmodified test assembly the checker identifies 12 uncolored .3125-inch feed drills on the base plate. Both live tests check the warning and its zoom/restore behavior, then rerun on the three manifolds. If the feeds have been painted, the original four-part test checks 11 paths, 45 through-connections, four block-off reviews, 49 joint rings, 16 external rings, 94 plugs and 19 fittings. The optional `Test.cmd -Live` targets the original 17729 assembly with missing hardware links.

Use `Test.cmd -WindowAllow` on the original 21922 assembly to decline, then accept the warning and verify the resumed four-part scan. Use `Test.cmd -Activation` with the visible, inactive tie bar to test activation and restoration after cancellation and an uncolored part warning.

Run `Build.cmd` for the executable, artwork and ZIP. With previous Checkers closed, use `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\WindowLifecycle.ps1` for package checks. The startup argument `-inspect` runs the default selection automatically.
