# Bolt Circle Holes v1.0

Bolt Circle Holes places counterbores, A2 adapter holes, inch and metric threads, and editable single holes in a Solid Edge 2026 part. The window uses the saved production layout. Linear dimensions in the window are in inches.

## Install with SE Macro Manager

Publish `BoltCircleHoles-v1.0.zip` from `Compiled Executables` in the **Solid Edge Macros** category using SE Macro Manager Admin. On the workstation, install **BoltCircleHoles v1.0** using SE Macro Manager. For a Solid Edge shortcut, use `BoltCircleHoles\BoltCircleHoles.exe` under the Manager's local installation folder.

The ZIP includes the x64 executable, `C'bore Chart.xls`, the ICO and PNG artwork, and this guide. Keep the workbook beside the executable. The approved layout, A2 and thread presets, and a verified copy of the supplied counterbore data are embedded. The supplied workbook works without Excel or the Access Database Engine. A modified workbook requires the 64-bit Microsoft ACE OLE DB provider unless its portable chart is rebuilt.

## Place a hole

1. Open the part in Solid Edge and run the macro. Choose a hole size or select **Single Hole**.
2. Set **Number of holes** for a pattern. The **6** button selects six. Set **Reverse cutting direction** if needed.
3. Click **Select face / plane**, pick a flat face or reference plane, then click the first hole center. In a multibody part, pick a face on the intended body.
4. For **Single Hole**, the macro places and constrains one .250-inch diameter blind hole with .50 inch of full-diameter depth and a 120-degree drill point. It opens Solid Edge **Hole Options** for that hole. Edit its definition, click **OK**, and finish the edit in Solid Edge.

Counterbore and A2 patterns use a full circle around the part's base Z axis. Their reference occurrence follows the original hole. A2 presets supply the radius. Multiple threads use evenly spaced positions in one native hole group. Multiple-hole placement requires a support perpendicular to base Z and an off-axis first center. Use **View log** for placement diagnostics. The macro minimizes during Single Hole editing. Starting it again brings the existing window forward. Use **Close** or the window’s **X** to exit. Save the part in Solid Edge when ready.

## Build and verify

Run `Build.cmd` on a Windows workstation with the 64-bit .NET Framework compiler and Solid Edge 2026 installed. It builds the executable and Macro Manager ZIP in `Compiled Executables`.

The project’s `Previews` folder contains the layout editor and its saved XML. Run `Build-LayoutPreview.cmd` there, then open **Bolt Circle Holes Layout Preview.exe** to adjust controls. Save the layout and rebuild the macro to embed it in a release.

Run `tests\VerifyThreads.ps1` for the chart, selectors and layout. Run `tests\VerifyPackage.ps1` to publish and install a disposable copy with Macro Manager. The two native fixtures, `tests\VerifyNativeThreads.cmd` and `tests\VerifyHoleOptions.cmd --dismiss-toolbar --verify-shutdown`, use disposable parts in separate Solid Edge sessions.
