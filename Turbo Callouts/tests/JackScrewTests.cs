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
    static List<object> SharedDiameters(dynamic sheet,bool addedDowel=false)
    {
        dynamic circle=sheet.BoltHoleCircles.Item(addedDowel?2:1);
        Require(circle.Count==(addedDowel?3:6),"Unexpected native bolt-circle membership");
        double cx,cy,r;circle.Circle2d(out cx,out cy,out r);
        double expected=addedDowel?2*r/(double)sheet.DrawingViews.Item(1).ScaleFactor:.04572;
        var matches=new List<object>();
        var labels=new HashSet<string>();
        foreach(dynamic dimension in sheet.Dimensions)
        {
            if((int)dimension.DimensionType!=4 || !BoltCircleDimensions.RelatedTo((object)dimension,(object)circle))continue;
            dynamic style=dimension.Style;
            string label=(string)dimension.SubfixString??"";
            Require(labels.Add(label),"Duplicate B.C. family label");
            Require(addedDowel?(label=="(C'BORES)" || label=="(JACK SCREW HOLES)" || label=="(DOWEL PIN HOLES)"):
                label=="","Unexpected B.C. subfix: "+label);
            Require(((string)dimension.SubfixDisplayedText??"")==label,"Family label must display as the native subfix");
            int places=label=="(DOWEL PIN HOLES)"?4:2;
            bool inchPrimary=(int)style.PrimaryUnits==5;
            Require((int)(inchPrimary?style.PrimaryDecimalRoundOff:style.SecondaryDecimalRoundOff)==places+2,"Incorrect family inch precision");
            if((bool)style.DualDisplay)
                Require((int)(inchPrimary?style.SecondaryDecimalRoundOff:style.PrimaryDecimalRoundOff)==places+1,"Incorrect family metric precision");
            Require(Math.Abs((double)dimension.Value-expected)<1e-8 && (string)dimension.SuffixString=="B.C","Incorrect native model diameter");
            matches.Add((object)dimension);
        }
        Require(matches.Count==(addedDowel?3:1),"Unexpected number of diameters on the shared circle");
        return matches;
    }
    static object ReferenceFor(dynamic note)
    {
        object reference;double x,y,z;bool key;
        ((ICalloutTerminator)note).GetTerminator(out reference,out x,out y,out z,out key);
        return reference;
    }
    static RunReport DimensionTestCircle(dynamic copy,RuleBook rules,bool dual)
    {
        // The second circle is a test fixture defined from three real native
        // hole centers. Feed its known targets directly to the diameter stage.
        dynamic sheet=copy.ActiveSheet,circle=sheet.BoltHoleCircles.Item(2);
        var targets=new List<BoltCircleTarget>();
        for(int i=1;i<=sheet.Balloons.Count;i++)
        {
            dynamic refToHole=ReferenceFor(sheet.Balloons.Item(i));
            targets.Add(new BoltCircleTarget { Circle=(object)circle,View=(object)refToHole.Object.DrawingView,
                SheetName=(string)sheet.Name,NoteIndex=i,RepeatedHoleGraphics=new long[0] });
        }
        var report=new RunReport();
        BoltCircleDimensions.Process((object)copy,targets,rules,dual,report,null);
        return report;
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
                if(circles)SharedDiameters(sheet);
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
                if(circles)
                {
                    Require(rerun.BcDimensionsExisting==1 && rerun.BcDimensionsUpdated==0 &&
                        rerun.BcDimensionsCreated==0 && rerun.BcDimensionsReview==0,"The two-place diameter must be reused after reopening");
                    SharedDiameters(copy.ActiveSheet);
                    dynamic leaders=copy.ActiveSheet.Balloons;
                    copy.ActiveSheet.BoltHoleCircles.AddBoltHoleCircleBy3Points(
                        ReferenceFor(leaders.Item(1)),0,ReferenceFor(leaders.Item(2)),0,ReferenceFor(leaders.Item(3)),0);
                    var mixed=DimensionTestCircle((object)copy,rules,dual);
                    Require(mixed.BcDimensionsCreated==3 && mixed.Errors==0 &&
                        mixed.BcDimensionsReview==0,mixed.ToString());
                    // Check the three separate labels and precisions persist
                    // on reopen and a repeat run adds no duplicate diameters.
                    var testPath=Path.ChangeExtension(path,"mixed.dft");
                    copy.SaveCopyAs(testPath);copy.Close(false);copy=null;copy=docs.Open(testPath);
                    reopened=copy.ActiveSheet.Balloons.Item(3);
                    var repeatMixed=DimensionTestCircle((object)copy,rules,dual);
                    Require(repeatMixed.BcDimensionsExisting==3 && repeatMixed.BcDimensionsCreated==0 &&
                        repeatMixed.BcDimensionsUpdated==0 && repeatMixed.BcDimensionsReview==0,repeatMixed.ToString());
                    var familyDimensions=(List<object>)SharedDiameters(copy.ActiveSheet,true);
                    // Ambiguous duplicate labels must be reported before
                    // either dimension's presentation or text is rewritten.
                    dynamic first=familyDimensions[0],second=familyDimensions[1];
                    string firstLabel=first.SubfixString,secondLabel=second.SubfixString;
                    second.SubfixString=firstLabel;
                    var duplicate=DimensionTestCircle((object)copy,rules,dual);
                    Require(duplicate.BcDimensionsReview==1 && duplicate.BcDimensionsUpdated==0 &&
                        duplicate.BcDimensionsCreated==0 && second.SubfixString==firstLabel && first.SubfixString==firstLabel,
                        "Ambiguous family dimensions must remain for review");
                    second.SubfixString=secondLabel;
                    // Remove the jack-screw leader on this copy and verify
                    // recognition of that family through its circle member.
                    foreach(dynamic existing in familyDimensions)existing.Delete();
                    reopened.Delete();
                    var recreated=DimensionTestCircle((object)copy,rules,dual);
                    Require(recreated.BcDimensionsCreated==3 && recreated.BcDimensionsReview==0 &&
                        recreated.Errors==0,recreated.ToString());
                    SharedDiameters(copy.ActiveSheet,true);
                }
                copy.Close(false);copy=null;
            }
            Console.WriteLine("21998 passed in all four menu combinations. Verified its two-place shared B.C. and a mixed-family copy after reopen.");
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
