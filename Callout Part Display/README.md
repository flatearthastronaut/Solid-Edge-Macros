# Callout Part Display

Open the assembly draft in Solid Edge and run **Compiled Executables/Callout Part Display v1.1.exe**. The macro reads native callouts on all working sheets. Each leader identifies a specific part occurrence in its drawing view.

| Callout text | Derive “Display as Reference” from Assembly | Display as Reference | Visible edge style |
| --- | --- | --- | --- |
| `%UC` | Off | On | Phantom |
| `%REF` | Off | On | Keep existing style |

The marker can be a separate token within a longer note, in the upper, lower, prefix, or suffix text. Matching ignores case. When both markers point to the same occurrence in the same view, the macro applies Phantom once. Detached leaders and targets that cannot be resolved to a part appear in the results for review.

In a section view the macro applies the marker to the same occurrence in every cut segment. Running v1.1 on a draft processed by v1.0 also updates any segments that v1.0 missed. The macro updates the affected views and leaves the draft open for you to inspect and save.

## Build and test

Run `Build.cmd` to compile the standalone x64 .NET Framework executable. Run `Test.cmd` for the offline regression checks.

With Solid Edge running, use 64-bit Windows PowerShell to run `tests/Verify21930.ps1 -DesignFolder <21930 folder>`. The test makes a fresh copy of the design under `.work`, applies the compiled macro, saves and reopens the copy, and verifies the second run and the saved display settings.
