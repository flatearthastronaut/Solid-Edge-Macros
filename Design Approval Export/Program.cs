using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Hammill.Automation;

[assembly: AssemblyTitle("Design Approval Export")]
[assembly: AssemblyCompany("Hammill")]
[assembly: AssemblyVersion("1.2.0.0")]

namespace Hammill.DesignApproval
{
    internal static class Program
    {
        private const string Title = "Design Approval Export";

        [STAThread]
        private static void Main()
        {
            SingleInstanceWindow.Run(@"Local\Hammill.Macros.DesignApprovalExport", Title, delegate
            {
                Application.EnableVisualStyles();
                try
                {
                    using (var filter = new OleMessageFilter())
                    using (var scope = new ComScope())
                    {
                        dynamic app = scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                        dynamic documents = scope.Own(app.Documents);
                        if ((int)documents.Count == 0)
                            throw new InvalidOperationException("Open a .dft drawing or .asm assembly in Solid Edge first.");
                        dynamic document = scope.Own(app.ActiveDocument);
                        string source = (string)document.FullName;
                        string output = ApprovalExport.Destination(source, DateTime.Today);
                        bool replace = File.Exists(output);
                        if (replace)
                        {
                            bool draft = Path.GetExtension(output) == ".pdf";
                            string sheet = draft ? ApprovalExport.SheetName(document) : null;
                            if (!Prompt("Replace the existing approval file?\r\n\r\n" + output, true)) return;

                            // Solid Edge stays interactive while the prompt is open.
                            // Require the original drawing sheet or assembly at export.
                            dynamic active = scope.Own(app.ActiveDocument);
                            if (!Object.ReferenceEquals((object)active, (object)document) ||
                                (draft && !String.Equals(sheet, ApprovalExport.SheetName(active), StringComparison.Ordinal)))
                                throw new InvalidOperationException("The active document or sheet changed. Run the macro again on the one you want to export.");
                        }
                        ApprovalExport.Publish(output, replace, path => ApprovalExport.Translate(app, document, path));
                        try { app.StatusBar = "Created " + output; }
                        catch (COMException) { Prompt("Created " + output, false); }
                    }
                }
                catch (COMException e)
                {
                    Prompt(e.ErrorCode == unchecked((int)0x800401E3)
                        ? "Open a .dft drawing or .asm assembly in Solid Edge first." : e.Message, false);
                }
                catch (Exception e) { Prompt(e.Message, false); }
            });
        }

        // The shared instance guard can find and restore a WinForms window. Use
        // this same titled form for replacement prompts and actionable errors.
        private static bool Prompt(string message, bool confirmReplacement)
        {
            using (var form = new Form())
            using (var layout = new TableLayoutPanel())
            {
                form.Text = Title;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.AutoScaleMode = AutoScaleMode.Dpi;
                form.AutoSize = true;
                form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                form.MaximizeBox = false;
                form.FormBorderStyle = FormBorderStyle.FixedSingle;
                layout.AutoSize = true;
                layout.Padding = new Padding(14);
                layout.ColumnCount = 1;
                layout.Controls.Add(new Label { Text = message, UseMnemonic = false, AutoSize = true,
                    MaximumSize = new Size(500, 0), Margin = new Padding(3, 3, 3, 12) });
                var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
                if (confirmReplacement)
                    buttons.Controls.Add(new Button { Text = "Replace", AutoSize = true, DialogResult = DialogResult.Yes });
                var close = new Button { Text = confirmReplacement ? "Cancel" : "Close",
                    AutoSize = true, DialogResult = DialogResult.Cancel };
                buttons.Controls.Add(close);
                form.AcceptButton = close;
                form.CancelButton = close;
                layout.Controls.Add(buttons);
                form.Controls.Add(layout);
                form.ActiveControl = close;
                return form.ShowDialog() == DialogResult.Yes;
            }
        }
    }
}
