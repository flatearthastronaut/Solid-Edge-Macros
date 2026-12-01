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
        Type row = callbackType.GetGenericArguments()[0].GetGenericArguments()[0];
        return Delegate.CreateDelegate(callbackType, typeof(Drive21930Menu).GetMethod("Choose").MakeGenericMethod(row));
    }

    public static bool Choose<T>(List<T> rows)
    {
        if (Mode == "Local") return true;
        var binary = typeof(T).Assembly;
        using (var stream = binary.GetManifestResourceStream("PartDisplay.Icon"))
        using (var icon = new Icon(stream))
        using (var menu = (Form)Activator.CreateInstance(binary.GetType("PartDisplay.ViewPicker"),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { rows, icon }, null))
        {
            Exception failure = null;
            menu.Shown += delegate {
                try
                {
                    var list = (ListView)menu.Controls.Find("DrawingViews", true)[0];
                    string[] labels = { "Isometric", "Principal", "A-A", "B-B" };
                    if (list.Items.Count != labels.Length || list.CheckedItems.Count != 0)
                        throw new Exception("Expected four initially unchecked views.");
                    for (int i = 0; i < labels.Length; i++)
                        if (list.Items[i].Text != "Sheet1" || !list.Items[i].SubItems[1].Text.Contains(labels[i]))
                            throw new Exception("Unexpected drawing view: " + list.Items[i].SubItems[1].Text);
                    ((Button)menu.Controls.Find("SelectAll", true)[0]).PerformClick();
                    if (list.CheckedItems.Count != 4) throw new Exception("Select all missed eligible views.");
                    ((Button)menu.Controls.Find("Clear", true)[0]).PerformClick();
                    if (list.CheckedItems.Count != 0) throw new Exception("Clear left views checked.");
                    if (Mode == "Subset") list.Items[3].Checked = true;
                    else if (Mode != "Default") ((Button)menu.Controls.Find("SelectAll", true)[0]).PerformClick();
                    if (Preview != null && Mode == "Subset")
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
}
