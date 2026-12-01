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
            args[0].GetGenericArguments()[0], args[1].GetGenericArguments()[0]);
        return Delegate.CreateDelegate(callbackType, choose);
    }

    public static bool Choose<T,R>(List<T> rows, List<R> rules)
    {
        if (Mode == "Local") return true;
        var binary = typeof(T).Assembly;
        using (var stream = binary.GetManifestResourceStream("PartDisplay.Icon"))
        using (var icon = new Icon(stream))
        using (var menu = (Form)Activator.CreateInstance(binary.GetType("PartDisplay.ViewPicker"),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { rows, rules, icon }, null))
        {
            Exception failure = null;
            menu.Shown += delegate {
                try
                {
                    var grid = (DataGridView)menu.Controls.Find("DrawingViews", true)[0];
                    var key = (DataGridView)menu.Controls.Find("TagKey", true)[0];
                    string[] tags = { "%REF", "%UC", "%HID", "%NORM" };
                    if (key.Rows.Count != rules.Count || grid.Columns.Count != rules.Count + 1)
                        throw new Exception("Missing tag columns or key entries.");
                    for (int i = 0; i < tags.Length; i++)
                        if (grid.Columns[i + 1].HeaderText != tags[i] || (string)key.Rows[i].Cells[0].Value != tags[i] ||
                            String.IsNullOrWhiteSpace((string)key.Rows[i].Cells[1].Value)) throw new Exception("Missing key for " + tags[i]);
                    if (Mode == "Workbook" && (grid.Columns[5].HeaderText != "%TRIAL" ||
                        (string)key.Rows[4].Cells[1].Value != "Trial description" ||
                        !((string)key.Rows[1].Cells[1].Value).Contains("Dotted"))) throw new Exception("The menu did not reload workbook settings.");
                    string[] labels = { "Isometric", "Principal", "A-A", "B-B" };
                    int sheet = grid.Rows.Count - labels.Length - 1;
                    if (sheet < 2 || (string)grid.Rows[sheet].Cells[0].Value != "Sheet1" ||
                        (string)grid.Rows[0].Cells[0].Value != "Referenced part" || (string)grid.Rows[1].Cells[0].Value != "Instances")
                        throw new Exception("Expected a sheet heading above four views.");
                    if (Mode != "Workbook" && (string)grid.Rows[0].Cells["%UC"].Value != "Screw_ANSI_B18_3_A_3I8x1_1I2_v6.50.par:4")
                        throw new Exception("The menu did not identify the linked screw and its instance number.");
                    if (grid.Columns["%UC"].Width < TextRenderer.MeasureText((string)grid.Rows[0].Cells["%UC"].Value, grid.Font).Width)
                        throw new Exception("The fastener name or instance number is clipped.");
                    var scope = (DataGridViewComboBoxCell)grid.Rows[1].Cells["%UC"];
                    if ((string)scope.Value != "Leader instance") throw new Exception("Incorrect default instance scope.");
                    for (int i = 0; i < labels.Length; i++)
                        if (!((string)grid.Rows[sheet+i+1].Cells[0].Value).Contains(labels[i])) throw new Exception("Unexpected view " + i);
                    if (CheckCells(grid, false) == 0) throw new Exception("Expected checkboxes for other views.");
                    ((Button)menu.Controls.Find("SelectAll", true)[0]).PerformClick();
                    CheckCells(grid, true);
                    ((Button)menu.Controls.Find("Clear", true)[0]).PerformClick();
                    CheckCells(grid, false);
                    if (Mode == "Subset")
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
                    else if (Mode != "Default" && Mode != "Workbook") ((Button)menu.Controls.Find("SelectAll", true)[0]).PerformClick();
                    if (Mode == "Cancel" || Mode == "Close") scope.Value = "All instances";
                    if (Preview != null && Mode == "Instances")
                        using (var picture = new Bitmap(menu.Width, menu.Height))
                        {
                            menu.DrawToBitmap(picture, new Rectangle(Point.Empty, menu.Size));
                            picture.Save(Preview, System.Drawing.Imaging.ImageFormat.Png);
                        }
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
