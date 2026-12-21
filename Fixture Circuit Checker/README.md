# Fixture Circuit Checker v0.4

The clearance check reads one Solid Edge part. It does not change, update or save the model.

1. Open a single-body part or an assembly in Solid Edge. Run **Compiled Executables\Fixture Circuit Checker v0.4.exe**.
2. Click **Load active file**. For an assembly, select an active top-level part. Mounting plates appear first. To check a part inside a subassembly, open the part directly.
3. Set the two minimum clearances in inches. **Between circuits** compares bores of different recognized circuit colors. **Passage to other hole** compares a color-coded bore with other cylindrical geometry, including modeled screw holes, dowels, pilots and counterbores. Both start at **0.250 in**. Enter a positive decimal value in either field. **Restore defaults** returns both to 0.250 in.
4. Click **Check clearances**. Changing a target or selecting a different part clears the previous results. Run the check again after editing the model. The settings last for the current window only.
5. Click **Highlight all** or move the slider to inspect all measured pairs below one clearance. Click a row to zoom to a single gap. **Cyan** outlines the passage and **magenta** outlines the other feature. Use the up and down arrows to move between results. Ctrl-click and Shift-click still select multiple rows for copying.

## Reading a file

**Load active file** shows the component count while reading an assembly. During **Check clearances**, the results area shows the part name, elapsed time and progress through feature styles, faces and passages. Each bar counts completed items in that stage. **Cancel** stops the scan after the current Solid Edge call and discards partial results.

## Highlighting all close holes

The slider starts at **0.250 in** and runs from 0.000 to 0.500 in. Drag it or use the arrow keys for 0.001 in steps. The grid follows the slider. Solid Edge outlines both sides of every qualifying pair in magenta, including contacts for any positive setting. Exactly equal gaps stay out. At zero the highlights clear. Unmeasured pairs can appear for review and receive no bulk highlight.

The slider temporarily uses one cutoff for both checks and preserves your two typed limits. The scan measures the entire slider range, plus any higher typed limits, so dragging needs no rescan. If you click a row, move the slider or click **Highlight all** to return to the group. **Restore view** clears the highlights and returns the grid to the two typed limits.

## Inspecting a clearance

The checker centers the view between the closest points and keeps the current viewing direction. For a contact, the center is the point of contact. For an unmeasured pair, the view fits both face ranges. A patterned hole highlights only the affected member of that feature. In an assembly, the outlines follow the selected occurrence. If the part is hidden, show it before inspecting a result.

**Restore view** removes both highlights and returns to the view from before the first click. Starting a new scan, reloading, changing a target or part, and closing the checker clear its own highlights. Automatic cleanup preserves a manual camera adjustment you made after zooming. If you switch documents or edit the plate, reload and run the check again.

## Reading the results

| Status | Meaning |
| --- | --- |
| Review | A positive measured gap is below its target. Review the exception in the design. |
| Contact | Faces touch or share an edge. Check for an intentional connection, a plug or an unwanted intersection. |
| Unmeasured | Solid Edge could not return a valid distance. Hover over the status for the error. |

The grid shows the nearest qualifying pair of faces for each bore pair. The feature names and Solid Edge face IDs identify the locations in the current model. Select rows and press Ctrl+C to copy measurements. The scan uses unrounded distances. A gap exactly at its target is acceptable.

## Scope

The scan reads Green, Red, Blue and Violet face styles and feature styles. A face override takes priority. Confirm your model uses these style names for passages. A color alone does not establish the function of a circuit. Unrecognized colors are treated as other geometry. If no recognized cylindrical passage is present, the scan stops.

The checker treats all bores of one recognized color as a single circuit for clearance checks. It skips same-color pairs even when their branches are separate. Each bore is still checked against other circuits and unclassified holes. Use distinct colors for circuits that need clearance from one another.

The checker groups connected coaxial steps and includes identifiable drill tips and shoulders. It uses bounding boxes to eliminate distant candidates and Solid Edge MinimumDistance for actual gaps. Other cylindrical surfaces can include rounds or bosses. Exposed access bores, connected branches and uncolored ports can appear in the review list. The reported separation is between modeled faces and may cross an existing opening.

This release checks local clearances. It does not verify flat outside walls, all pocket surfaces, hidden thread envelopes, tolerance accumulation, circuit continuity, plugs, seals, or pressure performance. The operator decides which exceptions are acceptable.

## Build and verify

Run `Build.cmd` on a workstation with Solid Edge 2026 and the .NET Framework 4.x compiler. The executable, ZIP and toolbar icons go to `Compiled Executables`. The program icon is embedded. Run `Build-Icon.ps1` to regenerate the ICO and PNG in `Assets` from the drawing code.

- `Test.cmd` runs the offline regression suite. Add `-Window` for the settings controls.
- `Test.cmd -Live` checks the first listed part in the active document at the defaults and rechecks both settings independently using the measured gaps. `Test.cmd -WindowLive` exercises the reading timeline, cancellation, restart and return to the results grid.
- `Test.cmd -Inspect` scans the first listed part and temporarily changes the view to verify sorted-row inspection, slider updates, highlight replacement, camera restoration and cleanup. Use a visible test plate with multiple results, a contact and at least one positive clearance below target.
- After building, run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\WindowLifecycle.ps1` with no other copy of the checker running. It tests disposable copies extracted from the ZIP.
