# Fixture Circuit Checker v0.1

The clearance check reads one Solid Edge part. It does not change, update or save the model.

1. Open a single-body part or an assembly in Solid Edge. Run **Compiled Executables\Fixture Circuit Checker v0.1.exe**.
2. Click **Load active file**. For an assembly, select an active top-level part. Mounting plates appear first. To check a part inside a subassembly, open the part directly.
3. Set the two minimum clearances in inches. **Passage to passage** compares color-coded bores. **Passage to other hole** compares a color-coded bore with other cylindrical geometry, including modeled screw holes, dowels, pilots and counterbores. Both start at **0.250 in**. Enter a positive decimal value in either field. **Restore defaults** returns both to 0.250 in.
4. Click **Check clearances**. Changing a target or selecting a different part clears the previous results. Run the check again after editing the model. The settings last for the current window only.

## Reading the results

| Status | Meaning |
| --- | --- |
| Review | A positive measured gap is below its target. Review the exception in the design. |
| Contact | Faces touch or share an edge. Check for an intentional connection, a plug or an unwanted intersection. |
| Unmeasured | Solid Edge could not return a valid distance. Hover over the status for the error. |

The grid shows the nearest qualifying pair of faces for each bore pair. The feature names and Solid Edge face IDs identify the locations in the current model. Select rows and press Ctrl+C to copy measurements. The scan uses unrounded distances. A gap exactly at its target is acceptable. Lowering the targets leaves contacts visible.

## Scope

The scan reads Green, Red, Blue and Violet face styles and feature styles. A face override takes priority. Confirm your model uses these style names for passages. A color alone does not establish the function of a circuit. Unrecognized colors are treated as other geometry. If no recognized cylindrical passage is present, the scan stops.

The checker groups connected coaxial steps and includes identifiable drill tips and shoulders. It skips direct same-color junctions and checks separate bores of the same color. It uses bounding boxes to eliminate distant candidates and Solid Edge MinimumDistance for actual gaps. Other cylindrical surfaces can include rounds or bosses. Exposed access bores, connected branches and uncolored ports can appear in the review list. The reported separation is between modeled faces and may cross an existing opening.

This first release checks local clearances. It does not verify flat outside walls, all pocket surfaces, hidden thread envelopes, tolerance accumulation, circuit continuity, plugs, seals, or pressure performance. The operator decides which exceptions are acceptable.

## Build and verify

Run `Build.cmd` on a workstation with Solid Edge 2026 and the .NET Framework 4.x compiler. The executable and ZIP go to `Compiled Executables`.

- `Test.cmd` runs the offline regression suite. Add `-Window` for the settings controls.
- `Test.cmd -Live` checks the first listed part in the active document at the defaults and rechecks both settings independently using the measured gaps. `Test.cmd -WindowLive` exercises the read-only scan through the form.
- After building, run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\WindowLifecycle.ps1` with no other copy of the checker running. It tests disposable copies extracted from the ZIP.
