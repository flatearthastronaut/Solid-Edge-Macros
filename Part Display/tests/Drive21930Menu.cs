using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

// Exercise the compiled macro's real dialog on the four-view 21930 fixture.
// Bind the callback to the release binary's actual ViewPlan type at run time.
public static class Drive21930Menu
{
    public static string Mode, Preview;

    public static Delegate Callback(Type callbackType)
    {
        Application.EnableVisualStyles();
        Type[] args = callbackType.GetGenericArguments();
        var choose = typeof(Drive21930Menu).GetMethod("Choose").MakeGenericMethod(
            args[0].GetGenericArguments()[0], args[1].GetGenericArguments()[0], args[2]);
        return Delegate.CreateDelegate(callbackType, choose);
    }

    public static bool Choose<T,R,W>(List<T> rows, List<R> callouts, W workbook)
    {
        if (Mode == "Local") return true;
        var binary = typeof(T).Assembly;
        using (var stream = binary.GetManifestResourceStream("PartDisplay.Icon"))
        using (var icon = new Icon(stream))
        using (var menu = (Form)Activator.CreateInstance(binary.GetType("PartDisplay.ViewPicker"),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { rows, callouts, workbook, icon }, null))
        {
            Exception failure = null;
            menu.Shown += delegate {
                try
                {
                    var grid = (DataGridView)menu.Controls.Find("DrawingViews", true)[0];
                    var key = (Panel)menu.Controls.Find("TagKey", true)[0];
                    var legend = new Dictionary<string,Control>();
                    foreach (Control entry in key.Controls)
                    {
                        legend.Add(entry.Name, entry);
                        if (!key.ClientRectangle.Contains(entry.Bounds)) throw new Exception("Clipped key entry: " + entry.Name);
                    }
                    foreach (string tag in new[] { "%REF", "%UC", "%HID", "%NORM" })
                        if (!legend.ContainsKey(tag) || String.IsNullOrWhiteSpace(legend[tag].Controls["Description"].Text))
                            throw new Exception("Missing tag or description in the full key: " + tag);
                    foreach (string tag in new[] { "%REF", "%UC", "%HID", "%NORM" })
                        if (!(legend[tag].Controls["Example"] is PictureBox) || ((PictureBox)legend[tag].Controls["Example"]).Image == null)
                            throw new Exception("The supplied example is missing for " + tag);
                    if (legend.Count == 4 && (legend["%UC"].Left <= legend["%REF"].Right ||
                        legend["%UC"].Top != legend["%REF"].Top || legend["%HID"].Top <= legend["%REF"].Bottom ||
                        legend["%HID"].Left != legend["%REF"].Left || legend["%NORM"].Top != legend["%HID"].Top ||
                        legend["%NORM"].Left != legend["%UC"].Left))
                        throw new Exception("Expected REF and UC above HID and NORM.");
                    if (grid.Columns.Count != callouts.Count + 1)
                        throw new Exception("Expected one destination column per detected callout tag.");
                    if (Mode == "Untagged")
                    {
                        if (callouts.Count != 0) throw new Exception("Expected no tagged callouts.");
                        menu.AcceptButton.PerformClick();
                        return;
                    }
                    if (Mode.StartsWith("Nested"))
                    {
                        if (callouts.Count != 1 || !grid.Columns.Contains("%REF")) throw new Exception("Expected only the REF destination column.");
                        var level = (DataGridViewComboBoxCell)grid.Rows[1].Cells["%REF"];
                        if ((string)level.Value != "Part" || !((string)level.Items[1]).Contains("Inner.asm:1"))
                            throw new Exception("Missing immediate containing assembly or incorrect default.");
                        if (Mode == "NestedAssembly")
                        {
                            grid.CurrentCell = level;
                            grid.BeginEdit(true);
                            ((ComboBox)grid.EditingControl).SelectedIndex = 1;
                            grid.NotifyCurrentCellDirty(true);
                            grid.EndEdit();
                            SetColumns(menu, grid, true);
                            if (Preview != null) SavePreview(menu);
                        }
                        menu.AcceptButton.PerformClick();
                        return;
                    }
                    if (Mode == "Workbook" && (!legend.ContainsKey("%TRIAL") ||
                        legend["%TRIAL"].Controls["Description"].Text != "Trial description" ||
                        ((PictureBox)legend["%TRIAL"].Controls["Example"]).Image == null ||
                        !legend["%UC"].Controls["Description"].Text.Contains("Dotted"))) throw new Exception("The menu did not reload workbook settings.");
                    string[] labels = { "Isometric", "Principal", "A-A", "B-B" };
                    int sheet = grid.Rows.Count - labels.Length - 1;
                    if (sheet != 3 || (string)grid.Rows[sheet].Cells[0].Value != "Sheet1" ||
                        (string)grid.Rows[0].Cells[0].Value != "Referenced part" || (string)grid.Rows[1].Cells["%UC"].Value != "Part")
                        throw new Exception("Expected a sheet heading above four views.");
                    if (Mode != "Workbook" && (string)grid.Rows[0].Cells["%UC"].Value != "Screw_ANSI_B18_3_A_3I8x1_1I2_v6.50.par:4")
                        throw new Exception("The menu did not identify the linked screw and its instance number.");
                    if (grid.Columns["%UC"].Width < TextRenderer.MeasureText((string)grid.Rows[0].Cells["%UC"].Value, grid.Font).Width)
                        throw new Exception("The fastener name or instance number is clipped.");
                    var scope = (DataGridViewComboBoxCell)grid.Rows[2].Cells["%UC"];
                    if ((string)scope.Value != "Leader instance") throw new Exception("Incorrect default instance scope.");
                    for (int i = 0; i < labels.Length; i++)
                        if (!((string)grid.Rows[sheet+i+1].Cells[0].Value).Contains(labels[i])) throw new Exception("Unexpected view " + i);
                    if (CheckCells(grid, false) == 0) throw new Exception("Expected checkboxes for other views.");
                    SetColumns(menu, grid, true);
                    CheckCells(grid, true);
                    SetColumns(menu, grid, false);
                    CheckCells(grid, false);
                    if (Mode == "Duplicates")
                    {
                        var a = grid.Columns["%REF (1)"];
                        var b = grid.Columns["%REF (2)"];
                        if (a == null || b == null) throw new Exception("Missing independent REF columns.");
                        ColumnButton(menu, a, true).PerformClick();
                        ColumnButton(menu, b, true).PerformClick();
                        ColumnButton(menu, b, false).PerformClick();
                        foreach (DataGridViewRow row in grid.Rows)
                            foreach (DataGridViewCell cell in row.Cells)
                                if (cell is DataGridViewCheckBoxCell && !Object.Equals(cell.Value, cell.ColumnIndex == a.Index))
                                    throw new Exception("Bulk selection affected another column.");
                        ColumnButton(menu, a, false).PerformClick();
                        var body = (string)grid.Rows[0].Cells[a.Index].Value == "body 21930.par:1" ? a : b;
                        Toggle(grid, grid.Rows[sheet+4].Cells[body.Index]);
                        if (Object.Equals(grid.Rows[sheet+4].Cells[body == a ? b.Index : a.Index].Value, true))
                            throw new Exception("Selecting one REF selected the other REF.");
                    }
                    else if (Mode == "Subset")
                    {
                        // Different destinations receive different tags. The
                        // last click goes directly into Apply without visiting another cell.
                        Toggle(grid, grid.Rows[sheet+1].Cells["%UC"]);
                        Toggle(grid, grid.Rows[sheet+4].Cells["%REF"]);
                    }
                    else if (Mode == "Instances")
                    {
                        Toggle(grid, grid.Rows[sheet+4].Cells["%UC"]);
                        grid.CurrentCell = scope;
                        if (!grid.BeginEdit(true)) throw new Exception("The instance dropdown could not be opened.");
                        ((ComboBox)grid.EditingControl).SelectedItem = "All instances";
                        grid.NotifyCurrentCellDirty(true);
                        grid.EndEdit();
                        if ((string)scope.Value != "All instances") throw new Exception("The instance dropdown did not commit.");
                        if (!Object.Equals(grid.Rows[sheet+4].Cells["%UC"].Value, true))
                            throw new Exception("Changing instance scope lost a checked destination.");
                    }
                    else if (Mode != "Default" && Mode != "Workbook") SetColumns(menu, grid, true);
                    if (Mode == "Cancel" || Mode == "Close") scope.Value = "All instances";
                    if (Preview != null && Mode == "Duplicates") SavePreview(menu);
                    if (Mode == "Close") menu.Close();
                    else if (Mode == "Cancel") menu.CancelButton.PerformClick();
                    else menu.AcceptButton.PerformClick();
                }
                catch (Exception e) { failure = e; menu.Close(); }
            };
            var answer = menu.ShowDialog();
            if (failure != null) throw failure;
            return answer == DialogResult.OK;
        }
    }

    private static Button ColumnButton(Form menu, DataGridViewColumn column, bool select)
    {
        return (Button)menu.Controls.Find((select ? "SelectAll" : "Clear") + column.Index, true)[0];
    }

    private static void SetColumns(Form menu, DataGridView grid, bool select)
    {
        for (int c = 1; c < grid.Columns.Count; c++) ColumnButton(menu, grid.Columns[c], select).PerformClick();
    }

    private static void SavePreview(Form menu)
    {
        using (var picture = new Bitmap(menu.Width, menu.Height))
        {
            menu.DrawToBitmap(picture, new Rectangle(Point.Empty, menu.Size));
            picture.Save(Preview, System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    private static int CheckCells(DataGridView grid, bool expected)
    {
        int count = 0;
        foreach (DataGridViewRow row in grid.Rows)
            foreach (DataGridViewCell cell in row.Cells)
                if (cell is DataGridViewCheckBoxCell)
                {
                    if (row.Tag == null || !Object.Equals(cell.Value, expected)) throw new Exception("Unexpected checkbox state.");
                    count++;
                }
        return count;
    }

    private static void Toggle(DataGridView grid, DataGridViewCell cell)
    {
        if (!(cell is DataGridViewCheckBoxCell)) throw new Exception("Expected an eligible checkbox.");
        grid.CurrentCell = cell;
        cell.AccessibilityObject.DoDefaultAction();
        if (!Object.Equals(cell.Value, true)) throw new Exception("Checkbox click was not committed.");
    }
}
