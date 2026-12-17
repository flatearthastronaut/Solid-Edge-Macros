# Reference Retriever

Close any older running version and open **Compiled Executables\Reference Retriever v2.1.exe**. Look for the golden retriever carrying a blue drawing.

## Search with a part model

1. Save the part in Solid Edge. Drag one **.par** file from File Explorer onto the blue area above the search box, or click **Browse…**. Check the filename and folder shown there.
2. Describe the part or the features you need in **What are you looking for?** Include any alternate names used on older drawings. For example, drop a drive pin model and ask *Find diamond pin references for the overall layout, angular notch and nose.* Give a count or target dimension only if it matters.
3. Click **Search in Codex**, review the request and press **Send** in Codex. Leave Retriever open. Without a count, Codex picks the smallest set covering the features. Retriever opens the verified drafts for review. Only the drafts you check go to the folder you choose and confirm.

Retriever passes the saved path and your description to Codex. The model stays in its original folder and must be readable from Codex. Save any edits before searching. Use **Replace…** or drop a different part to keep your wording and start over. **Remove** clears the model and restores **Search index**, which only searches indexed fields. Changing the model or search text stops waiting for an earlier reply. That chat stays open.

## Finding individual parts

**Search in Codex** follows [ComponentSearch.md](ComponentSearch.md). Design Search first narrows the indexed Jobs descriptions to the assembly family that could contain the part. For parts shared across chuck types, it starts with chucks. It then checks the shortlisted assemblies for the BOM item and verifies the specific feature in the drawing views.

For instance, an 8-inch cap needs a CAP balloon and a dimension on the cap itself. An adapter for an A2-8 spindle needs the spindle designation and the corresponding adapter at that mounting interface. Name the part or assembly that each dimension applies to in your request.

The project and the executable use the same guide. Edit the guide and run **Build.cmd** to include a rule change. Retriever places a versioned copy in its search workspace and refers to it in both short and long Codex requests. The **Search index** shortcut still runs its local filters.

## Choosing detailing references

When comparing a part model or looking for detailing examples, Codex ranks feature shape ahead of size unless you request a specific size. Dimensions measured from the model alone do not set a size filter. The primary drawing comes first and guides the overall dimension layout, tolerances, finishes, notes and callouts. Each supplemental drawing identifies the feature it covers in its preview caption. For example, use a second pin drawing for its angular notch alone.

## Automatic handoff

When a component search reaches the requested number of distinct designs, Retriever selects the complete result list, checks the BOMs and drafts, and opens **Choose drafts to copy** with all verified drafts checked. An active model search without a requested count also opens previews when the returned designs are distinct and include the component, detail, sheet and reason. Partial, duplicate and manually loaded uncounted results stay available for manual review. Give a short summary in chat and skip the PDF report unless requested.

For Codex searches, save one complete UTF-8 `matches-*.json` file immediately after verification. Set the top-level `requestedCount` to the positive integer the user asked for, even when there is a shortfall. Use null for searches without a requested component count. In `results`, include only the ranked matches with `drawing`, `component`, `componentDrawing`, `detail`, `assembly`, `page` and `reason`. Use strings for drawing and detail numbers, and a one-based integer for the page.

- If Retriever started the search, write the exact reply filename it supplied. The waiting window opens the previews once.
- For a direct request in Codex, launch the latest executable with `--prepare "<absolute path to matches file>"`. If Retriever is already open, use **Load results…** in that window. A duplicate launch only brings the current window forward.
- Verify the preview count. Report any skipped, shared or unavailable items. Leave the checkboxes, **Copy** button and destination to the user. Respect cancellation.

## Preview and copy drafts

1. If previews did not open automatically, select designs with **Ctrl+click**, **Shift+click** or **Ctrl+A** and choose **Preview**. Retriever checks each component against the indexed BOM and resolves its draft.
2. Compare up to three drawings side by side. Click a sheet to enlarge it, then click a dimension to see that area at full size. Click again to fit the sheet. **Done** returns to the previews.
3. Uncheck any drafts you want to leave out. **Select all** and **Clear** apply across pages. The copy button counts only checked drafts.
4. Click **Copy 2 drafts to…** for two checked files, for example. Choose one folder and click **OK**. Cancelling the folder picker preserves the checkboxes. **Back** returns to the results without copying.

The preview shows the first sheet saved inside each Solid Edge draft. Retriever reads it into memory without opening Solid Edge or loading linked models. A missing or unreadable saved view is labeled **Preview unavailable**. Check the filename and assembly before including it. Hover over the filename for the source path.

Shared drafts are copied once. Retriever skips existing files, conflicting filenames and uncertain matches, then lists the reasons below the search results. Select one row and use **Review selected design** to handle a missing component, an ambiguous name or a moved job folder. A completed copy stays in the folder if a later file fails or the program closes.

## Retrieve a component drawing

1. Enter a request in your own words, such as *wedge grip body with air sensing, closest to a 16" O.D.* or *I.D. collet with a grip diameter of approx. 8.0"*. Include any customer, designer or drawing number in the same box. Click **Search in Codex** or press **Enter**.
2. Review the prefilled request and press **Send** in Codex. Leave Reference Retriever open. If the preview window opens, click **Back** to review individual matches. To check one match, click **Review selected design**.
3. On **Retrieve component**, select the BOM row. **Search source** marks the relevant assembly PDF and page. **Open assembly PDF** lets you check the numbered balloon, sensor callouts and dimension. The chuck O.D. is an assembly dimension and may differ from the body O.D. Check the actual contact for a grip search. For wrapped or unreadable tables, use the PDF to enter the component drawing and detail manually.
4. Click **Find drafts on H:**. The program reads the stamped CAD job path for that assembly and lists the matching Solid Edge drafts in that directory. **Choose source folder** lets you point to a moved job or the correct folder when a stamp is missing.
5. Select the filename and click **Preview draft…**. Check the drawing before choosing a destination. The copy keeps its filename and existing Solid Edge model links. An existing destination file is protected.

## Codex and local searches

Codex reviews the newest original Jobs assembly releases first. For detailing references, it ranks the verified results by feature coverage. For a closest-size request, it ranks by distance from the requested size. Reused parts keep their own drawing numbers. **Search index** only filters indexed values. Use Codex for feature comparisons.

**Search in Codex** uses the [desktop link](https://learn.chatgpt.com/docs/app/commands) to open a new chat. The prompt names the Co-op Design Search skill, includes your wording and any selected model path, and tells Codex where to save the results. Keep the return instructions in the prompt. You can answer follow-up questions in that chat.

Each search has its own matches file in the **Reference Retriever Searches** folder under **Documents\Codex**. If Documents is unavailable or uses a UNC path, the program uses the same subfolder under local application data. Requests too long for a desktop link are saved as UTF-8 text in the same folder and referenced in the prompt. These files remain available after the window closes.

Editing the criteria, starting another search or clicking **Stop waiting** stops watching for that reply. The Codex chat stays open. Use **Load results…** to reopen a saved matches file. If Codex finishes without matches appearing in the window, ask it in the same chat to finish writing the requested JSON file. The status line shows the expected filename.

**Search index** runs the local helper directly. Enter a five-digit drawing number by itself or a short design description. This shortcut also recognizes grip diameter, chuck O.D. and air sensing in the text. Use **Search in Codex** for more detailed requests.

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

Run **Build.cmd** to compile the Windows executable. From this program's directory, run `python -B -m unittest discover -s tests -v` for the search, BOM and filename regression tests. Run `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\Packaged.ps1 -WindowLifecycle` to exercise model drops, the Codex prompt and response format, embedded adapter, preview paging, checked-only copying, copy protection, cancellation, duplicate launch, close, executable replacement and relaunch. These tests use simulated replies and never submit a chat. Pass `-LiveModel` with a saved .par path to check the read-only model handoff. The optional `-LiveRequest`, `-ExpectedSheet` and `-ExpectedDraft` arguments test a known local lookup against the configured index and CAD folder.
