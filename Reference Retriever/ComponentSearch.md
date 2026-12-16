# Finding individual components with Co-op Design Search

## Choose the assembly first

1. Separate the part to retrieve, the assembly that uses it, and the feature to verify. Use the user's stated assembly type. If the part implies a specific mechanism, use that family. For a part shared across chuck types, start with chucks.
2. Start with `shortlist` on the indexed Jobs descriptions. Keep applicable customer, designer, machine and job filters. Use the assembly family for `--type`. A part name, an I.D. or O.D. direction, a spindle designation or a dimension may appear only on the drawing. Keep plausible family listings that omit those details.
3. Work backward from the newest original assembly release in small batches. Use `search --drawing` only for shortlisted numbers. Reuse reviewed evidence and cached BOM text to find the relevant sheet before opening views. If the text is incomplete, check the BOM visually. Avoid full-library scans.

## Verify the part on the assembly

Use the following examples as patterns for other components. Substitute the actual target and assembly family from the request.

| Request | Jobs shortlist | What to verify on the assembly drawing |
| --- | --- | --- |
| I.D. collet chuck gripping 4.00 in. | `--type "collet chuck"` | Confirm internal gripping. Read the part-piece diameter at the actual collet contact in the section. Compare that grip to 4.00 in. Exclude unrelated bores, collet stock and chuck O.D. For a collet draft, identify the gripping collet in the BOM. |
| Adapter for an A2-8 spindle | `--type "chuck"` | Check the spindle nose callout for A2-8 and follow the mounting view to the spindle-side ADAPTER and its BOM item. A2-8 is an interface designation. An 8-inch diameter or an unrelated adapter cannot establish the match. |
| Cap with an 8.00 in. O.D. | `--type "chuck"` | Check the BOM for CAP first. Follow its numbered balloon into the view or section and read that cap's outside diameter. Ignore the assembly envelope, neighboring diameters and workpiece names such as case cap. |
| Master jaw for an I.D. wedge grip chuck | `--type "wedge grip"` | Confirm a wedge grip chuck with internal gripping in the assembly views. Trace the MASTER JAW BOM item to the wedge mechanism. Exclude top jaws and external-grip layouts. |

For every component, match the BOM description and item to the balloon on the same assembly layout. Allow documented aliases such as DMD for diamond. Keep the explicit component drawing and detail, including reused parts. A spreadsheet description or an unreviewed index value alone cannot verify a match.

## Decide which references qualify

- For sizes, show the actual dimension, unit, difference from the target and source page or section. Preserve tolerance limits. Use the dimension on the requested feature. Never scale an image to infer a missing dimension. Include the verified value or designation and the drawing location in the match reason.
- Honor exact requirements and stated tolerances. For approximate targets, compare the verified sizes and identify near matches explicitly. Keep the newest qualifying designs first unless the user asks for closest size. For closest size, rank by verified distance, breaking ties by original release. State the scope of the comparison.
- Count each verified assembly once. Stop at the requested count under the requested ranking. Leave uncertain or conflicting cases out of the count and explain shortfalls. Send the verified matches to Reference Retriever immediately. Leave its preview window open with all verified drafts checked. The user chooses which drafts to copy, selects a folder and confirms copying.
- Skip the PDF report unless the user requests one. Briefly summarize the matches, evidence and any limitations in chat.
