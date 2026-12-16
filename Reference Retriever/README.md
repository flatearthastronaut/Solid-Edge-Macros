# Reference Retriever

Close any older running version and open **Compiled Executables\Reference Retriever v1.7.exe**. Look for the golden retriever carrying a blue drawing.

## Finding individual parts

**Search in Codex** follows [ComponentSearch.md](ComponentSearch.md). Design Search first narrows the indexed Jobs descriptions to the assembly family that could contain the part. For parts shared across chuck types, it starts with chucks. It then checks the shortlisted assemblies for the BOM item and verifies the specific feature in the drawing views.

For instance, an 8-inch cap needs a CAP balloon and a dimension on the cap itself. An adapter for an A2-8 spindle needs the spindle designation and the corresponding adapter at that mounting interface. Put component dimensions in the request. The **Chuck O.D.** field describes the entire chuck.

The project and the executable use the same guide. Edit the guide and run **Build.cmd** to include a rule change. Retriever places a versioned copy in its search workspace and refers to it in both short and long Codex requests. The **Search index** shortcut still runs its local filters.

## Automatic handoff

When a component search reaches the requested number of distinct designs, Retriever selects the complete result list, checks the BOMs and drafts, and opens one destination picker. Choose a folder and click **OK** to copy. **Cancel** keeps the selection and copies nothing. Partial, duplicate and older uncounted results stay available for manual review.

For Codex searches, save one complete UTF-8 `matches-*.json` file before finishing the report. Set the top-level `requestedCount` to the positive integer the user asked for, even when there is a shortfall. Use null for searches without a requested component count. In `results`, include only the ranked matches with `drawing`, `component`, `componentDrawing`, `detail`, `assembly`, `page` and `reason`. Use strings for drawing and detail numbers, and a one-based integer for the page.

- If Retriever started the search, write the exact reply filename it supplied. The waiting window handles selection and the picker once.
- For a direct request in Codex, launch the latest executable with `--prepare "<absolute path to matches file>"`. If Retriever is already open, use **Load results…** in that window. A duplicate launch only brings the current window forward.
- Check the selected rows and the number of verified drafts in the picker. Report any skipped or shared items. Leave the folder choice and **OK** to the user.

## Copy several drafts to one folder

1. In **Co-op Design Search**, click **Select all** or press **Ctrl+A** in the results list. Use **Ctrl+click** for individual rows or **Shift+click** for a range.
2. Click **Copy 3 drafts to…**. The number follows your selection. Retriever checks each component against the indexed BOM and looks for a unique filename matching the drawing, detail and component name.
3. Pick the destination once and click **OK**. The picker shows how many drafts were verified. Cancel to leave the folder unchanged.

Shared drafts are copied once. Retriever skips existing files, conflicting filenames and uncertain matches, then lists the reasons below the search results. Select one row and use **Review selected design** to handle a missing component, an ambiguous name or a moved job folder. A completed copy stays in the folder if a later file fails or the program closes.

## Retrieve a component drawing

1. Enter a request in your own words, such as *wedge grip body with air sensing, closest to a 16" O.D.* or *I.D. collet with a grip diameter of approx. 8.0"*. The other fields are optional. Click **Search in Codex** or press **Enter**.
2. Review the prefilled request and press **Send** in Codex. Leave Reference Retriever open. If the destination picker opens, choose a folder or cancel to review individual matches. To check one match, click **Review selected design**.
3. On **Retrieve component**, select the BOM row. **Search source** marks the relevant assembly PDF and page. **Open assembly PDF** lets you check the numbered balloon, sensor callouts and dimension. The chuck O.D. is an assembly dimension and may differ from the body O.D. Check the actual contact for a grip search. For wrapped or unreadable tables, use the PDF to enter the component drawing and detail manually.
4. Click **Find drafts on H:**. The program reads the stamped CAD job path for that assembly and lists the matching Solid Edge drafts in that directory. **Choose source folder** lets you point to a moved job or the correct folder when a stamp is missing.
5. Select the filename and click **Copy draft to…**. Choose the destination folder. The copy keeps its filename and existing Solid Edge model links. An existing destination file is protected.

## Codex and local searches

By default, Codex starts with the newest original Jobs assembly release and works backward. Once the requested number of distinct designs is verified, it saves the matches for Reference Retriever before finishing the report. Reused parts keep their own drawing numbers. To rank by another criterion, include it in the request.

**Search in Codex** uses the [desktop link](https://learn.chatgpt.com/docs/app/commands) to open a new chat. The prompt names the Co-op Design Search skill, includes your wording and any filled fields, and tells Codex where to save the results. Keep the return instructions in the prompt. You can answer follow-up questions in that chat.

Each search has its own matches file in the **Reference Retriever Searches** folder under **Documents\Codex**. If Documents is unavailable or uses a UNC path, the program uses the same subfolder under local application data. Requests too long for a desktop link are saved as UTF-8 text in the same folder and referenced in the prompt. These files remain available after the window closes.

Editing the criteria, starting another search or clicking **Stop waiting** stops watching for that reply. The Codex chat stays open. Use **Load results…** to reopen a saved matches file. If the report arrives without matches in the window, ask Codex in the same chat to finish writing the requested JSON file. The status line shows the expected filename.

**Search index** runs the local helper directly. Use this for a quick drawing-number lookup or for the existing description, customer, designer, grip, outside diameter and air-sensing filters. Only this shortcut uses the built-in phrase rules.

The local **First release** column shows the earliest available release for each drawing across the indexed Jobs rows, excluding cancelled and unused entries. It is an estimate for the whole design. Verified evidence and any requested nearest diameter take priority, then newer releases sort first, with unknown dates last within that group. Loading a saved search keeps its original order.

## Checking the source

- **DMD** means **diamond**. The matcher recognizes **DMD PIN**, **LOCATING PIN, DMD** and **DIAMOND PIN** across BOMs and filenames. The parenthesized word **(OPTIONAL)** stays visible in the BOM and is optional in filenames.
- When the selected BOM entry confirms a requested component from a different drawing number, Retriever also checks that drawing's indexed source folders for the draft. It uses the original component number and detail even when the assembly balloon has another number.
- On review, the program checks the design against the configured index and its exclusions. It looks up the assembly and stamped CAD folder using the library. A matching PDF, page, part and detail take priority. If a Codex suggestion cannot be verified, select a BOM row and check the assembly manually. A BOM's explicit component drawing/detail takes priority over its balloon number. Both copy options wait for you to choose a destination.
- Both H: and its full share, `\\NU-COOP-GIBBS\new-coop\CO-OP-TOOl\solid_edge`, lead to the same job. Historical stamps with the recognizable `Coop\cad files` path are also supported. The Design Search staging folder printed on some assembly drafts is skipped. If the mapped drive is unavailable, the program tries the same folder on the full share.
- A request for detail 7 matches `12345-07_ID_COLLET.dft` and `12345-7 ID collet.dft`. Detail 17 and detail 7A have their own identities. The filename list distinguishes matches on both detail and description from detail-only matches. All alternatives stay visible for selection. Lookups read the immediate source directory.
- For any component, the number can follow the name directly or with a space or underscore. **CLAMP 1**, **clamp1** and **clamp_1** match in both BOM descriptions and draft filenames. **CLAMP 10** and **CLAMP 1A** stay distinct.

## Workstation setup

The default search needs the Codex desktop app with its Windows link handler and the Co-op Design Search skill installed. The executable embeds its lookup adapter and dog icon. Review and local searches use the existing skill, its configured read-only index, the assembly PDF library and Windows access to the CAD share. The program detects the Codex bundled Python runtime or an installed Python 3.10+ on PATH. For a nonstandard installation, set the applicable environment variable before launching.

| Variable | Value |
| --- | --- |
| `COOP_DESIGN_SEARCH_CONFIG` | Path to the skill's configuration JSON. Defaults to `config.local.json` in the skill. |
| `COOP_DESIGN_SEARCH_SKILL` | Installed skill directory containing `scripts\search.py` and `references`. Defaults to `skills\coop-design-search` under the current Codex home. |
| `REFERENCE_RETRIEVER_PYTHON` | Full path to a Python 3.10+ interpreter. |

## Build and test

Run **Build.cmd** to compile the Windows executable. From this program's directory, run `python -B -m unittest discover -s tests -v` for the search, BOM and filename regression tests. Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\Packaged.ps1 -WindowLifecycle` to exercise the Codex prompt and response format, embedded adapter, copy protection, cancellation, duplicate launch, close, executable replacement and relaunch. These tests use simulated replies and never submit a chat. The optional `-LiveRequest`, `-ExpectedSheet` and `-ExpectedDraft` arguments test a known local lookup against the configured index and CAD folder.
