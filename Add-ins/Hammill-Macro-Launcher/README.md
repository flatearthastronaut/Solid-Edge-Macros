# Hammill Add-ins v0.15

This add-in builds the **Hammill Macros** ribbon from local macros or a shared network folder. Solid Edge discovers the buttons at startup. A macro runs only when you click its button.

This single add-in combines the macro launcher, automatic **Component Display**, and the built-in **Cycle Places**, **Cycle Tolerance**, and **Cycle Subfix** commands. **O-Ring Finder**, **Add Sketch**, **Occurrence Viewer**, and **Batch Approval Export** are standalone macros. They do not require the BWH DLL. The existing Hammill launcher COM identity and `Hammill-Macro-Launcher` package/DLL filenames are retained so Macro Manager upgrades the existing installation rather than treating the combined add-in as a second product. The displayed add-in name is **Hammill Add-ins**.

Version 0.15 adds direct launch from a shared macro tree. Version 0.14 selects the Cycle Places family from the displayed units and text orientation. Version 0.13 adds folder selection and discovery of manually copied macros. Version 0.12 reads Cycle Subfix labels from the shared `Hammill.Subfixes.txt` file on each click. Version 0.11 adds Cycle Subfix to the Drafting group and refreshes the ribbon once while keeping existing IDs and icons. Version 0.10 adds the native Reference dimension type between Nominal and the first limit preset. Version 0.7 adds Nominal (no tolerance) after +/-.002 in Cycle Tolerance and renames the style command to Cycle Places. The shared dimension-style list introduced in v0.6 remains in Macro Manager's Available/source folder. It retains v0.3's native alpha **PNG resources**, avoiding purple fringes. Following the 2026 SDK, large buttons use **32 × 32 artwork at normal DPI and 40 × 40 artwork at higher DPI**, with `seButtonIconAndCaptionBelow`. The upgrade refreshes the cached GUI once to display the new button names, retaining existing command IDs and icons. The Macro folder command and artwork-failure fallback remain caption-only.

## Folder and discovery

Open **Add Ins > Macro folder** in Solid Edge. Browse or type either path. **Refresh** previews the selected folders without saving. **Cancel** discards the edits. After **Save**, restart Solid Edge to reload the ribbon. Close User Macro Manager before changing folders so it will read the updated paths on its next start.

### Run from the shared network folder

1. A publisher places each approved macro EXE and its support files on a trusted share. Extract each macro ZIP once into its own subfolder, keeping its internal layout. For example, `H:\Coop\internal\Macros and Add-ins\Drafting\Turbo Callouts v1.13\Turbo Callouts v1.13.exe`. Only publishers should have write access. Users need read and execute access and the organization's normal application approvals.
2. Install the **Hammill Add-ins** package locally on each computer. In **Macro folder**, set **Shared network folder** to the published root, for example `H:\Coop\internal\Macros and Add-ins` or the equivalent UNC folder. Check **Run macros directly from the shared network folder, including subfolders**. Review the **Shared** rows, save and restart Solid Edge. Choosing the shared location in both fields also selects this mode. Macro Manager retains its separate install destination.
3. For an update, provide the new runnable files with their dependencies. Existing buttons resolve the newest available EXE on each click. Restart Solid Edge to add or remove buttons or refresh artwork. A ZIP by itself cannot run. The launcher never extracts, copies, rewrites or deletes shared macros. It starts the EXE with its own directory as the working folder. Macros that write settings beside the EXE need a suitable per-user settings location to work on a read-only share.

Shared discovery includes the root and nested directories. It uses the admin's `.se-manager-categories.xml` to exclude Windows programs and add-ins, including their package folders. Manually copied EXEs without a category are eligible too. Keep unrelated programs out of the tree. The launcher skips `Exclude`, manager and publisher state, hidden or linked folders, backups, utilities and registration folders. It looks for the highest numbered executable or matching versioned folder per macro. For a matching release, an extracted package with its companions takes priority over a loose copy. Equal candidates in unrelated folders require an explicit path. The preview names published macro ZIPs that still need extraction.

The shared folder remains Macro Manager's Available folder. Cycle Places and Cycle Subfix use its lists, and missing style import uses the shared master when available. Macro Manager saves both paths in `%LOCALAPPDATA%\Coop\SEMacroManager\settings.xml`. The launcher stores each user's approved shared path in `settings.xml.shared-macros.xml` beside it. If the manager changes the shared path, review the new location and save your choice again. An offline share stops shared launch. Uncheck the option and save to switch back to local macros.

### Local mode

- The default mode uses the user manager's local installation folder or Windows Documents plus `Add-ins`.
- Read `.se-manager\*.xml` installation manifests. Packages with `stableCopies="1"` were installed as **Solid Edge Macros** by manager v1.11 or later.
- For managed macros, use the stable main EXE. Reserve files and folders from all installation records, including disabled entries, Windows programs, add-ins and helpers.
- If there are multiple possible main executables, report the package for explicit configuration. Repair missing stable copies through Macro Manager.
- Use a matching installed PNG, ICO or BMP when supplied. Otherwise use the executable's associated icon, or the Windows application icon. The launcher creates native alpha PNG resources in its private cache. Existing opaque artwork stays opaque; the launcher does not guess a background color to remove.

### Manually copied macros

Copy a macro EXE and its required companion files into the local folder, a direct subfolder, or that subfolder's `Compiled Executables` folder. Extract ZIPs first. A Macro Manager installation record is optional. The preview labels these entries **Manual**. Refresh and review the preview, then restart Solid Edge. Manual discovery never copies, renames or starts an EXE.

The launcher prefers an unversioned name such as `Tool.exe`. If only numbered releases are present, it picks the highest numeric release. Manager records take priority. `Exclude`, hidden folders, backups, test folders, linked paths, known installer and manager utilities, and registered add-in folders are skipped. Unmanaged EXEs have no category record, so an unrelated Windows program can look like a macro. Use a dedicated folder.

To hide a manual macro, use an entry such as `<macro package="mytool" enabled="false" />` inside the selected folder's `HammillMacros.xml` described below. The manual key uses the EXE name without its version, extension, spaces, dots, hyphens or underscores, in lowercase. To resolve equally ranked copies, set `path` to the desired eligible file relative to the selected folder.

## Build and distribution

Run `Build.cmd` on 64-bit Windows with the .NET Framework compiler. The output is an x64 CLR 4 class library and diagnostic executable in **Compiled Executables**. The build also produces `Hammill-Macro-Launcher-v0.15.zip`, suitable for the existing Macro Manager's add-in installation workflow.

The framework interop in `lib` is the supplied legacy package's `Interop.SolidEdgeFramework.dll`. The add-in uses `ISolidEdgeAddIn`, `ISEAddInEx2`, `ISEApplicationEvents_Event`, and paired event subscriptions, checked against `SDK_2026_2510_English/SDK/Advanced/samples/Addins/VC/SEAddin.cpp`, the VB.NET add-in example, the ApplicationEvents sample, and `include/secatids.h`. Shared COM cleanup source in `../../Hammill Common` is compiled into the DLL. It does not load or invoke the legacy `SEAddIn.dll`.

To install manually, extract the ZIP into a permanent local folder, close Solid Edge, and run its `Register.cmd` as administrator. The Macro Manager can also install the ZIP and run its registration script. Launch Solid Edge and check **Settings > Add-Ins** for **Hammill Add-ins**. Registering the add-in does not install any of the macros themselves.

For a manual upgrade, close Solid Edge, run the old launcher's `UNRegister.cmd` as administrator, then run the new v0.15 folder's `Register.cmd` as administrator. Restart Solid Edge to refresh the ribbon. If installed through Macro Manager, publish v0.15 and use **Install / update selected**; the manager runs the old and new registration scripts. No manual icon-cache deletion or macro rebuilds are required.

For the BWH cutover, install the four standalone macro packages as **Solid Edge Macros** and the v0.15 ZIP as **Solid Edge Add-ins**. With Solid Edge closed, run **BWH's own UNRegister.cmd**, located beside its original `SEAddIn.dll`, as administrator. Keep that old package as a recovery copy. Restart Solid Edge with only **Hammill Add-ins** enabled; do not run both Component Display handlers together. The new registration script deliberately does not unregister BWH automatically. Check the four macro workflows and Update Views on a copy of a representative drawing before distributing company-wide.

To remove this launcher, close Solid Edge and run its `UNRegister.cmd` as administrator. Both scripts check for running Solid Edge processes. They use the launcher's own COM identity and do not unregister BWH.

## Cycle Places

In a draft, select **one existing dimension**, then click **Hammill Macros > Drafting > Cycle Places**. Each click advances to the next style in that dimension's configured family and wraps after the last entry. The same dimension stays selected. The command runs directly inside the loaded add-in: no separate EXE, reconnection to Solid Edge, or success dialog. Repeated clicks use a cached numeric style index and parsed configuration; they do not scan all styles each time.

Edit **Hammill.DimensionStyles.txt at the root of Macro Manager's shared Available/source folder**. Everyone with v0.6 or later and the same Available folder reads that one file. The **Macro folder** button shows the exact path under **Shared network folder**. The user manager's saved `<source>` setting chooses the folder; its current default is `H:\Coop\internal\Macros and Add-ins`. The admin edition calls this destination **Shared publish folder**; its Local builds folder is not the shared source.

One-time rollout:

1. Publish this package with Admin Manager v1.17 or later. It creates missing `Hammill.DimensionStyles.txt` and `Hammill.Subfixes.txt` files at the root of the shared Available folder. Existing lists stay intact.
2. Publish/install the v0.15 add-in once on each computer, with Solid Edge closed, then restart Solid Edge. Everyone must use the same Available folder and have read access to the shared file.
3. Thereafter edit only the shared text file. Saved changes apply on each person's next **Cycle Places** click without rebuilding, publishing, reinstalling or restarting. Changing a saved Available-folder setting also takes effect on the next click.

The add-in reads the small shared file on every click and reuses its parsed lists when the content is unchanged. This catches edits even when length and modification time are unchanged. It does not read the share during startup or ribbon enablement callbacks. A missing, inaccessible, locked, oversized or invalid file stops that click with an explanation; it never uses an old cached/local list instead. Restoring the shared file lets the next click proceed. Shared-folder response time affects click latency; live testing here used project-local fixtures, not the production network share.

The manager keeps local snapshots, but the add-in reads each list directly from the shared folder. Only the command using a missing or invalid list is affected.

The file has four ordered lists: `[Inch]`, `[Inch-Metric]`, `[Vertical Inch]`, and `[Vertical Inch-Metric]`. Put exact style names from your draft on separate lines, in the order you want. Save the file; the next click loads the new order without rebuilding or restarting Solid Edge. Names are case-insensitive and leading/trailing spaces are ignored. A style can belong to only one list. Lines beginning with `#` or `;` are comments. For example:

```ini
[Inch]
1 2 place
1 3 place
1 4 place
```

Cycle Places chooses one of the four shared lists from the selected dimension's actual inch or dual display and horizontal or vertical text. It uses the name to locate a step only within that list. When an override or an older style puts the name outside that list, Cycle Places matches the displayed inch precision to a unique compatible entry and advances from there. For example, a horizontal metric-over-inch radius labeled `1 3 place` showing `.76 [.030]` advances to `2 4 place m[i]` with the default order.

The command checks the target's units, unit order and text orientation before applying it. It stops if the matching step is ambiguous or the target is incompatible. Older drafts missing the standard two-, three- or four-place counterpart can still use its exact standard name as a position in the list. Only the next style is imported if needed.

### Automatic missing-style import (v0.9)

The separate Update Dimension Styles macro is optional. Cycle Places opens the master only when its next required style is absent. It first looks for **normal (new design).dft beside the shared Hammill.DimensionStyles.txt** in Macro Manager's Available/source folder, then uses the cleaned master shipped beside `Hammill.MacroLauncher.dll`. A shared master lets administrators update the source without rebuilding the add-in; installation does not overwrite the shared master or list.

Import uses Solid Edge's native non-replacing style import. Existing style definitions and the active style are preserved. Newly imported unrelated styles are removed when Solid Edge permits it; required native dependencies may remain. The master is never edited or saved. An already-open master is borrowed and left open; a helper-opened master is closed. The target is not automatically saved. If import fails, or the master also lacks the requested style, the command reports the problem; partial style imports may remain, but the selected dimension's style is not advanced. Review before saving after an error.

The first missing-style click can take a few seconds to open/import/close the master. Existing-style clicks keep the original fast path, without checking or opening the template. A live disposable-copy test measured 2487 ms for import and 41 ms for the following existing-style click in an external COM harness; these are not installed-ribbon or network-share timing guarantees. It verified preserved selection, actual value, suffix, tolerance, existing customized style, active style, master closure, native four-place vertical formatting and save/reopen persistence. `LiveMissingStyleTest.ps1` repeats this test without editing production drawings.

Only the selected dimension's private style is changed. Engineering text, explicit tolerance values, display mode, measured size and track/break placement are preserved. The new named style supplies decimal precision and other style presentation; local style overrides may be replaced. Shared definitions and the default style are not edited. Nothing is saved automatically. Angular dimensions, callouts and other selected object types are left unchanged. Native style lookup follows the supplied SDK's DimensionStyles.Item numeric index; it validates cached names after document/style changes without retaining COM references between clicks.

## Cycle Tolerance

Select one existing draft dimension, then click **Hammill Macros > Drafting > Cycle Tolerance**. The large Hammill-green cycle/plus-minus icon cycles through three native **Limits** settings, then **Nominal** (no tolerance) and **Reference**, and repeats.

| Tolerance | Inch decimal places | Metric decimal places |
| --- | --- | --- |
| +/-.0005 inch | 4 | 3 |
| +/-.001 inch | 3 | 2 |
| +/-.002 inch | 3 | 2 |
| Nominal (no tolerance) | Keep current places | Keep current places |
| Reference | Keep current places | Keep current places |

Clicking a Nominal dimension selects Solid Edge's native Reference type. Clicking a Reference dimension sets +/-.0005 inch. Both Nominal and Reference clear numeric offsets and keep the current precision. Unrecognized limit pairs and other display modes start at +/-.0005 inch. The cycle uses the dimension's saved display type and values.

The same dimension stays selected. The command runs in the loaded add-in without launching an EXE or showing a success dialog. It preserves the measured value, geometry links, named style, inch/dual unit order, horizontal/vertical text orientation, engineering text and manual placement. Only the selected dimension's local tolerance and precision settings change; shared style definitions stay unchanged. Dual units use the same physical tolerance, converted by Solid Edge, with exactly one fewer metric decimal place. Inch-only dimensions retain unused secondary settings. No document is saved automatically.

Angular dimensions, non-dimension selections, overridden measurement text, fractional inch styles, and metric-only styles are rejected with an explanation. A failed change attempts to restore both original limits and precisions and reports any recovery failure. The implementation sets explicit inch values in native UnitTolerance mode before selecting Limits: assigning tolerance strings directly in Limits mode leaves Solid Edge's numeric limits stale. Native rendered-text tests cover this distinction.

Cycle Places applies the chosen named style's precision. Cycle Tolerance applies the exact precision pair in the table above.

## Cycle Subfix

Select one existing draft dimension and click **Hammill Macros > Drafting > Cycle Subfix**. The default order starting from blank is shown below.

**TYP(2) → TYP(3) → TYP(4) → B.C. → INT → S.C. → blank → TYP(2)**

Edit **Hammill.Subfixes.txt** at the root of the shared Available folder. The **Macro folder** button and Cycle Subfix help show the current path. Enter one label per line in click order. Save as UTF-8. Blank lines and comments starting with `#` or `;` are ignored. The command adds the blank step automatically. Use at least one unique label, without case-insensitive duplicates. Everyone using the same shared folder sees changes on the next click without reinstalling or restarting.

The command sets **Center Subfix** horizontal alignment and keeps the dimension selected. It reads the first subfix on each click, including after reopening the draft. Other prefix fields, the second subfix, tolerances, and the measured value stay intact. If the first subfix contains custom wording, the command leaves it untouched. Clear it in Dimension Prefix to start the cycle.

## Automatic Component Display

There is **no Component Display ribbon button or icon**. The add-in runs the migrated behavior before the existing **Update Views** command (`DetailDrawingViewsUpdateViews`, 57083), and only when a Draft is active. It traverses drawing-view model members, including nested assemblies and sheet-metal parts:

- `UC_` and `REF_` prefixes set reference display and Phantom visible/hidden edge styles.
- `NORM_` and `UNDO_` prefixes restore normal display with Visible/Hidden edge styles.
- A matching assembly prefix applies to the whole branch. Part prefixes apply to members containing a Design Body.
- Body names whose segment after the first dot starts `THRD_` use Show Part with Hidden edges. `TB_` uses Show Part with Phantom edges and Show Hidden Edges enabled.

Unmarked components retain their presentation. Unchanged values are not rewritten. Component-level errors are logged without interrupting the host command; recursion is bounded and reentrant command notifications are ignored. The add-in never saves the draft on its own. Application-event subscriptions are removed on disconnect.

API reference: Siemens [DetailCommandConstants](https://support.industrysoftware.automation.siemens.com/trainings/se/107/api/SolidEdgeConstants~DetailCommandConstants.html); behavior recovered from the supplied `SEAddIn.RefStyle` and `SEAddIn.Addin` types.

## Behavior and customization

The launcher creates buttons in Part, Assembly, Draft and Sheet Metal, including the corresponding synchronous environments. By default every detected macro is offered in those document environments. A **Macro folder** command opens the folder settings, detected macros and scan notices. No macros are launched automatically. Each clicked EXE runs with its own directory as its working directory.

Put optional `HammillMacros.xml` in the active macro root. A shared copy applies to everyone who selects that root.

```xml
<macros>
  <macro package="dualdimensiontoggle"
         name="Dual Dimensions"
         group="Drawing"
         environments="draft" />
  <macro package="sketchtomodels"
         group="Modeling"
         environments="part,assembly" />
  <macro package="somepackage" enabled="false" />
</macros>
```

The managed package key is the filename of its `.se-manager` XML manifest without `.xml`. Supported environments are `part`, `assembly`, `draft`, and `sheetmetal`. For managed packages, optional `path` selects a particular stable EXE already listed in that package's manifest; it is relative to the install folder. Optional `icon` supplies a relative image path. Invalid or ambiguous entries are reported and skipped. The add-in package does not overwrite this customization file.

Restart Solid Edge after changing the installed macro list or configuration. Ordinary macro updates that retain the same stable filename keep the existing button. The launcher persists its original command IDs and advances Solid Edge's `GuiVersion` only when the catalog, labels, groups, environments or companion icons change.

**Solid Edge rebuilds this add-in's cached GUI when `GuiVersion` changes. Customizations or shortcuts attached to its buttons may need to be reapplied after a catalog/layout change.** Existing unrelated ribbons are not intentionally edited. Live SE testing is required to verify the host's exact customization behavior.

State, generated resource files and a bounded diagnostic log are stored under `%LOCALAPPDATA%\Hammill\MacroLauncher`. A retained resource cache lets existing sessions continue using their current icons. The launcher does not monitor folders continuously or refresh ribbon controls during an active CAD command.

## Validation status

`Test.ps1` builds the combined add-in and runs automated checks using project-local fixtures. These cover folder selection, a nested launch probe with a companion file, category filtering, ZIP notices, shared version changes and disconnection, manual discovery, version selection, style-list ordering and family isolation, wraparound, live configuration edits, selection scope, units/orientation guards, protected dimension fields, failed assignment recovery, cached indexes, the actual add-in command handler and large-button registration. They also retain the earlier Component Display, macro discovery, path/XML safety, stable command IDs, concurrent GUI updates and alpha PNG checks. Saved-GUI upgrades from v0.1, v0.2, v0.3 and v0.4 preserve macro IDs. The PNG resource convention and DPI sizes follow `SDK_2026_2510_English/SDK/Advanced/samples/Addins/VC/AsmLoc.rc` and `SEAddin.cpp`.

`LiveTest.ps1` creates a disposable unsaved draft from the project reference template and restores the original active document afterwards. It passed 148 checks: 48 successive style changes across all four families, native selection/value/tolerance/text/placement preservation, precision/orientation checks, shared-list changes applied by two independent readers despite unchanged size/timestamp, and safe failure/recovery when the shared file is removed/restored. It uses an existing SE session or creates and closes its own test session. The external COM harness measured about 61 ms median per repeated change (first call about 263 ms); these include COM overhead and project-local file reads, not the production network or an installed ribbon button. `../../Hammill Common/PackageCheck.ps1` verifies the combined add-in package, the approved shared configuration handoff file, all four standalone macro installs and launcher discovery in isolated folders.

Shared-file regressions cover independent users with conflicting old local lists, live source-folder changes, drive/UNC resolution, default-source migration, read-only access, atomic editor saves, write locks, invalid/missing/oversize files, recovery and GUI-cache preservation. No polling thread, configuration replication, shared-file writer or machine-specific fallback is used.

`Hammill Macro Catalog Check.exe` prints the folder, discovered macros and notices without starting Solid Edge or executing macros. It accepts `--settings PATH` and `--documents PATH` for isolated diagnostics. Without arguments it reads the user manager's actual settings.

The live tolerance test uses a disposable draft to check all five steps across inch and dual-unit styles, including vertical text, both unit orders, and save/reopen. It restores the previously active document and closes only its own test document or session.

The tests do not install or register the add-in. Confirm the installed ribbon and tooltip after updating.

## Video tooltips (introduced in v0.8)

Place a Tooltips folder beside the installed macro EXE. Use a single MP4 or WMV, or name the preferred clip after the stable macro EXE (for example, Tooltips/O-Ring Finder.mp4). MP4 takes precedence over WMV. Restart Solid Edge after adding, removing, or renaming a clip; replacing the clip at the same path needs no code rebuild. Enhanced tooltips/video clips must be enabled in Solid Edge. Playback in the actual Solid Edge tooltip viewer still needs acceptance testing.

MP4 uses an automatically generated HTML video tooltip. WMV is discovered and packaged, but has an Open recording link instead of unsupported inline playback; convert a copy to H.264 MP4 for hover playback. Tooltip discovery failures leave the macro button available and appear in Macro folder diagnostics. Cached HTML pages are kept in the user's LocalAppData/Hammill/VideoTooltips folder; macro install folders need read access only.

For Add Sketch, Occurrence Viewer, Batch Approval Export, and O-Ring Finder, put Tooltips in the macro SOURCE folder before running Build.cmd. Their build/package scripts include the entire folder in the ZIP; Macro Manager preserves it beside the stable EXE. Other macro ZIPs must likewise include Tooltips at the EXE's level. No Macro Manager upgrade is needed. Adding media to an existing ZIP requires repackaging/republication, but does not require changing the macro code.
