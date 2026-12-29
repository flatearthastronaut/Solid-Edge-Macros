# Fixture Circuit Checker v0.9

Check hydraulic and air passages while designing the fixture. Once the hardware is in place, run the full assembly check to verify seals and plugs. Close any older Fixture Circuit Checker before launching v0.9. All versions share one window, so launching again brings the running version forward.

## Start here

The yellow bar shows the active file, the parts to check and **Run checks**. The green outline connects the selected tab to its results. Switching tabs keeps the current scan.

1. Open the assembly and finish any in-place edit. Run **Compiled Executables\Fixture Circuit Checker v0.9.exe**.
2. Assemblies start in **All Visible Parts** each time you load a file. This includes eligible visible parts inside subassemblies, inactive parts and uncolored mates. To narrow the scan, open the parts list and choose **Select circuit parts** for colored passages and supported clamp ports, or check individual rows. Both buttons apply to the whole list even when search hides rows. Click **OK**.
3. In **Options**, select **Include seals and plugs** when the hardware is in place. Select **Include external lines** to follow color-coded tubing. Both are off on a normal launch. Set the two minimums and maximum sensing diameter here. Click **Run checks**.
4. Open **Circuit Clearance & Connections**. Expand an issue or choose **Expand all**. For each gap, both sides show the component occurrence above the feature and face ID. Hover to see both full paths. Click the row to zoom to the pair and its minimum distance.
5. When the hardware is ready, open **Sealing & Plugging** and click **Run full check**. This starts a new assembly scan. You can also select **Include seals and plugs** before **Run checks**. Changing the checkbox alone only changes the next run.

**How to Use this Macro** or **F1** opens ten illustrated topics, including **Fitting threads**. **Quick guide** provides a one-screen reminder. Use **Load active file** after switching files or editing the design. Rerun after geometry, hardware or placement changes. A standalone part supports local clearance and tracing. Joints and hardware require an assembly.

The checker makes no geometry edits and never requests a save. Solid Edge can mark an assembly modified after zooming or highlighting, even after restoring the camera. You do not need to save the assembly for the checker. Keep any design edits you made yourself.

## What each run checks

| Run | Circuit Clearance & Connections | Sealing & Plugging |
| --- | --- | --- |
| Circuits only (default) | Measures clearances, traces drilled passages and checks connections across selected parts. Flags potential cross-feeds and paths that go nowhere. | **Not checked** means hardware verification is still pending. |
| Full assembly check | Repeats the circuit checks and accounts for installed closures and connections when evaluating dead ends. | Checks modeled plugs, rings, fittings, exposed face seals and related hardware. |

In a circuit-only run, an open port, including an SAE port, can be a future supply or delivery point. A recognized Koenig (CV) seat with a native counterdrill counts as access for a plug, even before installation. It cannot supply a circuit. A path with two possible connections may become a dead end once the full check identifies installed plugs.

**Clamp ports only** marks purchased 14-6209-01 clamps in an assembly. A fixture passage must line up with the .438 in opening and the checker looks for a single coaxial .125 in feed starting .005 in behind the face. The trace ends at that inlet. Check the clamp seal separately. Supplier finishes, mounting holes and internal machining on these clamps do not start circuits or generate local clearance checks. In the fixture itself, a real passage still needs clearance to a nearby screw hole.

## Include external lines

The assembly checkbox starts off. It applies on the next run and works with either stage. Select the drilled parts and clamps to check, or use **All Visible Parts**. Show the routing and its fittings. Visible routed tubes are gathered separately, including BOM-excluded stock with a placed body override. Each instance has its own geometry and color. A manual selection also reads potential fittings at the tube ends. Add any unselected drilled parts at those fittings to complete the trace.

Expand an external connection issue to inspect the tube and fitting. Click a path to see it in yellow. **Reset view** clears these highlights. Open or ambiguous connections and color discrepancies stay available for review.

- The reader looks for native tubes and overridden part bodies with two annular ends and continuous cylindrical or bent walls. It uses the occurrence style. Ordinary stock files, sketches, solid sweeps, flexible hoses without this topology and some imported routes may be missed. Hover over the active file name to compare the completed scan's line count with the visible geometry.
- A socket needs a unique opposing axis, an end within .002 in and a socket diameter from the tube OD through .010 in larger. These thresholds identify modeled connections. They do not specify manufacturing fits. The checker follows shared inside walls through steps, bends and tees, then checks for a stem inside an aligned SAE tap or colored clamp side port.
- The complete Solid Edge style name identifies a circuit, including its finish. For example, **Green** and **Green (dull)** can identify two clamp circuits, while **Red** and **Red (dull)** can identify two unclamp circuits. A physical path joining different styles flags a possible cross-feed under **Fix**, even when the swatches look alike. Color alone never joins separate paths. A path that joins only clamp side ports needs a manual supply check.
- An unused mounting inlet can end at a backing or plug if the same clamp has a matching external feed. The checker requires one matching side port, an aligned fitting and a tube connected at both ends. The spacer passage, clamp feed, side port and tube must share the complete circuit style. It keeps the two paths separate. A different clamp instance, finish or loose tube cannot excuse a dead end.
- Enable **Include seals and plugs** to check the unused inlet for a matching plug or an O-ring and a mating face. Missing closures still produce errors. Clearance settings still measure drilled passages only. Review external routing clearance, bend limits and hose ratings separately.

## Compare fitting threads

Select **Include external lines** and **Include seals and plugs**. Show the tubes and fittings, include the parts with the mating ports and click **Run checks**. Expand the fitting groups in **Sealing & Plugging** and click a row to locate the joint.

For a fitting stem aligned with a drilled SAE port or a clamp side inlet, the checker compares the native thread callouts at that connection. It checks nominal size, pitch, series and hand for supported straight inch and metric threads with explicit pitch. Check thread fit classes and engagement depth separately.

Use a Solid Edge **Thread** feature on the fitting end that enters the port. Use a tapped **Hole** or an internal **Thread** feature on the port. Confirm the actual thread specification before adding a feature. A smooth cylinder, a face style named **Thread** or a supplier file name cannot establish thread pitch.

- **Fix — Fitting thread mismatch.** Compare the fitting and port callouts with the intended size, pitch, series and hand. Correct the fitting or the tapped port and run the checks again.
- **Review — Fitting thread needs verification.** The checker could not establish a unique match from the available thread data. Check both specifications and add any missing features.

Matching threads produce no finding. Seal and plug checks run independently. A plug and a fitting occupying the same port still require correction. Verify fitting seating, seal compression and leak tightness separately. Open or ambiguous connections stay under **Circuit Clearance & Connections**.

## Review results

The two tabs show only findings that need a fix or review. A **Not checked** badge means the hardware check has yet to run. Matched items still contribute to the checks and the trace. Each heading expands to show every location in that group. Keep several groups open to compare results on the same screen. Click a heading again to collapse just that group.

Click an individual row to see its location. Solid Edge highlights a clearance pair in cyan and magenta or a circuit trace in yellow. Hover over **Reset view** for the measured faces or the list of parts on the highlighted circuit. Click **Reset view** to clear the preview and return to the starting camera. The checker respects subsequent manual camera changes.

Click a measured gap to see a gold line connecting the two closest points, with the minimum distance in inches. The colored dots correspond to the highlighted faces. The line stays visible through the model and follows pan, rotation and zoom. If the dots overlap, rotate the view. The label shows the 3D distance even when the line looks shorter at an angle.

The line is temporary and never creates CAD geometry or a saved dimension. It hides when either endpoint leaves the view. Contact, unmeasured pairs and bulk slider previews have no distance line. Choose another result or click **Reset view** to clear it.

**Trace circuit** follows the selected finding when it belongs to one connected route. If a row belongs to several routes, select an individual path to avoid tracing the wrong circuit. **Quick guide** and **Back** preserve the current results.

## Parts inside subassemblies

Open the main assembly. The parts list includes eligible parts at every level. Search for a part or any containing subassembly. For example, in 17733, search for `BODY 17733` or `SUB ASSY, CHUCK`. Hover over the part name to see the complete path, such as `SUB ASSY, CHUCK 17733.asm:1 / BODY 17733.par:1`.

Check each occurrence you need along the circuit, including both sides of a joint. A part used in two subassemblies has a separate row for each placement. Hover over a location to see the full path.

## All Visible Parts

**Choose parts** groups copies of the same model file across subassemblies. The number on a group shows selected copies out of total copies. A filled square means a partial selection. Check the group to select eligible visible copies. Clearing it also clears any hidden copies previously selected by hand. Use **+** or the right arrow to pick individual copies and **−** or the left arrow to collapse. Search lists matching instances individually. Expanding and collapsing leave the selection unchanged.

The picker shows each occurrence's visibility and availability. A dot shows the first detected circuit style. Inactive parts are marked for activation. **Run checks** refreshes the visible selection at every assembly level when **All Visible Parts** is selected. Hidden parts, parts inside hidden subassemblies and hidden connection hardware are excluded in this mode. Show the required plugs, fittings and rings before checking. A hidden seal can otherwise appear to be missing.

If activation reveals a part without a valid single solid, **All Visible Parts** continues with the other parts. Review the component warning for the skipped file and its occurrences. The selected count updates to the parts actually scanned.

A visible component excluded from the BOM or from reports can still have a mating port. In either selection mode, the checker looks across a drilled face-seal recess for a single opposing opening on the component's mounting face. It compares the axes and installed port centers within .002 in. Oversize openings, competing ports and misalignment need inspection. The trace stops at the port. The component's internal holes and finishes stay out of the clearance and circuit checks. Hidden components and reference geometry cannot supply this match.

**Port aligned** means the passage lines up with an opening on a component whose solid failed validation. Click the row to highlight the valid passage at the mating face. Check the supplier drawing for internal flow and sealing. The separate component warning remains. The checker never traces through the invalid solid, measures its clearances or credits it with a verified seal or delivery.

This review is available in **All Visible Parts** with or without hardware checks. It uses the installed position of a circular recess in a flat face and a concentric ring-shaped surface reaching that face. It needs one opposing drilled passage within .002 in of the recess center, inside the ring opening. No manufacturer name, port size or catalog number is required. Hidden components, unreadable profiles, loose rings and ambiguous matches cannot establish alignment.

Manual selection allows hidden occurrences. Show them before previewing their faces. Show hidden, inactive subassemblies and reload the list to see their parts. A full check with manual selection uses the assembly hardware inventory, including accessible hidden installed items. Editing the checkmarks switches to manual selection. Reload the active file after a document change.

The checker temporarily activates components when it needs their geometry and returns them to their previous activation state after scanning or previewing. It can reuse one solid for repeated occurrences of the same file. Each occurrence keeps its own placement, connections and results. **Cancel** stops after the current Solid Edge operation and discards unfinished results.

## Circuit colors

Apply a distinct Solid Edge face or feature style to the drilled cylindrical walls of each circuit. Use the same style along that circuit. Custom styles appear by name with swatches from Solid Edge. Styles are matched by name without regard to case. Assembly overrides, outside cylindrical surfaces and styles matching the body, part or thread defaults do not identify a passage.

Individual face paint takes priority over the feature color. The checker reads the displayed style ID for faces with inherited paint and for mirrored bore walls even when the mirror has no color. Each wall needs its own consistent style ID. This keeps **Green** and **Green (dull)** distinct. If display data is missing or ambiguous, the checker retains the original feature color or leaves the wall unclassified. Body, part and thread finishes remain excluded. The original solid supplies the geometry for all connections and distances.

The exact style name **Thread** is reserved for the Solid Edge thread finish, even when a library part has no default thread style. An isolated nut with that finish cannot start a circuit. A threaded port connected to a passage still participates in tracing, clearance and applicable hardware checks. A nearby threaded hole can still limit clearance to a passage. Other style names such as **Thread feed** remain available for circuits.

Counterbores, countersinks, spotfaces, plug seats, face-seal recesses and drill tips may be plain. Paint on an entrance alone does not establish the color of the underlying drill. The checker recognizes a split drill wall from its common axis and shared geometry.

If no colored passage is found, or a detected circuit drill lacks color, the scan pauses before clearance measurement. Click a listed drill to zoom to it in yellow. Choose **Close** to stop, correct the colors in Solid Edge and reload the file.

To continue the current scan, click **Allow Un-colored Holes**. **No** and closing the small warning return to the missing drill list. **Yes** continues with the same parts and an amber reminder on the results. This choice expires after one run. It does not assign colors or change the model. Traces and clearance checks start from colored passages. Without any colored passages, the checker reports that no circuit traces or passage clearances could be calculated.

The checker looks for uncolored branches on connected paths, including selected mates, and independent paths with a recognized fluid opening. Ordinary screw holes and uncolored hardware do not require paint. A completely uncolored isolated drilling without identifiable port, plug or seal geometry can be indistinguishable from an ordinary hole. Compare with the circuit schematic.

## Air sensing outlets

Use **All Visible Parts** or select both the part stop and its fixture feed. In **Options**, **Max air sensing Ø** starts at **.0625 in**. Enter a positive value and click **Run checks** to apply it. **Restore defaults** resets the diameter along with the two gap limits.

- The checker compares the actual diameter at the open tip with the maximum, including an exact match. The passage may step down to the tip or run straight through a short stop.
- A sensing path needs one aligned fixture connection with a recognized face-seal recess on either side and an open outlet opposite it. The checker follows a single coaxial bore through its steps. Branches, threads, conflicting openings and unsupported geometry keep their ordinary checks. Diameter alone cannot establish the purpose of a hole.
- A bare sensing tip with one unambiguous colored fixture feed uses that circuit for clearance checks. This leaves the model unchanged. Color other drilled passages as usual.
- A circuits-only run identifies the geometry. **Include seals and plugs** also requires a matching O-ring at the fixture joint. Missing or incorrect rings remain errors. The outlet counts as a delivery point. The checker still reports unresolved feeds.
- A recognized outlet stays on the traced path. Unresolved openings still need review. Verify the intended sensing points against the schematic.

## Review clearances

- Both limits default to **0.250 in**. Each part is measured independently. One limit applies to different recognized circuits, the other to passages near other bores. Holes of the same circuit color are exempt.
- Gap distances display to three decimal places. The checker compares the full measurement with the limit before rounding. A gap exactly at its limit is acceptable. A slightly smaller gap can round to **0.250 in** and still appear for review at the **0.250 in** limit.
- The checker uses native minimum distances or a shared edge. **Contact** means touching or intersecting faces. Check for an intentional connection. **Review** means a positive gap below the target. **Unmeasured** means a candidate could not be measured. Hover for details.
- At an outside cylindrical wall, a recognized native Koenig (CV) counterdrill provides plug access. The checker skips only the contact between the counterdrill rim and that wall. Other contacts and gaps still count. **Sealing & Plugging** checks the installed plug size, orientation and seating datum.
- Enter new limits to filter the measured results immediately. A target beyond the previously measured range requires **Run checks**. Each scan measures at least 0.500 in for both limits.
- Drag the slider or use **Highlight all** for a temporary shared cutoff from 0.000 to 0.500 in. Both sides of each qualifying measured pair appear in magenta. **Clear highlights** or **Reset view** returns to the two configured limits. The highlighted pair count appears beside the button, and the affected groups expand in the list.
- A single gap between two circuits appears once. Both component names may match since wall thickness is measured within a single occurrence. Contacts and below-target gaps are separate from circuit integrity errors.

### Include or exclude counterbores

**Exclude face-seal and SAE port counterbores** is checked by default. Find it in **Options** above the tabs. Clear the box to include the recesses. Switching the option updates the clearance results and the slider's pair selection without another scan. Circuit tracing and hardware checks still use the complete geometry.

- With the box checked, the checker skips recognized face-seal recess walls and floors on either side of a clearance pair. It still checks the underlying drilled passages.
- The clearance and sealing checks use the same .052 in deep face-seal sizes. They recognize .375 and .380 for a 3/8 ring, .4375, .438 and .440 for a 7/16 ring, and .625 and .630 for a 5/8 ring. These are individual modeled diameters. Intermediate diameters do not automatically qualify.
- The clearance and seal checks recognize a .250 in diameter × .052 in deep face-seal recess when its annular floor steps down to a smaller coaxial drill. A blind .250 in hole stays in the clearance check. In 18722, Hole_56 to Hole_50 measures .113 in at the drill and .033 in at the recess.
- At recognized SAE #2, #4, #6, #8 and #10 ports, the exclusion covers the outer spotface wall, floor, entry chamfers and short entrance land. The tapped bore and deeper drilling remain in the clearance check. A close pair can still appear if the deeper walls also fall below the limit.
- The checker retains openings with conflicting thread information or an ambiguous entrance. A coaxial step may inherit a single circuit color for clearance. This inference cannot satisfy the drill color check. Exterior rounds identified by multiple surrounding planes are excluded.

## Review circuit integrity

Start with the **Fix** groups, especially paths connecting different colors or finishes. Expand a **Review** group to check the individual locations against the intended design.

- **Circuit dead ends** flags a path with no external opening or no possible supply and delivery pair as **Fix**. A joint inside a path continues it. A full check counts a seated plug as a closure. Neither supplies fluid. Click the trace to highlight all connected faces in yellow.
- **Possible dead ends at joints** flags each port facing a solid surface or a blind seal pocket for **Review** on the circuit tab. Click the joint to inspect both faces and confirm the stop is intentional. Other branches may still carry flow. A matching O-ring leaves the review in place. The verified external-feed exception above still applies. Check missing seals separately under **Sealing & Plugging**.
- After a full check, **Missing mates** shows exposed face-seal ports. Click a row to inspect its recess. A single port can have a matched O-ring, a missing mating component and a dead-end trace. In **All Visible Parts**, hidden components cannot serve as mates.
- A full check of a smaller selection also looks across a plain opening for a recognized face-seal recess in a mating part, even if its feed is uncolored. The checker looks for a unique opposing seat, a smaller concentric bore at the seat floor and a separate matching O-ring. The trace stops at this interface. Select the mating part to trace its internal drillings. A bounding box alone cannot establish a match.
- At a drilled outlet on a chamfered nose, the trace stops at the end face when the outside chamfer leads back to the larger concentric outer wall. The opening stays in the check. Verify the intended outlet against the schematic.
- A stepped bore fed from the end counts as a delivery when one aligned, close-fitting plunger covers the plain mechanical side holes. The trace stops before the running bore and covered retainer or vent holes. The feed and nearby holes still receive clearance checks. Missing, shifted or ambiguous plungers keep the usual reviews. Verify sealing and full travel separately.

| Result | What to check |
| --- | --- |
| Fix | A required modeled item is absent, unresolved, misplaced, duplicated or incompatible, a pocket has no unique feed or mating surface, or a circuit has conflicting colors or a dead end. |
| Review | Check design intent for an unknown opening, unknown supply, inconsistent color, possible block-off or unverified joint. |

A broken file link can leave a name and placement in the assembly. Confirm file availability before ordering parts. The face-seal check requires a recognized ring family, resolved geometry, usable bounds, axis and center at the correct seat. The 0.002 in matching allowance compares CAD placements only.

## Piston chambers and O-rings

For a complete check, show the body, piston, end cap and installed rings. Choose **All Visible Parts** and turn on **Include seals and plugs**. For a manual full check, select the drilled bodies. The checker also reads nearby piston hardware without adding those parts to the passage or clearance selection.

A feed may open into the larger step of a piston bore across a shoulder or taper. The checker looks for the piston groove inside the running diameter and verifies the ports lie on opposite sides of the groove. A round O-ring may sit against either shoulder of a wider groove when its section, inside and outside diameters, alignment and position match. A missing separating ring produces a **Fix** in the hardware check and leaves the possible cross-feed flagged.

- **Circuit Clearance & Connections** traces the feeds on either side of a piston groove. Feeds on the same side still communicate. A separate drilled bypass still counts as a connection. With hardware checks off, select the piston along with the body to check intended separation before installing rings. This mode makes no claim that the seals are present.
- For a matched piston chamber, the clearance check skips direct contact between a colored feed and the chamber wall or its turned entrance. Other contacts, drilled bypasses and positive gaps to other features still count. This applies independently to each installed body, with either counterbore setting.
- **Sealing & Plugging** checks the separating groove and supported smaller end grooves independently. A missing ring produces a **Fix**. Click the location to highlight the empty groove in cyan and the opposing bore in magenta. In a full check a missing or unconfirmed middle ring leaves the possible cross-feed and chamber contacts flagged. An absent end ring has its own finding.
- Expand piston or O-ring findings to inspect the indicated chamber or seal location. Use **Reset view** when finished.

Recognition uses the axis, stepped bore, opposing shoulders, cylindrical lands and seal profile at each installed position. It supports axis-aligned turned features in part coordinates, including rotated assembly occurrences, and single-face annular seals with modeled installed dimensions. An unrelated nearby ring or a part name cannot establish separation. Check unclear profiles, ports crossing the seal band, other groove styles, seal compression and the full stroke separately. The result describes the current CAD position only.

## Coverage and limits

- The scanner supports single-solid .par occurrences at any depth in accessible assemblies. Reference, excluded, suppressed, missing and assembly-specific components are outside this selection. Each occurrence keeps its own placement and face IDs. Circuit paths use only selected parts. A full check also reads installed hardware inside accessible subassemblies.
- Colored bore walls seed paths. Shared edges connect unpainted steps, tapers and drill points. Broad faces and shared spotface floors stop traversal. Independently drilled branches keep distinct traces even if they have the same color.
- Opposing cylindrical mouths on flat faces are compared in assembly coordinates. Faces must be normal to a local part axis, but parts can be rotated in the assembly. Matching requires unique opposing openings with center separation at most .002 in and axes within the parallel check. Misaligned or ambiguous candidates stay separate. A blind pocket or a solid face found by a ray through a recognized gland is a possible block-off for review. Verify the whole sealing land.
- Conflicting main-bore colors flag possible cross-feed. A different color confined to an access seat, tap or smaller fragment of the same cylinder gets a separate color review. A single trace never proves that every intended port was drilled.
- Checks supported SAE #2, #4, #6, #8 and #10 seats, #4 straight and elbow fittings with known mounting datums, CLR and JNA inlets, and MB-850 Koenig 5, 6, 7, 8, 10 and 12 mm seats. The #2 HP5ON, #8 and #10 models use their own bearing-face offsets. A compatible stepped bore and matching installed hardware can establish a placement match on a copied feature with missing native metadata. Check the thread or hole type separately in that case.
- **Review** shows a seating adjustment when one correctly sized, aligned plug is still in the bore but its seating depth is off by more than .002 in. Each row gives the distance and direction from the expected seat. Correct the assembly placement and rerun the check. A warning does not certify sealing or count as a matched plug. A missing, wrong-size, reversed or off-center plug, or a displaced plug without evidence of engagement, remains a **Fix**.
- An imported plug can have a readable placement and an invalid solid. The checker reports the invalid body separately for visible, active plug models. Inspect this solid even if the placement matches.
- Checks .052 in deep face-seal pockets for .250, .375, .438, .500 and .625 OD rings, including the rounded pocket sizes listed above. Checks .1875 transfers into supported spacers, clamp feeds and modeled plunger seals. The library names, datum locations, axes and centers must agree. The checker measures legacy .250, .438 and .500 rings in part coordinates so rotating a ring in the assembly does not change its measured diameter. Repeated instances need separate hardware.
- Compare with the fixture schematic. Check unrecognized openings, external components, nonstandard seats, interrupted faces, banjo screws, and downstream seals manually. The software does not certify seal compression, leak tightness, pressure capability or valve operation.

## Build and test

Run `Test.cmd -Network17729` with assembly 17729 active and its plate, two spacers, Y locator and three clamps visible. Both modes check the six feeds through to the clamp inlets and reject screw-hole traces and purchased clamp gaps. The test permits the two uncolored Hole_65 drills in the plate for that scan only.

Run `Test.cmd -Network17732` on the original assembly 17732 to exercise the result tabs on a full **All Visible Parts** scan. This test allows the three known uncolored mounting plate drills for the test run, verifies that the three visible M8 nuts generate no circuit findings and checks that all 11 SAE ports remain matched.

Run `Test.cmd -Network17733` with the original Assembly 17733.asm active, both chucks visible and changeover E displayed. The test checks 125 solid occurrences, the four plate-to-body connections, four joint rings, four nested plugs, six piston rings and **Reset view**. It requires separate green and red traces through both chucks without an uncolored-drill override.

With the original Assembly 17863.asm active, run `Test.cmd -Parts17863` to toggle the four mirrored risers together and individually in a test picker. Run `Test.cmd -Network17863` for both mirrored tombstone feeds and four stepped piston chambers. This test allows uncolored drills for one full scan and omits each OD ring separately in memory. It verifies the missing-ring error is attributed to the correct occurrence without modifying the assembly.

Run `Test.cmd -Teeter17863` on that assembly to check both counterbore settings across the eight visible teeter blocks. The .1125 in recess gap drops out when excluded. The .300 in drilled gap still appears at a .301 in slider setting.

With just the original tombstone 17863.par active, run `Test.cmd -Tombstone17863`. The test checks all five intersecting violet walls, allows the nine remaining uncolored drills for this run and compares all thirteen gap measurements with the original results.

Run `Test.cmd -Network17734` with Assembly 17734.asm active and both clamps visible. The test checks the red and green alignment reviews, the invalid-solid warning, the existing valid clamp connections, separate circuit traces and plate-only zoom and reset.

Run `Test.cmd -Network18722` with ASSEMBLY_18722.asm active. This opt-in UI test checks all six blue Hole_70 connections and O-rings with **Select circuit parts** and the **All Visible Parts** default. Both runs check the two Hole_54 and two Hole_56 ports against the four matching gripper openings and individual .250 OD rings. The gripper bodies stay outside both clearance lists. The test verifies the six .040 in Hole_19 outlets at the .0625 in limit, then lowers the limit to .039 in and checks that the same tips require color again. It also checks the 15 tubes, 30 socket matches, 22 fitting outlets, two possible cross-feeds between dull and plastic styles, both component labels, the gap slider, closest points, joint and full-path previews, view reset and activation cleanup.

The full 18722 run also checks 22 distinct 7/16-20 UNF right-hand thread pairs, including 12 plate taps and 10 clamp inlets. Matching pairs stay out of the findings. The offline tests cover wrong sizes, pitches, series and hands, conflicting evidence, unthreaded parts and unrelated threads at the other end of a fitting.

Run `Test.cmd -Piston17733` on that same assembly to test each missing ring separately. The test omits one occurrence at a time from the in-memory copy, verifies the failing groove and the five remaining matches, previews the empty middle groove on both chucks and checks a manual selection of the two bodies. It never changes component visibility or removes a CAD part.

Run `Test.cmd -PlugAssembly -PlugWindow` with the original Circuit Checker Test Assembly.asm active. The test checks default selection and **All Visible Parts**, then exercises both stages, the grouped results, options, zoom, highlight colors and camera restoration. Both stages detect 14 dead ends. The full check matches 16 plug placements and three rings, with 11 fully plugged paths, three blind face-seal paths and three missing mates. The original 2_HP5ON-S_1.par reports an invalid solid in Solid Edge. All 20 occurrences participate in the assembly check. The 19 valid solids are available for passage scanning. The local CAD specimen stays out of the release and repository.

Use Solid Edge 2026 interop libraries and the x64 .NET Framework compiler. Run `Test.cmd -Window` for offline regression tests. `Test.cmd -WindowLive` exercises the original Assembly 21922.asm with the base plate and front, LH and RH manifolds selected. `Test.cmd -WindowAll` uses the visible part inventory. On the unmodified test assembly the checker identifies 12 uncolored .3125-inch feed drills on the base plate. Both live tests check the warning and its zoom/restore behavior, then rerun on the three manifolds. If the feeds have been painted, the original four-part test checks 11 paths, 45 through-connections, four block-off reviews, 49 joint rings, 16 external rings, 94 plugs and 19 fittings. The optional `Test.cmd -Live` targets the original 17729 assembly with missing hardware links.

Use `Test.cmd -WindowAllow` on the original 21922 assembly to decline, then accept the warning and verify both stages of the four-part scan. Use `Test.cmd -Activation` with the visible, inactive tie bar to test activation and restoration after cancellation and an uncolored part warning.

Run `Build.cmd` for the executable, artwork and ZIP. With previous Checkers closed, use `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\WindowLifecycle.ps1` for package checks. To start automatically on the default selection, launch with `-inspect` for circuits only or `-inspect -hardware` for a full assembly check. Add `-external` to start with external lines selected.
