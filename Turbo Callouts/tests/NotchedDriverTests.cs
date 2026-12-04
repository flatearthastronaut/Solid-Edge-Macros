using System;
using System.IO;
using System.Runtime.InteropServices;
using TurboCallout;
using HoleTableFormatter;

// Live 21998 regression. Start with a copy of the saved draft or the active
// document, which has four OD-notched counterbores on a 1.80-inch pitch.
internal static class NotchedDriverTests
{
    static void Require(bool ok,string message)
    {
        if(!ok) throw new InvalidOperationException(message);
    }
    static void VerifyDimensions(dynamic sheet)
    {
        int diameters=0,angles=0;
        foreach(dynamic dimension in sheet.Dimensions)
        {
            if((int)dimension.DimensionType==4 && (string)dimension.SuffixString=="B.C")
            {
                Require(Math.Abs((double)dimension.Value-.04572)<1e-8,"Incorrect B.C diameter");
                diameters++;
            }
            if(BoltCircleAngles.Tagged(dimension,BoltCircleAngles.DimensionTag))
            {
                Require(Math.Abs((double)dimension.Value-Math.PI/4)<1e-7,"Incorrect angle");
                angles++;
            }
        }
        Require(diameters==1 && angles==1,"Expected one linked 1.80-inch diameter and one 45-degree angle");
    }
    static void VerifyConflictRollback(dynamic doc,dynamic sheet)
    {
        dynamic circle=sheet.BoltHoleCircles.Item(1);
        object first=circle.Item(1),second=circle.Item(2),reference;
        dynamic note=sheet.Balloons.Item(2);
        double x,y,z;bool key;
        ((ICalloutTerminator)note).GetTerminator(out reference,out x,out y,out z,out key);
        dynamic marks=sheet.CenterMarks;
        dynamic graphic=((dynamic)reference).Object,view=graphic.DrawingView;
        graphic.GetCenterPoint(out x,out y);
        double sx,sy;view.ViewToSheet(x,y,out sx,out sy);
        dynamic conflict=marks.AddByCenter(reference,sx,sy,0.0,true);
        int before=marks.Count;
        try
        {
            using(var engine=new BoltCircles((object)doc))
            {
                string detail;
                Require(engine.Ensure((object)note,(object)sheet,out detail)==BoltCircleResult.Review,"Existing different center mark must cause review");
            }
            Require(circle.Count==2 && circle.IsMember[first,0] && circle.IsMember[second,0] && marks.Count==before,
                "Projection conflict changed the original circle or its marks");
        }
        finally { conflict.Delete(); }
    }
    static void VerifyArcAttachment(dynamic doc,dynamic sheet)
    {
        dynamic note=sheet.Balloons.Item(2);
        object reference;double x,y,z;bool key;
        ((ICalloutTerminator)note).GetTerminator(out reference,out x,out y,out z,out key);
        dynamic pilot=((dynamic)reference).Object,view=pilot.DrawingView;
        pilot.GetCenterPoint(out x,out y);
        foreach(dynamic arc in pilot.ModelMember.DVArcs2d)
        {
            double ax,ay;arc.GetCenterPoint(out ax,out ay);
            if(Math.Abs(x-ax)+Math.Abs(y-ay)>1e-8 || Math.Abs((double)arc.Radius-.004445)>1e-8)continue;
            dynamic duplicate=note.Duplicate(.01,0.0);
            try
            {
                duplicate.SetTerminator(view.GetReferenceToGraphicMember2[arc],0.0,0.0,0.0,false);
                using(var engine=new BoltCircles((object)doc))
                {
                    string detail;
                    Require(engine.Ensure((object)duplicate,(object)sheet,out detail)==BoltCircleResult.Existing &&
                        engine.ProjectionMarksCreated==0,"Trimmed outer rim did not reuse the same native members: "+detail);
                }
            }
            finally { duplicate.Delete(); }
            return;
        }
        throw new InvalidOperationException("Test fixture is missing the concentric trimmed counterbore rim");
    }
    [STAThread] static int Main(string[] args)
    {
        dynamic original=null,copy=null;
        using(new BusyFilter()) try
        {
            dynamic app=Marshal.GetActiveObject("SolidEdge.Application"),docs=app.Documents;
            original=app.ActiveDocument;
            string file=Path.GetFullPath("Inspection/notched-driver-"+Guid.NewGuid().ToString("N")+".dft");
            if(args.Length>0) File.Copy(args[0],file);
            else
            {
                Require(((string)original.Name).StartsWith("21998-xx_driver",StringComparison.OrdinalIgnoreCase),"Activate the 21998 driver draft");
                original.SaveCopyAs(file);
            }
            copy=docs.Open(file);
            dynamic sheet=copy.ActiveSheet;
            // Exercise creation on a clean copy as well as the existing-circle
            // case. Only this temporary document is ever opened for writes.
            bool clean=args.Length>1 && args[1]=="--clean-circle";
            if(clean)
            {
                for(int i=sheet.CenterMarks.Count;i>=1;i--)
                    if((bool)sheet.CenterMarks.Item(i).TwoPoint) sheet.CenterMarks.Item(i).Delete();
                for(int i=sheet.BoltHoleCircles.Count;i>=1;i--) sheet.BoltHoleCircles.Item(i).Delete();
            }
            else VerifyConflictRollback(copy,sheet);
            int originalMarks=sheet.CenterMarks.Count;
            var rules=Automation.LoadRules();
            var first=Automation.FillDocument((object)copy,rules,true,null,true);
            Console.WriteLine(first);
            Require(first.Errors==0 && first.BoltCirclesReview==0 && first.ProjectionMarksCreated==4 &&
                first.BcDimensionsCreated==1 && first.BcAnglesCreated==1,"Notched pattern was not detailed");
            VerifyDimensions(sheet);
            Require(sheet.BoltHoleCircles.Count==1 && sheet.BoltHoleCircles.Item(1).Count==(clean?4:6) &&
                sheet.CenterMarks.Count==originalMarks+4,"Expected four added members and marks");
            VerifyArcAttachment(copy,sheet);
            copy.Save();copy.Close(false);copy=null;copy=docs.Open(file);
            var rerun=Automation.FillDocument((object)copy,rules,true,null,true);
            Require(rerun.Errors==0 && rerun.BoltCirclesExisting==1 && rerun.BcAnglesExisting==1 &&
                rerun.BoltCirclesCreated==0 && rerun.ProjectionMarksCreated==0 && rerun.BcDimensionsCreated==0 &&
                rerun.BcAnglesCreated==0,"Rerun after reopening did not reuse the native annotations");
            VerifyDimensions(copy.ActiveSheet);
            Require(copy.ActiveSheet.BoltHoleCircles.Item(1).Count==(clean?4:6),"Lost native members after reopen");
            Console.WriteLine("21998 native checks passed, including save/reopen and rerun.");
            return 0;
        }
        catch(Exception error){Console.WriteLine(error);return 1;}
        finally
        {
            try{if(copy!=null) copy.Close(false);}
            finally{if(original!=null) original.Activate();}
        }
    }
}
