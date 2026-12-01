# Callout Part Display

Open the assembly draft in Solid Edge and run **Compiled Executables/Callout Part Display v1.2.exe**. The macro reads the saved **settings.xlsx** on each launch, then follows tagged callout leaders on all working sheets to the corresponding part occurrences. In section views the macro applies the settings in every cut segment. Review the drawing and save it in Solid Edge.

## Edit the display settings

Edit the workbook in this project folder. To deploy elsewhere, copy the executable and workbook into the same directory. The macro checks beside the executable first, then the project folder when launched from **Compiled Executables**. The results window shows the workbook it read. Excel can be closed when the macro runs.

To add a style, enter its `%TAG` in a new column in row 2 of the first worksheet, starting at column E. Fill in the labeled rows below it, then save. A new column can also be a copy of an existing one. The supplied columns are `%REF`, `%UC`, `%HID` and `%NORM`.

| Workbook setting | How the macro applies it |
| --- | --- |
| Show | X shows the part. A blank hides it. A part that is already visible keeps its current mix of visible bodies and hidden construction geometry. |
| Derive “Display as Reference” from Assembly | X lets the assembly control reference display. A blank enables the explicit setting below. |
| Display as Reference | With derivation off, X enables reference display and a blank clears it. |
| Visible edge style | Enter a Solid Edge linear style name such as `VisibleReference` or `Phantom`. A blank retains the current style. |
| Hidden edge style | A style name enables hidden edges with that style. A blank turns hidden edges off. |
| Show edges hidden by other parts | X enables this option. A blank clears it. |

Tags match as separate tokens, case-insensitively, in any of the four native callout text fields. If tags compete for one occurrence in one view, the **rightmost matching column in row 2** takes precedence. The macro reports unresolved leaders, unavailable styles, and workbook errors in its results.

## Build and test

Run `Build.cmd` to compile the standalone x64 .NET Framework executable. Run `Test.cmd` for the offline regression checks.

With Solid Edge running, use 64-bit Windows PowerShell to run `tests/Verify21930.ps1 -DesignFolder <21930 folder>` with the supplied workbook. The test verifies a saved and reopened draft copy, all cut segments, the two hidden-edge modes, and an edited style and added row 2 column in a separate workbook using the same executable.
