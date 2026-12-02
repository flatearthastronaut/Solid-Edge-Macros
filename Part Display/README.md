# Part Display

Open the assembly draft in Solid Edge and run **Compiled Executables/Part Display v1.11.exe**. The macro reads the saved **settings.xlsx** on each launch, then follows tagged callout leaders on all working sheets to the corresponding part occurrences. In section views the macro applies the settings in every cut segment. Review the drawing and save it in Solid Edge.

## Choose drawing views

After scanning the draft, Part Display groups drawing views by sheet. Each detected tag occurrence gets its own column, in workbook order. Repeated tags appear as `%REF (1)`, `%REF (2)` and so on, even when their leaders point to the same part. Each column has independent destinations, target and instance choices. The tag key lists every tag from row 2 of the workbook once, in column order, with its description and any example picture. The four supplied tags appear in a bordered two-by-two grid, with %REF and %UC above %HID and %NORM. Each cell shows its description on the left and example picture on the right. The full key is visible even in a drawing with no tagged callouts. Additional workbook tags follow in column order and the key adjusts to fit. A detached tag appears with **Unresolved leader** and is listed in the results.

The **Referenced part** row shows the leader-connected occurrence, including its `:number`. Under **Instances**, **Leader instance** is the default. Select **All instances** to apply the tag to every placement of that same model file in the callout's view and any views checked for the tag, including every cut segment. Different linked occurrences under the same tag have separate controls. Hover over a part name for its source callouts and file path. If Solid Edge cannot identify the model file, the leader instance can still be used.

**Apply to** defaults to **Part**. If the part sits inside a subassembly, the dropdown also lists that subassembly by occurrence name. Select it to apply the settings across that assembly placement. **All instances** then refers to placements of the subassembly file. A more specific tag on a child occurrence controls that child's display.

- Leave all boxes clear and click **Apply** to use each callout only in its own view.
- Check a box where a tag column meets a drawing view to copy just that tag to matching parts in that view. For example, you can check `%UC` for the isometric view and `%REF` for section B‑B. Use **Select all** or **Clear** beneath a callout column to change its eligible views across all sheets. Each repeated tag has its own button pair.
- **Local** identifies the view containing that column's callout. A dash means the column cannot be applied to that view.
- Click **Cancel** or close the menu to leave the draft as it was before the scan.

A tag aimed directly at an occurrence takes precedence over a setting extended from another instance. Within each group, a tag in the destination view wins, followed by the rightmost matching workbook column. Unresolved or ambiguous occurrences appear in the results for review.

## Edit the display settings

Edit the workbook in this project folder. To deploy elsewhere, copy the executable and workbook into the same directory. The macro checks beside the executable first, then the project folder when launched from **Compiled Executables**. The results window shows the workbook it read. Excel can be closed when the macro runs.

To add a style, enter its `%TAG` in a new column in row 2 of the first worksheet, starting at column E. Fill in the labeled rows below it, then save. A new column can also be a copy of an existing one. The supplied columns are `%REF`, `%UC`, `%HID` and `%NORM`.

The key describes the workbook settings automatically. To supply your own wording, enter `Description` in columns A–D of an unused row and write a description in that row under each tag you want to customize. Blank descriptions use the automatic wording.

Keep example PNGs beside the loaded `settings.xlsx`. Name each file after its tag without the percent sign, followed by ` example.png`, such as `REF example.png` or `UC example.png`. The portable ZIP includes the REF, UC, HID and NORM examples. Part Display reads the pictures each run. Click a thumbnail in the key to enlarge it.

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

With Solid Edge running, use 64-bit Windows PowerShell to run `tests/Verify21930.ps1 -DesignFolder <21930 folder>` with the supplied workbook. The test drives the menu on a scratch copy, compares the linked screw (:4) with all six instances across the principal view and both B-B cut segments, and checks all four views after save/reopen. It also verifies reruns and workbook changes.

`tests/VerifyNested.ps1 -PartFile <part with straight edges> -DraftFile <blank draft template>` creates a disposable nested assembly and two drawing views. It verifies part-only and subassembly selections, the outside part, and a rerun after saving and reopening.
