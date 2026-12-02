using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Hammill.Automation;

[assembly: AssemblyTitle("Part Display")]
[assembly: AssemblyVersion("1.11.0.0")]

namespace PartDisplay
{
    internal static class Program
    {
        private sealed class SolidEdgeWindow : IWin32Window
        {
            public IntPtr Handle { get; private set; }
            internal SolidEdgeWindow(int handle) { Handle = new IntPtr(handle); }
        }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            const string title = "Part Display";
            try
            {
                using (var iconStream = typeof(Program).Assembly.GetManifestResourceStream("PartDisplay.Icon"))
                using (var windowIcon = new Icon(iconStream))
                {
                    Report report;
                    using (var filter = new OleMessageFilter())
                    using (var connection = new SeConnection(2)) // igDraftDocument
                    {
                        var owner = new SolidEdgeWindow((int)connection.Application.hWnd);
                        report = Engine.Run((object)connection.Document, (views, tags, workbook) => {
                            using (var menu = new ViewPicker(views, tags, workbook, windowIcon))
                                return menu.ShowDialog(owner) == DialogResult.OK;
                        });
                    }
                    if (report == null) return; // Cancel or close before the first CAD edit.

                    using (var form = new Form { Text = title, Icon = windowIcon, ClientSize = new Size(680, 320),
                        StartPosition = FormStartPosition.CenterScreen, MinimizeBox = false })
                    using (var summary = new TextBox { Dock = DockStyle.Fill, Multiline = true,
                        ReadOnly = true, ScrollBars = ScrollBars.Vertical, Text = report.ToString() })
                    using (var close = new Button { Text = "Close", Dock = DockStyle.Bottom,
                        Height = 32, DialogResult = DialogResult.OK })
                    {
                        form.Controls.Add(summary);
                        form.Controls.Add(close);
                        form.AcceptButton = form.CancelButton = close;
                        form.ActiveControl = close;
                        form.ShowDialog();
                    }
                }
            }
            catch (Exception error)
            {
                MessageBox.Show("Open an assembly draft in Solid Edge and finish any active command.\r\n\r\n" +
                    error.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
