Basic Detail Assist Start Tool for Round Parts
Version 0.10.0

Run Compiled Executables\Basic Detail Assist v0.10.0.exe on the Solid Edge 2026 workstation. Keep the Template folder beside the executable. The original shortcut name in this folder also launches this release. The imported 0.9.2 release is in the project archive at !OLD-OBS\2026-12-07 macro cleanup\Exclude\Basic Detail Assist Start Tool for Round Parts\Versions\v0.9.2.

Choose a saved round .par file, units and drawing name. The starter creates a new .dft beside the model from normal (new design).dft. It starts on B-size at 1:1 with a shaded ISO. During the layout preview you can choose a sheet and scales, move the views, or refresh an optional named ROUND PROFILE.

Review the five saved stages in Solid Edge.

1. Drawing views, cutting plane, aligned section and shaded ISO.
2. Center marks and centerlines.
3. Chamfers and radii. Add native dimensions manually when applicable.
4. Linked diameters and overall length. Add other linear or angular dimensions manually as needed.
5. Blank hole-group leaders and standard notes. Fill the leaders manually or with Turbo Callouts, and place the required notes.

The review window stays open while you edit the draft in Solid Edge. Save edits and review again keeps you at the same stage. Approve and continue advances one stage. Stop here saves the current draft and ends the run. You can reopen that draft for manual work in Solid Edge. The starter refuses an existing output name.

The macro preserves the approved view positions. Section diameters use physical edges wherever available, including a single remaining physical trace on an interrupted land. The stage-four review identifies any diameters that require the named profile as a fallback. Physical length excludes construction and reference geometry. The native Base-origin point-on relationship is applied to intersected cutting segments and verified after reopening. Dimensions begin at five inch decimal places, with four metric places in dual mode. Manual precision and placement edits carry forward.

Stage and geometry records are saved under Basic Detail Start Reports beside the model. The run folder also keeps last-approved.dft, a recovery copy taken before the most recent automatic stage. The current drawing is the named .dft beside the part. The macro holds native read-only access to the part during drawing generation. The explicit profile-edit pause restores write access if it was available at startup. The macro checks the source file hash at completion. Radii, chamfers, angles, manufacturing tolerances and feature-specific machining notes remain manual or can be supplied by the appropriate detailing macro.

Build.cmd packages the executable and template. Build.cmd test runs completion and review regression tests. Build.cmd test cad exercises Solid Edge on a temporary copy of the locally supplied Examples\Body_18111\body_18111.par. Build.cmd test cad-dual checks changing precision, reviewing the same saved stage again, and stopping before notes. tests\Lifecycle.ps1 tests duplicate launch, close, replacement and relaunch.

Icon designed by Design Circle from Flaticon.
https://www.flaticon.com/free-icon/drafting_8004321
