# Design Approval Export

Run **Design Approval Export** with a saved drawing or assembly active in Solid Edge. The button exports immediately and shows the output path in the Solid Edge status bar.

| Active document | Example output beside the source file |
| --- | --- |
| `21930-00 Assembly.dft` | `21930 Approval 20261207.pdf` containing the current sheet |
| `Assembly 21930.asm` | `21930 Approval 20261207.stp` containing the assembly |

The macro reads the five-digit drawing number from the source filename and keeps leading zeros. If the filename has no five-digit number or contains different five-digit numbers, the macro explains the naming issue and stops. The date comes from the workstation's local calendar. A second export to the same name offers **Replace** or **Cancel**. Translation uses the open document, including current edits. The macro restores the Solid Edge PDF sheet preference after export.

For a ribbon button, install the ZIP from **Compiled Executables** through your Hammill Macro Manager, then restart Solid Edge. You can also assign the EXE directly to a Solid Edge macro button in the Draft and Assembly environments.

Run `Build.cmd` to compile and package the macro, and `Test.cmd` for the offline regression suite. The live test in `tests/Live.ps1` uses the packaged executable with disposable drawing and assembly files in an open Solid Edge session.
