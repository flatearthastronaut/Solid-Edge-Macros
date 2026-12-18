# SE Macro Manager Admin v2.0

Run `Compiled Executables\SE Macro Manager Admin v2.0.exe` on the publisher's computer. This edition supplies runnable shared **Solid Edge Macros** for Hammill Add-ins v0.15 or later. Users only need the launcher installed locally. The existing v1.17 admin and user applications remain available for the installation workflow, Windows programs and add-ins. Admin v2.0 remembers its folders separately under `%LOCALAPPDATA%\Coop\SEMacroManagerAdmin2`.

## Try the shared workflow

1. For a reversible trial, choose a dedicated empty network folder alongside your existing distribution folder. Give users read and execute access and limit changes to publishers. The usual Windows and ThreatLocker approvals still apply. Keep your existing shared `Hammill.DimensionStyles.txt` and `Hammill.Subfixes.txt` at the selected root for the drafting commands. If using a new root, copy those two lists there once.
2. In Admin v2.0, set **Local builds folder** to your development root, normally `Documents\Codex\Solid-Edge-Macros`. Set **Shared publish folder** to the dedicated folder. Verify both paths before editing categories. Category edits update the shared catalog immediately.
3. Click **Refresh**. Review the category, version and proposed files in the details area. Check the macros you want and choose **Publish selected**. **Publish all macros** applies to every eligible new or changed macro. A publication is a transaction per macro. A failure stops the batch and retains any earlier successes.
4. On each workstation, open **Add Ins → Macro folder** in Solid Edge. Choose the same **Shared network folder** and check **Run macros directly from the shared network folder, including subfolders**. Refresh the preview, save, and restart Solid Edge. The launcher finds updates on the next click. Restart Solid Edge to add or remove buttons. Use the launcher buttons because a manually pinned path includes the old folder version.
5. To switch back, uncheck shared launch, restore the original shared and local paths and restart Solid Edge. Use the v1.17 programs for the original installation workflow.

A typical publication looks like this.

```text
Macros and Add-ins\
  Turbo Callouts v1.13\
    Turbo Callouts.exe
    README.md
  O-Ring Finder v1.1\
    O-Ring Finder.exe
    Oring_table.txt
    README.md
  .se-publisher\Archive\<timestamp and ID>\
    Turbo Callouts v1.12\
      Turbo Callouts.exe
      README.md
```

### What gets published

- A numbered ZIP, folder or EXE in `Compiled Executables` can supply the latest local release. The publisher selects the matching main executable and removes the version from its filename. It keeps the original executable bytes, verifies SHA-256 hashes and leaves the development files alone. Builds without a version need a numbered release. `Exclude` and `!OLD-OBS` trees are skipped.
- The release keeps its README when supplied, executable configuration files, runtime libraries in dedicated packages and supported video tooltips. It also includes O-Ring Finder's table, BoltCircleHoles' chart, Part Display's workbook and four example images, both SketchToModels template lists and the draft templates for Basic Detail Assist and Update Dimension Styles. Missing required files stop the release. Source, debug files, optional duplicate artwork and ZIPs stay out of the live folders.
- For additional runtime data, include `Tool.runtime.txt` beside `Tool v1.0.exe` in the distribution, with one relative data path per line. Blank lines and lines beginning with `#` are ignored. The list stays in the source. Subdirectories are preserved. Review **Details** before publishing a new macro. A macro that writes settings beside its EXE may need per-user settings storage on a read-only share.
- Existing release folders and matching loose EXEs move to `.se-publisher\Archive` under a unique timestamp. Matching legacy ZIPs are archived as verified unpacked files. Only the selected families change. Unrelated files and packages stay in place. The launcher skips the archive and temporary publisher data. For an in-place migration keep a separate copy of the original v1 distribution if you need the actual ZIPs later.
- The publisher first stages and verifies the new files out of sight. It archives the old release and renames the complete staged folder into place. If the switch fails, it attempts to restore the old files and categories. A locked build may require closing the running macro and retrying. If recovery is requested, preserve the indicated transaction, journal and archive for review. Never delete the archive to clear a warning.

### Build and validation

`Build.cmd` builds Admin v2.0 only. `Test.cmd` runs both workflows in isolated project folders. After building, `Test.cmd release` also loads the packaged admin in test processes with temporary settings and checks duplicate launch, restore, closure, EXE replacement and relaunch. The explicit `Build.cmd legacy` option rebuilds both v1.17 files and overwrites the local fallback binaries. Keep original copies before invoking that option.

# Legacy Solid Edge Macro & Add-in Manager v1.17

Run either executable on 64-bit Windows with .NET Framework 4.x. No Solid Edge interop DLLs are needed by the manager itself.

- **User:** `Compiled Executables/SE Macro Manager v1.17.exe` installs and updates programs from the shared folder. Categories are read-only; the category lock/unlock button has been removed.
- **Admin:** `Compiled Executables/SE Macro Manager Admin v1.17.exe` publishes local builds and assigns **Solid Edge Macros**, **Solid Edge Add-ins**, or **Windows Programs** in the table's Category dropdown. Changes are saved to the shared catalog immediately.

Both executables compile the same `ManagerForm` in `Program.cs`, artwork, category frames, grids, icon handling, path controls, and status footer. The `ADMIN` build flag selects publishing actions and different defaults; it does not fork the interface. The original v1.17 binaries are retained for fallback.

## Supporting text files (v1.17)

Publishing **Hammill Macro Launcher** creates missing `Hammill.DimensionStyles.txt` (launcher v0.6+) and `Hammill.Subfixes.txt` (launcher v0.12+) at the root of the **Shared publish folder** from the package’s Shared Configuration folder. Admin preserves each existing file independently. A missing list shows **Supporting files missing** and is included in **Publish / clean all**.

The user manager copies both required lists to the configured Local folder during installation. These snapshots participate in verification, repair and rollback. Shared edits can show **Update available** for the snapshots. The add-in reads the shared lists directly on the next click, so text edits require no installation or restart. If **Shared configuration missing** appears, publish with Admin v1.17 and refresh. Close Solid Edge for an add-in installation.

Both commands use the manager’s saved Available folder, including custom mapped drives and UNC paths. The local snapshots do not provide an offline fallback.

**O-Ring Finder v1.1** already includes `Oring_table.txt` in its ZIP. Publish that ZIP as **Solid Edge Macros**. Installation copies its table beside both the numbered EXE and stable `O-Ring Finder\O-Ring Finder.exe`; the macro reads the adjacent table. Missing/modified managed table files offer repair. Updates/repairs replace the packaged table, so keep any authoritative custom table outside the package if using the macro's `--table` option. Regression tests publish and install the latest available launcher and O-Ring Finder v1.1 ZIPs in isolated local folders with simulated registration, and verify table hashes and repair behavior.

Shared style-list creation is part of the publication recovery journal. Failed publication removes only its unchanged newly created list; an existing list is never overwritten. Committed recovery cleanup verifies the published supporting-file hash as well as the package hash. Exclude discovery rules, latest-release cleanup, stable macro copies, categories, and shared UI are unchanged.

The v1.14 layout reserves one complete data row for **Solid Edge Add-ins** and two for **Windows Programs**, including space for frame titles, table headers, the Windows help button and any horizontal scrollbar. **Solid Edge Macros** uses the remaining space. Additional entries scroll within their category; catalog refreshes and category changes no longer squeeze the smaller frames. Both editions retain the default 1140 × 850 window size.

## Stable macro ribbon targets (v1.11)

The user installer now keeps a verified **unversioned copy** of each macro alongside the latest numbered release. Point Solid Edge ribbon commands at this stable copy once; subsequent version updates refresh the same path automatically.

- Loose EXE example: installing `MyMacro-v2.0.exe` leaves both `MyMacro-v2.0.exe` and `MyMacro.exe` in the local folder. Updating to v2.1 removes v2.0, keeps `MyMacro-v2.1.exe`, and replaces `MyMacro.exe` with an identical copy of the new executable.
- ZIP/folder example: installing `MyMacro-v2.0.zip` preserves the extracted `MyMacro-v2.0` folder and creates a stable `MyMacro` folder with its dependencies. Versioned EXEs in that stable tree also get unversioned copies. Versioned nested wrapper directories named for the same macro are normalized; unrelated dependency directory names stay intact. For the current SketchToModels ZIP layout, the stable target is `SketchToModels\Compiled Executables\SketchToModels.exe` beneath the local install folder.
- Renamed executable `.config` and `.manifest` companions and matching numbered ICO/PNG artwork are copied to the corresponding unversioned names when included. Original release files are preserved. The stable tree uses the latest numbered executable even if the package also contains an older convenience EXE.

Select an installed macro row to see its **Stable ribbon target** in the details area. Existing v1.10 installations appear as **Repair available** so **Update all installed** can create the stable copies without needing a new macro release. Buttons already targeting the resulting unversioned path continue working. A button pointing at an old *versioned* filename or folder needs a **one-time** change to the displayed stable target; the manager does not modify Solid Edge ribbon settings itself.

Generated copies are recorded in the installation manifest, verified during refresh, and repaired if missing or changed. They are not listed as additional unversioned installations. The numbered release, stable executable, and supporting files participate in the same backup/rollback transaction. A running/locked stable executable blocks replacement and leaves the old installation intact. Unchanged obsolete managed files in the stable tree are removed during updates; modified obsolete supporting files retain the existing preservation behavior.

This applies to packages in **Solid Edge Macros**. Windows Programs and add-ins keep their existing installation behavior, and registration scripts are not duplicated into stable macro folders. Publication still retains only the latest release on the share; stable copies are generated **locally during installation**. Local source `Exclude` pruning and intact ZIP payload handling remain unchanged. An unmanaged conflicting stable target or a target owned by another package blocks installation rather than overwriting unrelated data.

## Admin publishing

1. Open the Admin executable. **Local builds folder** defaults to the user's Documents folder plus `Codex\Solid-Edge-Macros` (on this workstation, `C:\Users\greg.lentner\Documents\Codex\Solid-Edge-Macros`). **Shared publish folder** defaults to `H:\Coop\internal\Macros and Add-ins`. Both can be browsed and are remembered separately from the user edition.
2. Click **Refresh**. The admin scans for `Compiled Executables` directories below the local folder. It skips `Exclude` case-insensitively, hidden dot directories, `tests`, and `SDK_*` trees before descending. If no output directories exist, the selected folder is treated as a distribution folder, using the existing EXE/ZIP/folder package rules.
3. Review **Local build**, **Published**, **Status**, and the selected row's source/destination details. The newest numeric release per family wins. A same-version ZIP is preferred over an EXE so its dependencies travel together. Matching ZIP families next to a project's `Build.cmd` are also considered. Identical ZIP copies within one project are deduplicated; conflicting sources from separate projects are blocked until resolved.
4. Set each program's **Category** in its dropdown. The row moves into the corresponding group. Shared-only programs can also be categorized without having their source build locally.
5. Select rows and click **Publish selected**, or use **Publish / clean all**. Review the destination, versions, categories, and old-release removal notice in the confirmation dialog. The latter action includes newly discovered programs, changed builds, and rows marked **Cleanup available** because an already-published latest build still has older shared copies. Publication copies files; it does not run programs or registration scripts.

Existing ZIPs and loose EXEs keep their filenames and bytes. A package folder is published as a ZIP with the folder's filename and its internal relative layout; filesystem `Exclude` subdirectories are omitted. A root add-in registration suite in an output folder is packaged together using its parent project's release name. Existing ZIP payloads remain intact, including any internal Exclude entries, matching the user installer's existing behavior. **Loose EXEs publish alone: distribute a ZIP or package folder when a program requires supporting files.**

New and changed builds are staged on the share and verified before atomic replacement. Categories are saved before the build becomes visible. A shared publication lock serializes admin writes and category edits. Matching versions with another distribution format are blocked instead of creating ambiguous user catalogs, and newer shared versions cannot be downgraded.

**After successful publication, only the latest release of that program remains in the shared catalog.** Older matching EXEs, ZIPs, whole package folders, and unversioned aliases are moved into the private transaction area after the new build is verified, then deleted on success. Unrelated programs and the local Codex build history are preserved. The user edition still removes older matching local installed versions after a successful update. A locked destination or obsolete file blocks publication; a failure during the transaction restores moved releases, the previous current build, and its categories when possible.

`Exclude` directories remain untouched. If an obsolete package folder itself contains a nested `Exclude`, publication stops with an explanation so the admin can move that archive outside the old package before retrying. It will not delete the excluded content to clean up its parent.

Interrupted publications preserve `.se-publisher/transaction-*`. In v1.13, a completed publication's cleanup is retried on the next admin write while holding the exclusive publisher lock. Automatic cleanup requires a readable `committed="true"` journal, a `publishedHash` matching the current destination, and no reappeared obsolete paths. Journal paths must be direct children of the selected share. The recovery record is written atomically and deleted **after** every backup, so a locked obsolete executable cannot leave backups without their journal. Locked cleanup has a distinct message: close programs using the backups, then retry. **Publish / clean all** retries this cleanup even when every build already shows Published and no rows are actionable. Empty transaction directories left after cleanup are safely removed. Cleanup preserves `Exclude` folders.

Uncommitted, malformed, missing-journal, changed-build, or older transactions without a recorded checksum still require manual review. Review `recovery.xml`, `previous-build` when present, `previous-categories.xml`, and each `obsolete` path/backup pair. To roll back an uncommitted transaction, restore obsolete backups to their recorded paths, restore the previous current build (or remove the newly introduced destination if `previousBuild` is false), and restore the prior category catalog. Never assume a missing journal means staging only: older manager versions could delete the journal before encountering a locked backup during cleanup. Preserve and identify those files before recovery. User installation recovery under `.se-manager` remains separate.

## How to Implement

Both editions have **How to Implement** buttons aligned left directly beneath the **Solid Edge Macros** and **Windows Programs** frame titles (v1.12). No package selection is required. The guides open inside the manager, work offline, and include the approved images embedded in both EXEs and displayed by shared `ImplementationHelp.cs` code. Images resize proportionally to the window width. They scroll on smaller windows and display the user's configured local install folder; the admin guide directs users to their own installation folder.

- The macro guide explains installing locally, opening Solid Edge ribbon customization, choosing **Macros**, browsing to the stable unversioned EXE, selecting a ribbon tab/group, and adding the command. It explains the one-time switch from a versioned target and keeping that same button for later updates.
- The Windows guide explains opening File Explorer with **Windows + E**, using the Windows 10 **View > File name extensions** checkbox, finding the installed application, and double-clicking its EXE. Example paths use `User\Documents\Add-ins\`. It reminds users to keep dependencies together and update any shortcuts after a versioned path changes.

The macro instructions follow Siemens' [First Steps to Automation — Part 2](https://blogs.sw.siemens.com/solidedge/First-Steps-to-Automation-Part-2/) and [QAT versus the Radial Menu](https://blogs.sw.siemens.com/solidedge/qat-versus-the-radial-menu/). The macro image is the user-supplied annotated Solid Edge 2019 Draft screenshot; its numbered steps match the guide. The Windows image is an explanatory Windows 10 File Explorer illustration. `Assets/WindowsExplorerHelp.svg` is the editable source; its rendered PNG and `Assets/MacroRibbonHelp.png` are embedded resources, so no separate files are needed beside either EXE. The macro guide emphasizes the actual stable target above the screenshot, whose example folder may differ.

## Shared categories

Assignments live in `.se-manager-categories.xml` at the shared folder root, keyed by program family so they follow filename version changes. Both editions reload the catalog on **Refresh**. Category edits reload and merge the latest file under the publication lock, preserving assignments made by other admins. User settings from v1.8 no longer override shared assignments. Programs without an admin assignment use the existing automatic classification until an admin assigns one.

The admin edition requires write permission to the shared folder. User installations require read access to the share and write access to their chosen local folder. Edition selection is a UI distinction, not an access-control system; restrict share write permissions to administrators using normal Windows/network permissions.

Admin paths and diagnostics use `%LOCALAPPDATA%\Coop\SEMacroManagerAdmin`; the user edition retains `%LOCALAPPDATA%\Coop\SEMacroManager`. Category assignments are not saved in either user's private settings file.

## Earlier versions

Version 1.8 skips filesystem directories named **Exclude**, case-insensitively, before traversing the available folder. This applies to nested source folders, package detection, icon lookup, classification, and files copied from source folder packages/shared suites. Existing local files are not deleted just because their directory is now excluded. ZIP package payloads remain intact; an Exclude directory on the source filesystem prevents discovering the ZIPs within it.

Version 1.7 matches Browse button height to the folder text fields and centers the four larger, bold action buttons. The Category button uses distinct bitmap padlock icons plus explicit Locked/Unlocked text, independent of emoji-font support.

Version 1.6 placed network/local folder controls side by side with Windows folder pictures, introduced three independent category frames and narrower columns, and replaced diagnostic controls with a short status footer. It used a category lock button and per-user choices; v1.9 replaces those with admin-assigned shared categories.

The ZIP icon decoder now reads PNG-compressed ICO frames directly instead of passing them through GDI Icon.ToBitmap, which was producing scrambled pixels. Icons render at 32 pixels with sufficient row height to avoid clipping. The actual BoltCircleHoles and SketchToModels icons were visually checked in the revised UI.

Version 1.5 introduced **Solid Edge Macros**, **Solid Edge Add-ins**, and **Windows Programs**. Shared add-ins and recognizable registration packages are categorized automatically. Other executable packages initially appear as macros because a Windows program and a macro can both be EXEs; in v1.9 the admin assigns desktop applications to Windows Programs. Category choices organize the list and do not override package registration requirements.

Windows EXEs, ZIPs, and portable application folders use the same version checks, icons, copy verification, update/repair actions, and removal of older matching versions. An EXE is copied rather than executed: MSI installation, setup-wizard automation, and Windows application registration are not performed. Put supporting files in the program's ZIP or package folder. Grouping does not move files into new source or destination directories. The three headings are always displayed and cannot be selected for installation; **Update all installed** applies across all groups.

Version 1.4 prioritizes ICO files inside the macro ZIP (including nested folders) over PNG previews and external sidecars. The exact selected ZIP entry is recorded in diagnostic logs. Icons are read directly from archive streams without extracting files.

Version 1.3 embeds the selected Macro Update icon (option A) in the executable and program window/taskbar. The ICO contains 16, 24, 32, 48, 64, 128, and 256-pixel images, generated from the retained artwork by `BuildIcon.ps1`. No separate icon file is required when distributing the executable.

Version 1.2 added package icons beside the package names. For ZIP packages, archive ICO files are preferred, then archive PNG files, then matching external artwork. Other packages use ICO/PNG artwork and then embedded executable icons. Local-only programs also display icons. Missing or unreadable icons use a standard application icon and diagnostic errors are logged. Shared suites use root SEAddIn artwork/resources instead of borrowing an unrelated component's icon. ZIP-contained executable icons are not extracted; include an ICO or PNG in the ZIP to display its custom icon. Icons load in the background during refresh, are cached for that catalog, and release file handles immediately so updates are not blocked.

Version 1.1 fixes a grid-selection crash that occurred while rows were being inserted or cleared, corrects the default source path, and added persistent diagnostics (the log controls were removed in v1.8).

## Operation

1. Select the **Available folder** (default `H:\Coop\internal\Macros and Add-ins`) and **Local folder** (default the current user's actual Documents folder plus `Add-ins`). Documents redirection is respected.
2. Click **Refresh**. The table lists available releases, installed versions, missing packages, updates, repairs, cleanup opportunities, and local-only programs. Select a row to see its location or shared add-in components.
3. Select packages and click **Install / update selected**. **Update all installed** updates, repairs, and cleans existing packages; it does not automatically install every missing program.
4. Close SE before an add-in installation. Approve Windows administrator prompts for the supplied registration scripts. The scripts run in their own directory; their windows remain visible so a script containing `pause` can finish.
5. After installing add-ins, start SE and check **Settings > Add-Ins** for availability and startup preferences.

Both paths persist per user in `%LOCALAPPDATA%\Coop\SEMacroManager\settings.xml`. Selecting a folder or refreshing saves them, even if the network source is temporarily offline. Editing a path clears the old results until refreshed.

Saved settings still using the old shipped source `H:\solid_edge\Coop\internal\Macros and Add-ins` automatically migrate to the corrected default. Other saved source paths are preserved.

## Diagnostic logs

Logs remain automatic and local at `%LOCALAPPDATA%/Coop/SEMacroManager/Logs` for troubleshooting. The manager has no Open logs or Export logs controls and does not display its diagnostic stream. The footer shows concise operation status and errors. Logs are not transmitted automatically.

Logs record versions, timestamps, paths, scan results, the precise icon file/ZIP entry selected, verified copies, registration exit codes, transaction recovery, and full exceptions. Elevated registration-script console output is not captured. Logs rotate at approximately 5 MB, retaining up to 30 parts. A logging failure does not interrupt installation or rollback.

## Supported layout

- A loose EXE is a macro. Its version comes from its filename, for example `Dual Dimension Toggle v1.9.exe` or `BoltCircleHoles-v0.20.exe`. For macros with dependencies, distribute a ZIP or folder instead of a loose EXE.
- ZIPs are extracted into a matching local package directory, retaining their internal layout and supporting files. The ZIP itself is not retained in the destination. The executable may be inside another directory if the archive contains one.
- A directory containing program files is a package; its directory name supplies the release version.
- A root `Register.cmd` or `SEAddIn.dll` identifies a **shared SE add-in suite**. Its non-hidden add-in subfolders and root supporting files are copied together. Root EXEs, ZIPs, and folders containing EXEs without a `Register.cmd` are treated as independent macro packages. This also keeps installed ZIP macros visible alongside a shared suite. If an add-in folder contains helper EXEs but no registration script of its own, the package layout needs review before deployment. The suite appears as one selectable row; its component directory names and matching installed directory names appear below the table. Individual components of a shared suite cannot be selectively installed without first establishing their registration/dependency boundaries.
- Independently packaged add-ins can be selected independently. They require an unambiguous `Register.cmd` and matching `UNRegister.cmd` in the same directory. A root registration script takes precedence over subordinate scripts in a shared suite.
- Same-name/same-version source alternatives, such as both a ZIP and an EXE, are marked ambiguous. Keep one distribution format for each release in the selected source folder. Numeric version segments are compared as integers, so 1.10 is newer than 1.9 and 1.0 equals 1.0.0. Versions containing prerelease suffixes are not interpreted as numbered releases.
- Unversioned add-ins use file content comparison; no version number is invented.

## Registration contract and current validation limit

The supplied `Addin Help.docx` describes running `UNRegister.cmd` before changing add-ins and `Register.cmd` afterward, as administrator, with SE closed. The manager follows that workflow. It deliberately does not guess whether a DLL needs RegAsm, regsvr32, a particular .NET runtime, or a CLSID.

**The actual H: packages and command files were unavailable during development. Live SE registration has not been tested.** Supply those command files for review before production rollout. Scripts must target the local package, use their own directory or relative paths, and return a nonzero exit code on registration failure. A script which masks a failed command with a successful final command cannot be verified from its exit code. The manager reports script completion, not independent confirmation that SE loaded the add-in. Hard-coded paths in a vendor script must be corrected before using selectable install paths.

The SDK examples reviewed were `SDK_2026_2510_English/SDK/Advanced/samples/Addins/VC/regSeAddin.cpp` and the VB.NET `SEAddIn/SEAddIn/Addin.vb` sample. They demonstrate that SE registration includes component categories and class/environment metadata, not simply copying DLLs. This manager does not attach to SE or retain COM objects; file, ZIP, hash, process, and installation-lock handles are disposed deterministically.

## Copy, cleanup, and recovery

In v1.15, canceling the Windows administrator prompt before an add-in script starts is distinguished from a script that ran and failed. If the old unregister script never started, the manager removes its staged update without requesting a second prompt to re-register the untouched old version. If the old registration was already removed and the new registration prompt is canceled, the manager restores the old files and still requests the old version's required registration. Canceling that necessary recovery step leaves the transaction for review. Scripts that actually start and fail retain the existing conservative rollback behavior.

New files are staged under the local `.se-manager` directory and verified with SHA-256 before registration. An exclusive installation lock prevents simultaneous manager instances from writing the same destination. Existing files and clearly older matching versions are moved to transaction backups, then new files are installed and registered. Successful transactions delete those backups, removing the older versions.

Only matching version families and previously tracked files are candidates for cleanup. Local-only packages are retained. A newer local numbered version is never downgraded. Managed stable macro copies are refreshed; other unversioned aliases are retained when their age cannot be established. Unknown supporting files are retained. Old versioned package directories are removed as whole packages, including their contents; do not store personal files inside obsolete version directories. Shared suite components still present in the source are retained.

Managed file manifests allow content-change detection and repair. Removed supporting files are deleted only if they are unchanged from the previous managed copy; modified removed files are preserved. Folder links/junctions, overlapping source/destination folders, ZIP traversal, duplicate ZIP paths, and archives expanding beyond 4 GB are rejected.

On an ordinary copy or registration failure, the manager attempts to unregister the new add-in, restore the old files, and re-register the old add-in. A failed recovery or interrupted process preserves `.se-manager/transaction-*`, including `backup` and `recovery.xml`, and blocks further installation. Do not delete this folder to dismiss the error: with SE closed, an administrator should inspect the journal, restore backed-up paths to their original local locations, remove incomplete new files, and run the restored registration script. Only after recovery is verified should the transaction folder be removed. Unexpected process termination does not trigger automatic recovery.

## Build and regression checks

Run `Build.cmd legacy` to rebuild both v1.17 executables in `Compiled Executables`. Run `Test.cmd` for the isolated regression harness. Tests use fake registration and files under `tests/work`, never the H: share or the user's installed add-ins. Tests cover numeric comparison, installation status, old-version cleanup, shared suites, ZIP dependencies and traversal, missing scripts, SE-running checks, ambiguous source versions, overlapping paths, interrupted recovery, downgrade prevention, obsolete supporting files, locked files, and rollback/re-registration.

Publishing tests additionally cover recursive build discovery, ZIP preference, duplicate builds, deletion of obsolete shared EXEs/ZIPs/folders/aliases, cleanup-only publication, locked old releases, preserved Exclude archives, dependency packaging, content comparison, replacement failure, category rollback, concurrent publisher locks, shared-format conflicts, malformed catalogs, shared-only categorization, category changes across versions, stale private settings, and both editions of the real shared form. Help tests check both category buttons, offline illustrations, key instructions, configured paths, and scrolling at the minimum window size. Tests display invisible forms only and never run supplied registration scripts. Windows file-replacement tests require execution outside the restricted sandbox. No live network publication or Solid Edge registration was performed.

Stable-copy tests cover loose EXE upgrades, versioned and stable file hashes, dependency/configuration copies, nested ZIP wrappers, source Exclude pruning, old-file cleanup, missing/corrupt copy repair, v1.10 migration, locked aliases, conflicting targets, other-package ownership, ambiguous executable versions, Windows/add-in exclusions, and stale packaged convenience EXEs. When present in this repository, the actual BoltCircleHoles and SketchToModels ZIPs are installed into isolated test folders and checked without running their executables.
