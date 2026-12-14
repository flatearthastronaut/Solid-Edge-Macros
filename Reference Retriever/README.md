# Reference Retriever

Open **Compiled Executables\Reference Retriever v1.1.exe** on a Windows workstation with Co-op Design Search configured. Close an older running version first. The **Co-op Design Search** tab calls the installed search helper directly and displays results inside Reference Retriever.

## Retrieve a component drawing

1. Try *wedge grip body with air sensing, closest to a 16" O.D.* and click **Search designs**. The same search works with **wedge grip** in the description, **body** in the BOM component field, **16** in **Chuck O.D. near (in.)**, and **Air sensing** checked. For a part-piece grip search, try *I.D. collet with a grip diameter of approx. 8.0"*. The line above the results shows the interpreted criteria.
2. Select a candidate and click **Review selected design**. The helper searches the indexed Jobs spreadsheet by description, drawing, customer/end user and designer. An air-sensing request checks those designs' indexed assemblies for sensing evidence and looks for the requested BOM component on the same layout. **Review** flags conditional or conflicting sensing notes. Candidates with unknown dimensions follow candidates with measured sizes within each group.
3. On **Retrieve component**, select the BOM row. **Search source** marks the relevant assembly PDF and page. **Open assembly PDF** lets you check the numbered balloon, sensor callouts and dimension. The chuck O.D. is an assembly dimension and may differ from the body O.D. Check the actual contact for a grip search. For wrapped or unreadable tables, use the PDF to enter the component drawing and detail manually.
4. Click **Find drafts on H:**. The program reads the stamped CAD job path for that assembly and lists the matching Solid Edge drafts in that directory. **Choose source folder** lets you point to a moved job or the correct folder when a stamp is missing.
5. Select the filename and click **Copy draft to…**. Choose the destination folder. The copy keeps its filename and existing Solid Edge model links. An existing destination file is protected.

## How the matches work

- The request field recognizes design descriptions, common component names, air sensing and one target diameter in inches. For other phrasing, use the individual fields. The search respects the skill's exclusions and reviewed diameter corrections. A BOM's explicit component drawing/detail takes priority over its balloon number.
- Both H: and its full share, `\\NU-COOP-GIBBS\new-coop\CO-OP-TOOl\solid_edge`, lead to the same job. Historical stamps with the recognizable `Coop\cad files` path are also supported. The Design Search staging folder printed on some assembly drafts is skipped. If the mapped drive is unavailable, the program tries the same folder on the full share.
- A request for detail 7 matches `12345-07_ID_COLLET.dft` and `12345-7 ID collet.dft`. Detail 17 and detail 7A have their own identities. The filename list distinguishes matches on both detail and description from detail-only matches. All alternatives stay visible for selection. Lookups read the immediate source directory.

## Workstation setup

The executable embeds its lookup adapter. It uses the existing Co-op Design Search skill, its configured read-only index, the assembly PDF library and Windows access to the CAD share. It detects the Codex bundled Python runtime or an installed Python 3.10+ on PATH. For a nonstandard installation, set the applicable environment variable before launching.

| Variable | Value |
| --- | --- |
| `COOP_DESIGN_SEARCH_CONFIG` | Path to the skill's configuration JSON. Defaults to `config.local.json` in the skill. |
| `COOP_DESIGN_SEARCH_SKILL` | Installed skill directory containing `scripts\search.py` and `references`. Defaults to `skills\coop-design-search` under the current Codex home. |
| `REFERENCE_RETRIEVER_PYTHON` | Full path to a Python 3.10+ interpreter. |

## Build and test

Run `Build.cmd` to compile the Windows executable. From this program's directory, run `python -B -m unittest discover -s tests -v` for the search, BOM and filename regression tests. Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\Packaged.ps1 -WindowLifecycle` to exercise the embedded adapter, copy protection, cancellation, duplicate launch, close, executable replacement and relaunch. The optional `-LiveRequest`, `-ExpectedSheet` and `-ExpectedDraft` arguments test a known lookup against the configured index and CAD folder.
