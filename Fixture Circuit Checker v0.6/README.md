# Fixture Circuit Checker v0.6

This separate build traces hydraulic and air circuits across selected Solid Edge assembly occurrences. Close any older Fixture Circuit Checker before launching v0.6. All versions share a single-instance guard. Launching again brings the running window forward.

## Start here

1. Open the assembly and finish any in-place edit. Run **Compiled Executables\Fixture Circuit Checker v0.6.exe**.
2. Open the parts list. Choose **Select circuit parts** for the default colored set or **Select all parts** for every available top-level part, including uncolored mates and hidden occurrences. Both buttons apply to the whole list even when search hides rows. Adjust any checkmarks, click **OK**, then **Run checks**.
3. In **Overview**, click a path to highlight all its connected faces in yellow. Hover over **Parts** for participating occurrences. Use the part and circuit filters on any tab.
4. In **Circuit integrity**, choose **Connections**. Click a joint to zoom to the two mating faces in cyan and magenta. The connection and its O-ring have separate rows. Select an opening and click **Trace circuit** to see the whole path.
5. In **Clearances**, click a row to see the closest pair within that component. **Restore view** clears the preview and restores the starting camera. The checker respects subsequent manual camera changes.
6. **How to Use this Macro** or **F1** opens six illustrated topics. **Quick guide** provides a one-screen reminder. Use **Load active file** after switching files. Rerun after geometry, hardware or placement changes. Cancel discards partial results.

The checker reads the current model without activating, modifying or saving CAD files. Show hidden parts before previewing their faces. A standalone part supports local clearance and tracing. Assembly hardware and joint checks require an assembly.

## Choosing all parts

The picker shows the number selected, the number available and each unavailable part's reason. The dot is the first recognized circuit color found. **Select all parts** includes all eligible, active, single-solid top-level .par occurrences. It leaves inactive, missing, reference, excluded and unsupported occurrences unchecked. The selection lasts until you change it or reload the active document.

Large assemblies may take longer. **Cancel** stops after the current Solid Edge call. Each scan reuses local geometry and measurements for repeated occurrences of the same unchanged part. The checker evaluates the placements and connections separately. Recognized hardware remains in the plug and seal checks even when checked in the picker.

Colored passages start the clearance and tracing checks. Uncolored parts can continue a trace or provide mating hardware. They do not generate local clearance measurements on their own. The overview reports this coverage. A selection with no recognized passages gets a review message.

## Review clearances

- Both limits default to **0.250 in**. Each part is measured independently. One limit applies to different recognized circuits, the other to passages near other bores. Holes of the same circuit color are exempt. A gap exactly at its limit is acceptable.
- The table uses native minimum distances or a shared edge. **Contact** means touching or intersecting faces. Check for an intentional connection. **Review** means a positive gap below the target. **Unmeasured** means a candidate could not be measured. Hover for details.
- Enter new limits to filter the measured results immediately. A target beyond the previously measured range requires **Run checks**. Each scan measures at least 0.500 in for both limits.
- Drag the slider or use **Highlight all** for a temporary shared cutoff from 0.000 to 0.500 in. Both sides of each qualifying measured pair appear in magenta. **Restore view** returns to the two configured limits. The overview always uses the configured limits.
- Either circuit filter shows a pair between two colors. The overall clearance total counts it once. Contacts and below-target gaps are separate from circuit integrity errors.
- At recognized SAE #2, #4, #6 and #8 ports, clearance starts at the tapped bore and continues through the drilling. The outer spotface wall, floor, entry chamfers and short entrance land are excluded on both sides of a measurement. Plug and fitting checks still use the complete geometry. The checker retains openings with conflicting thread information or an ambiguous entrance. A bare coaxial feed may inherit a single circuit color for clearance only. Exterior rounds identified by multiple surrounding planes are excluded.

## Review circuit integrity

**Issues only** keeps errors and items for review. Choose **Color conflicts** to inspect different styles on the same physically connected path. **Fittings**, **Plugs**, **O-rings**, **Trace**, **Transfers** and **Inlets** narrow the list by feature. **Trace circuit** follows the group containing the selected face even if another branch has the same paint color.

| Result | What to check |
| --- | --- |
| Error | A required modeled item is absent, unresolved, misplaced, duplicated or incompatible, a pocket has no unique feed, or the connected group has conflicting colors or no opening. |
| Review | Check design intent for an unknown opening, unknown supply, inconsistent color, possible block-off or unverified joint. |
| Matched | The indicated hardware or alignment check agrees with the model. A transfer can align even when its separate O-ring row reports an error. |
| Traced | The path has recognized endpoints. External ports do not establish flow direction. Read the hardware results for that path separately. |

A broken file link can leave a name and placement in the assembly. Confirm file availability before ordering parts. The checker requires a recognized ring family, resolved geometry, usable bounds, axis and center at the correct seat. The 0.002 in matching allowance compares CAD placements only.

## Coverage and limits

- The scanner supports active, single-body top-level part occurrences. Each occurrence keeps its own placement and face IDs. Hardware can also be read inside accessible subassemblies. The macro does not trace through unselected subassembly internals.
- Green, red, blue, violet and cyan cylinder styles seed paths. Shared edges connect unpainted steps, tapers and drill points. Broad faces and shared spotface floors stop traversal. Independently drilled branches keep distinct traces even if they have the same color.
- Opposing cylindrical mouths on flat faces are compared in assembly coordinates. Faces must be normal to a local part axis, but parts can be rotated in the assembly. Matching requires unique opposing openings with center separation at most .002 in and axes within the parallel check. Misaligned or ambiguous candidates stay separate. A blind pocket or a solid face found by a ray through a recognized gland is a possible block-off for review. Verify the whole sealing land.
- Conflicting main-bore colors flag possible cross-feed. A different color confined to an access seat, tap or smaller fragment of the same cylinder gets a separate color review. A single trace never proves that every intended port was drilled.
- Checks supported #2 and #4 SAE seats, #4 straight and elbow fittings with known mounting datums, CLR and JNA inlets, and MB-850 Koenig 5, 6, 7, 8, 10 and 12 mm seats. A compatible stepped bore and matching installed hardware can establish a placement match on a copied feature with missing native metadata. Check the thread or hole type separately in that case.
- Checks .052 in deep face-seal pockets for .375, .438, .500 and .625 OD rings, including .440 pockets for .438 OD rings. Checks .1875 transfers into supported spacers, clamp feeds and modeled plunger seals. The library names, datum locations, axes and centers must agree. Repeated instances need separate hardware.
- Compare with the fixture schematic. Check unrecognized openings, external components, nonstandard seats, interrupted faces, banjo screws, and downstream seals manually. The software does not certify seal compression, leak tightness, pressure capability or valve operation.

## Build and test

Use Solid Edge 2026 interop libraries and the x64 .NET Framework compiler. Run `Test.cmd -Window` for offline regression tests. `Test.cmd -WindowLive` exercises the original Assembly 21922.asm with the base plate and front, LH and RH manifolds selected. `Test.cmd -WindowAll` runs the same checks with all available parts, including four uncolored gauge jaws in the test configuration. Expected geometry includes 11 paths, 45 through-connections, four block-off reviews, 49 joint rings, 16 external rings, 94 plugs and 19 fittings. The optional `Test.cmd -Live` targets the original 17729 assembly with missing hardware links.

Run `Build.cmd` for the executable, artwork and ZIP. With previous Checkers closed, use `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\WindowLifecycle.ps1` for package checks. The startup argument `-inspect` runs the default selection automatically.
