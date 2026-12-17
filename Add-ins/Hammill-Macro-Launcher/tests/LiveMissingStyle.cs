using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Hammill.Automation;
using Hammill.DimensionStyleCycle;
using Hammill.MacroLauncher;

internal static class LiveMissingStyle
{
    // Recreate the older draft case on a native radius. The selected object's
    // private style has different units from the shared definition of its name.
    static void CheckOverriddenRadius(object application, object document, string path)
    {
        using(var scope=new ComScope())
        {
            dynamic doc=document, sheet=scope.Own(doc.ActiveSheet), circles=scope.Own(sheet.Circles2d);
            dynamic circle=scope.Own(circles.AddByCenterRadius(.04,.05,.000762));
            dynamic dims=scope.Own(sheet.Dimensions), dim=scope.Own(dims.AddRadius(circle));
            dynamic styles=scope.Own(doc.DimensionStyles), style=scope.Own(dim.Style), selection=scope.Own(doc.SelectSet);
            var index=new StyleIndex();
            dynamic inch=scope.Own(index.Find((object)styles,"1 3 place"));
            style.Name=(string)inch.Name;
            style.PrimaryUnits=3; style.SecondaryUnits=5; style.DualDisplay=true;
            style.PrimaryDecimalRoundOff=4; style.SecondaryDecimalRoundOff=5;
            style.TextOrientation=1;
            dim.SubfixString="TYP(2)"; dim.SubfixAlignment=1;
            selection.RemoveAll(); selection.Add(dim);
            double measured=(double)dim.Value, track=(double)dim.TrackDistance;
            Check(((string)style.Name).Trim()=="1 3 place" && (bool)style.DualDisplay && !(bool)inch.DualDisplay &&
                (int)style.PrimaryUnits==3 && (int)style.SecondaryUnits==5 && (int)style.SecondaryDecimalRoundOff==5,
                "native radius has an inch style name and local three-place metric-over-inch display");
            CheckRadiusText((object)dim,".76",".030");
            var file=new StyleSequenceFile(path);
            foreach(int places in new[]{4,2,3})
            {
                string next=Addin.ExecuteStyleCycle(application,file,index);
                if (places==4) CheckRadiusText((object)dim,".762",".0300");
                Check(next.Trim()=="2 "+places+" place m[i]" && (int)style.PrimaryDecimalRoundOff==places+1 &&
                    (int)style.SecondaryDecimalRoundOff==places+2 && (bool)style.DualDisplay && (int)style.PrimaryUnits==3 &&
                    (int)style.SecondaryUnits==5 && (int)style.TextOrientation==1,"override advances in dual horizontal family to "+next);
                Check((int)selection.Count==1 && (double)dim.Value==measured && (double)dim.TrackDistance==track &&
                    (string)dim.SubfixString=="TYP(2)" && (int)dim.SubfixAlignment==1 && !(bool)inch.DualDisplay,
                    "radius measurement, text, alignment, placement, selection and named style are preserved");
            }
            style.TextOrientation=2;
            Check(Addin.ExecuteStyleCycle(application,file,index).Trim()=="4 4 place m[i] (vert)" &&
                (int)style.TextOrientation==2 && (int)style.SecondaryDecimalRoundOff==6, "vertical text override advances into vertical dual family");
            style.DualDisplay=false; style.PrimaryUnits=5; style.PrimaryDecimalRoundOff=5;
            Check(Addin.ExecuteStyleCycle(application,file,index).Trim()=="3 4 place (vert)" && !(bool)style.DualDisplay &&
                (int)style.PrimaryUnits==5 && (int)style.TextOrientation==2, "inch-only override uses vertical inch list");
            style.TextOrientation=1;
            Check(Addin.ExecuteStyleCycle(application,file,index).Trim()=="1 2 place" && (int)style.PrimaryDecimalRoundOff==4,
                "horizontal inch override wraps four to two places");
            selection.RemoveAll();
        }
    }
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }
    private static void CheckRadiusText(object dimension, string metric, string inches)
    {
        using (var scope=new ComScope())
        {
            dynamic data=scope.Own(((dynamic)dimension).GetDisplayData());
            var labels=new List<string>();
            for (int i=0; i<(int)data.GetTextCount(); i++)
            {
                string text=""; double a=0,b=0,c=0,d=0,e=0,f=0,g=0,h=0,j=0;
                data.GetTextAtIndex(i,ref text,ref a,ref b,ref c,ref d,ref e,ref f,ref g,ref h,ref j);
                if (!String.IsNullOrWhiteSpace(text)) labels.Add(text.Trim().TrimStart('0'));
            }
            Check(labels.Contains(metric) && labels.Contains(inches),
                "native radius displays " + metric + " [" + inches + "] (" + String.Join(" | ",labels) + ")");
        }
    }
    [STAThread] static int Main()
    {
        string project = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        string root = Path.GetFullPath(Path.Combine(project, "..", ".."));
        string run = Path.Combine(project, "tests", ".work", "missing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(run);
        string master = Path.Combine(run, MissingStyleImport.MasterName), path = Path.Combine(run, "target.dft");
        File.Copy(Path.Combine(root, MissingStyleImport.MasterName), master); File.Copy(master, path);
        string config = Path.Combine(run, "Hammill.DimensionStyles.txt");
        File.WriteAllText(config, "[Vertical Inch]\n3 3 place (vert)\n3 4 place (vert)\n");
        object target = null, previous = null;
        using (new OleMessageFilter()) using (var scope = new ComScope())
        {
            try
            {
                dynamic app = scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                dynamic docs = scope.Own(app.Documents);
                if ((int)docs.Count > 0) previous = scope.Own(app.ActiveDocument);
                int initialCount = (int)docs.Count;
                target = docs.Open(path);
                CheckOverriddenRadius((object)app,target,Path.Combine(project,"DimensionStyleCycle","Hammill.DimensionStyles.txt"));
                using (var edit = new ComScope())
                {
                    dynamic doc = target, styles = edit.Own(doc.DimensionStyles);
                    var index = new StyleIndex();
                    dynamic existing = edit.Own(index.Find((object)styles, "1 3 place")); existing.Height = .0042;
                    styles.Remove("3 4 place (vert)");
                    string active = (string)styles.Active;
                    dynamic sheet = edit.Own(doc.ActiveSheet), circles = edit.Own(sheet.Circles2d);
                    dynamic circle = edit.Own(circles.AddByCenterRadius(.1, .1, .01));
                    dynamic dims = edit.Own(sheet.Dimensions), dim = edit.Own(dims.AddCircularDiameter(circle));
                    dynamic style = edit.Own(dim.Style); style.Name = "3 3 place (vert)";
                    dim.SuffixString = " B.C"; dim.PrimaryUpperTolerance = "-.002"; dim.PrimaryLowerTolerance = "-.006";
                    double value = (double)dim.Value;
                    dynamic selection = edit.Own(doc.SelectSet); selection.RemoveAll(); selection.Add(dim);
                    var file = new StyleSequenceFile(config);
                    var timer = Stopwatch.StartNew();
                    Check(Addin.ExecuteStyleCycle((object)app, file, index) == "3 4 place (vert)", "same click imports and applies missing vertical style");
                    timer.Stop(); Console.WriteLine("First missing-style click: " + timer.ElapsedMilliseconds + " ms (external COM harness)");
                    Check((int)selection.Count == 1 && (double)dim.Value == value && (string)dim.SuffixString == " B.C" && (string)dim.PrimaryLowerTolerance == "-.006", "selection, measured value, suffix and tolerance survive master open/import/close");
                    Check((double)existing.Height == .0042 && (string)styles.Active == active, "existing customized style and active style preserved");
                    Check((int)docs.Count == initialCount + 1, "helper-opened master closed without closing user documents");
                    dynamic added = edit.Own(index.Find((object)styles, "3 4 place (vert)"));
                    Check((int)added.TextOrientation == 2 && (int)added.PrimaryDecimalRoundOff == 6, "master vertical orientation and four-place precision retained");
                    // Remove access to the source: normal subsequent clicks must
                    // not need to open it or run an import again.
                    File.Move(master, master + ".unavailable");
                    timer.Restart();
                    Check(Addin.ExecuteStyleCycle((object)app, file, index) == "3 3 place (vert)", "next click works with master unavailable");
                    timer.Stop(); Console.WriteLine("Existing-style click: " + timer.ElapsedMilliseconds + " ms (external COM harness)");
                    doc.Save();
                }
                ((dynamic)target).Close(false); ComScope.Release(target); target = null;
                target = docs.Open(path);
                using (var verify = new ComScope())
                {
                    object styles = verify.Own(((dynamic)target).DimensionStyles);
                    Check(verify.Own(new StyleIndex().Find(styles, "3 4 place (vert)")) != null, "imported style persists after save/reopen");
                }
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally { if (target != null) { ((dynamic)target).Close(false); ComScope.Release(target); } if (previous != null) ((dynamic)previous).Activate(); }
        }
    }
}
