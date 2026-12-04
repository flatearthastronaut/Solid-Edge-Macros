using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using HoleTableFormatter;
using TurboCallout;

// Use the 21998 driver with its blank jack-screw leader as the source fixture.
// Keep the original open document active again after testing disposable copies.
internal static class JackScrewTests
{
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    // BalloonDisplayedText returns just the primary unit. Read the actual
    // rendered glyph runs to verify the bracketed secondary measurements too.
    static string Rendered(object note)
    {
        dynamic data=((dynamic)note).GetDisplayData();
        try
        {
            var runs=new List<string>();
            for(int i=0;i<(int)data.GetTextCount();i++)
            {
                string run="";double x=0,y=0,z=0,height=0,width=0,angle=0,a=0,b=0,c=0;
                data.GetTextAtIndex(i,ref run,ref x,ref y,ref z,ref height,ref width,ref angle,ref a,ref b,ref c);
                if(!String.IsNullOrEmpty(run) && !run.Contains("%"))runs.Add(run);
            }
            return String.Join("|",runs);
        }
        finally{Com.Release((object)data);}
    }
    [STAThread] static int Main(string[] args)
    {
        dynamic app=null,docs=null,source=null,copy=null;
        using(new BusyFilter()) try
        {
            app=Marshal.GetActiveObject("SolidEdge.Application");docs=app.Documents;source=app.ActiveDocument;
            string root=Path.GetFullPath("Inspection");
            Directory.CreateDirectory(root);
            string prefix="JackScrew-"+Guid.NewGuid().ToString("N")+"-";
            var rules=Automation.LoadRules();
            foreach(bool dual in new[]{false,true})foreach(bool circles in new[]{false,true})
            {
                string path=Path.Combine(root,prefix+(dual?"Dual":"Inch")+(circles?"-BC":"-TYP")+".dft");
                if(args.Length==1)File.Copy(args[0],path);
                else
                {
                    Require(((string)source.Name).StartsWith("21998-xx_driver",StringComparison.OrdinalIgnoreCase),"Activate the 21998 driver first");
                    source.SaveCopyAs(path);
                }
                copy=docs.Open(path);
                dynamic sheet=copy.ActiveSheet,notes=sheet.Balloons,note=notes.Item(3);
                Require(Automation.IsBlank((object)note),"The sample must have a blank third leader");
                var placement=new Placement((object)note);
                int? quantity;
                using(var reader=new NativeHole((object)copy))
                {
                    var hole=reader.Read((object)note,out quantity);
                    Require(hole.Type==8 && hole.HoleAndThreadThrough && quantity==2,"Native counterdrill or through extents were not verified");
                    Require(Notes.Recognize(rules,hole).Family=="Jack-screw hole","Did not recognize the linked M5 feature");
                }
                var result=Automation.FillDocument((object)copy,rules,dual,null,circles);
                Require(result.Filled==1 && result.Errors==0,result.ToString());
                // A stale view may supply note values but no physical edge keys.
                // Exercise the operator's Update View and rerun on this copy.
                if(circles && result.ToString().Contains("Update the drawing view and rerun"))
                {
                    dynamic view=sheet.DrawingViews.Item(1);
                    Require(!(bool)view.IsUpToDate && result.BoltCirclesReview>0,"Expected review for a stale drawing view");
                    view.Update();
                    var refreshed=Automation.FillDocument((object)copy,rules,dual,null,circles);
                    Require(refreshed.Errors==0 && !refreshed.ToString().Contains("Update the drawing view and rerun"),refreshed.ToString());
                    Console.WriteLine(refreshed);
                }
                string text=note.BalloonText,display=note.BalloonDisplayedText;
                string[] lines=display.Trim().Split('\r');
                Console.WriteLine(display);
                Require(lines.Length==3 && lines[0].Trim()=="M5 x 0.8 THRU","Expected native thread size and Smart Thread Depth");
                string shown=Rendered((object)note);
                Require(lines[1].Contains("C'DRILL") && shown.Contains(".22") && shown.Contains("1.00") &&
                    shown.Contains("5.6")==dual && shown.Contains("25.4")==dual,"Clearance size/depth or units are incorrect: "+shown);
                Require(lines[2].Trim()==(circles?"(2)PLC'S EQ. SP. AS SHOWN":"TYP(2)"),"Incorrect quantity");
                placement.Verify((object)note,NoteAlignment.Target((object)note));
                copy.Save();copy.Close(false);copy=null;copy=docs.Open(path);
                var rerun=Automation.FillDocument((object)copy,rules,dual,null,circles);
                Require(rerun.Filled==0 && rerun.Errors==0,rerun.ToString());
                dynamic reopened=copy.ActiveSheet.Balloons.Item(3);
                Require(text==(string)reopened.BalloonText && display==(string)reopened.BalloonDisplayedText &&
                    shown==Rendered((object)reopened),"Rerun changed the saved note");
                copy.Close(false);copy=null;
            }
            Console.WriteLine("21998 jack-screw note passed in all four menu combinations, including rerun after reopen.");
            return 0;
        }
        catch(Exception error){Console.WriteLine(error);return 1;}
        finally
        {
            try{if(copy!=null)copy.Close(false);}
            finally{if(source!=null)source.Activate();Com.Release((object)copy);Com.Release((object)source);Com.Release((object)docs);Com.Release((object)app);}
        }
    }
}
