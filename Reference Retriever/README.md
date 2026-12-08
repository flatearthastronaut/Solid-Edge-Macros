# Reference Retriever

Open **Compiled Executables\Reference Retriever v1.0.exe** on a Windows workstation with Co-op Design Search configured. The program runs independently of Solid Edge.

## Retrieve a component drawing

1. Enter a request such as *I'm looking for an I.D. collet with a grip diameter of approx. 8.0"* and click **Search designs**. You can also enter a design description, a BOM component, and a grip diameter in separate fields. A drawing number, customer/end user, or designer can narrow the search. The collet example automatically uses **collet** as its BOM component. A blank component otherwise shows the drawing-numbered BOM rows.
2. Select a design and click **Review selected design**. The results come from the indexed Jobs spreadsheet. For a grip search, designs with numeric inch evidence appear in order of distance to the target, followed by designs with unknown grip. The selected result shows its source and excerpt. An extracted part diameter can refer to a different surface, so check the actual grip contact.
3. On **Retrieve component**, select the BOM row. **Grip source** identifies the assembly PDF and page used for ranking. **Open assembly PDF** lets you check the numbered balloon and dimension at the grip. For wrapped or unreadable tables, use the PDF to enter the component drawing and detail manually.
4. Click **Find drafts on H:**. The program reads the stamped CAD job path for that assembly and lists the matching Solid Edge drafts in that directory. **Choose source folder** lets you point to a moved job or the correct folder when a stamp is missing.
5. Select the filename and click **Copy draft to…**. Choose the destination folder. The copy keeps its filename and existing Solid Edge model links. An existing destination file is protected.

## How the matches work

- The design lookup uses the installed skill's spreadsheet shortlist, customer exclusions, and reviewed grip corrections. For multi-layout jobs the BOM keeps its source PDF and page. A BOM's explicit component drawing/detail takes priority over its balloon number.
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

Run `Build.cmd` to compile the Windows executable. From this program's directory, run `python -B -m unittest discover -s tests -v` for the search, BOM and filename regression tests. Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\Packaged.ps1 -WindowLifecycle` to exercise the embedded adapter, copy protection, cancellation, duplicate launch, close, executable replacement and relaunch. The optional `-LiveRequest`, `-ExpectedSheet` and `-ExpectedDraft` arguments test a known grip lookup against the configured index and CAD folder.
