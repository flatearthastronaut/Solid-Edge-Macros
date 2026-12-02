using System;
using System.IO;
using System.Runtime.InteropServices;
using Part=SolidEdge.Part.Interop;
using SE=SolidEdge.Framework.Interop;
using Geometry=SolidEdge.Geometry.Interop;
using Support=SolidEdge.FrameworkSupport.Interop;
using BoltCircleHoles;
class VerifyNativeThreads
{
    // Reacquire the current outside face after each cut, just as a new mouse pick does.
    internal static Geometry.Face EndFace(Part.Model model, bool upper, out double z)
    {
        var faces=((Geometry.Body)model.Body).Faces[Geometry.FeatureTopologyQueryTypeConstants.igQueryPlane];
        Geometry.Face end=null;
        z=upper ? double.MinValue : double.MaxValue;
        foreach(Geometry.Face face in faces)
        {
            var plane=(Geometry.Plane)face.Geometry;
            Array root=new double[3],normal=new double[3];
            plane.GetRootPoint(ref root);plane.GetNormalVector(ref normal);
            double height=HoleEngine.Vector(root)[2];
            if(Math.Abs(HoleEngine.Vector(normal)[2])>.999 && (upper ? height>z : height<z))
            {
                end=face;
                z=height;
            }
        }
        if(end==null || Math.Abs(z)<.001)throw new Exception("Expected a cap displaced from the base XY plane");
        return end;
    }

    static int GlobalPlaneCount(Part.PartDocument part)
    {
        int count=0;
        for(int i=1;i<=part.RefPlanes.Count;i++)
            if(part.RefPlanes.Item(i).Global)count++;
        return count;
    }

    static void VerifyPatternCenter(Part.Pattern pattern)
    {
        var layout=pattern.Profile;
        var definition=layout.CircularPatterns2d.Item(1);
        object curve=definition.GetGeometry();
        var arc=curve as Support.Arc2d;
        if(arc!=null && Math.Abs(Math.Abs(arc.SweepAngle)-2*Math.PI)>1e-5)
            throw new Exception("Expected a full-circle pattern sweep; actual radians: "+arc.SweepAngle);
        double u,v,x,y,z;
        if(arc!=null)arc.GetCenterPoint(out u,out v);
        else ((Support.Circle2d)curve).GetCenterPoint(out u,out v);
        layout.Convert2DCoordinate(u,v,out x,out y,out z);
        if(Math.Abs(x)+Math.Abs(y)>1e-9)throw new Exception("Pattern center moved off the model Z axis");

        // Read the persisted parents. A fixed center or two coincident coordinates
        // cannot pass: the center must participate in point-on relations to BOTH axes.
        bool onX=false,onY=false;
        var relations=(Support.Relations2d)layout.Relations2d;
        for(int i=1;i<=relations.Count;i++)
        {
            var rel=relations.Item(i);
            if(rel.Type!=(int)SE.ObjectType.igPointOnRelation2d)continue;
            int count;
            rel.GetRelatedObjectCount(out count);
            bool ownsCenter=false;
            Support.Line2d line=null;
            for(int j=1;j<=count;j++)
            {
                object item;int key;
                rel.GetRelatedObject(j,out item,out key);
                if(Object.ReferenceEquals(item,curve) && key==0)ownsCenter=true;
                if(item is Support.Line2d)line=(Support.Line2d)item;
            }
            if(!ownsCenter || line==null)continue;
            double sx,sy,ex,ey;
            line.GetStartPoint(out u,out v);layout.Convert2DCoordinate(u,v,out sx,out sy,out z);
            line.GetEndPoint(out u,out v);layout.Convert2DCoordinate(u,v,out ex,out ey,out z);
            onX |= Math.Abs(sy)+Math.Abs(ey)<1e-9 && Math.Abs(ex-sx)>1e-9;
            onY |= Math.Abs(sx)+Math.Abs(ex)<1e-9 && Math.Abs(ey-sy)>1e-9;
        }
        if(!onX || !onY)throw new Exception("Pattern is missing a center relationship to a model axis: X="+onX+" Y="+onY);
        object desc=null;
        if(pattern.get_Status(out desc)!=Part.FeatureStatusConstants.igFeatureOK)throw new Exception("Invalid pattern: "+desc);
    }

    static double[] SeedPosition(Part.Hole seed)
    {
        var profile=(Part.Profile)seed.Profile;
        double u,v,x,y,z;
        profile.Holes2d.Item(1).GetCenterPoint(out u,out v);
        profile.Convert2DCoordinate(u,v,out x,out y,out z);
        return new[]{x,y,z};
    }

    static void VerifyReferenceOccurrence(Part.Pattern pattern,Part.Hole seed)
    {
        var layout=pattern.Profile;
        var definition=layout.CircularPatterns2d.Item(1);
        var arc=(Support.Arc2d)definition.GetGeometry();
        double u,v,x,y,z;
        arc.GetStartPoint(out u,out v);
        layout.Convert2DCoordinate(u,v,out x,out y,out z);
        var center=SeedPosition(seed);
        if(definition.ReferenceOccurrence!=0 || Math.Abs(x-center[0])+Math.Abs(y-center[1])>1e-8)
            throw new Exception("Reference occurrence did not follow the original hole center");
        var relations=(Support.Relations2d)layout.Relations2d;
        for(int i=1;i<=relations.Count;i++)
        {
            var rel=relations.Item(i);
            if(rel.Type!=(int)SE.ObjectType.igKeyPointRelation2d)continue;
            int count;
            rel.GetRelatedObjectCount(out count);
            bool start=false,rim=false;
            for(int j=1;j<=count;j++)
            {
                object item;int key;
                rel.GetRelatedObject(j,out item,out key);
                if(Object.ReferenceEquals(item,arc))start=key==1;
                else if(item is Support.Circle2d || item is Support.Arc2d)rim=key==0;
            }
            if(start && rim)return;
        }
        throw new Exception("Missing native keypoint link from reference occurrence to the projected seed rim");
    }

    static void MoveOriginalHole(Part.PartDocument part,Part.Hole seed)
    {
        var original=SeedPosition(seed);
        double radius=Math.Sqrt(original[0]*original[0]+original[1]*original[1]);
        var dimensions=(Support.Dimensions)((Part.Profile)seed.Profile).Dimensions;
        for(int i=1;i<=dimensions.Count;i++)
        {
            var dim=dimensions.Item(i);
            if(!dim.Constraint || Math.Abs(dim.Value-radius)>1e-8)continue;
            double expected=radius-.004;
            dim.Value=expected;
            part.Recompute();
            var moved=SeedPosition(seed);
            if(Math.Abs(Math.Sqrt(moved[0]*moved[0]+moved[1]*moved[1])-expected)>1e-8)
                throw new Exception("Test failed to move the original hole");
            return;
        }
        throw new Exception("Missing seed hole driving radius");
    }

    static void VerifyMachinedRing(Part.Model model,Part.Hole seed,double rimRadius,int count)
    {
        // Inspect physical entry rims, independently of what the pattern sketch says.
        var start=SeedPosition(seed);
        var found=new bool[count];
        var edges=(Geometry.Edges)((Geometry.Body)model.Body).Edges[Geometry.FeatureTopologyQueryTypeConstants.igQueryAll];
        foreach(Geometry.Edge edge in edges)
        {
            var rim=edge.Geometry as Geometry.Circle;
            if(rim==null || Math.Abs(rim.Radius-rimRadius)>1e-8)continue;
            Array xyz=new double[3];rim.GetCenterPoint(ref xyz);
            var center=HoleEngine.Vector(xyz);
            if(Math.Abs(center[2]-start[2])>1e-8)continue;
            for(int i=0;i<count;i++)
            {
                double angle=2*Math.PI*i/count;
                double x=start[0]*Math.Cos(angle)-start[1]*Math.Sin(angle);
                double y=start[0]*Math.Sin(angle)+start[1]*Math.Cos(angle);
                if(Math.Abs(center[0]-x)+Math.Abs(center[1]-y)<1e-8)found[i]=true;
            }
        }
        if(Array.IndexOf(found,false)>=0)throw new Exception("Missing physical hole in "+count+"-hole pattern");
    }

    static void CheckButtonPatterns(Part.PartDocument part,Part.Model model)
    {
        var chart=Chart.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","C'bore Chart.xls"));
        var button=A2Chart.Load(chart)[1]; // A2-5 button.
        foreach(int count in new[]{2,6})
        {
            double z;
            var face=EndFace(model,true,out z);
            double angle=count==2 ? Math.PI/6 : Math.PI/3;
            var pick=new[]{.05*Math.Cos(angle),.05*Math.Sin(angle),z};
            var seed=(Part.Hole)HoleEngine.Create(part,model,face,pick,button,false,count);
            var pattern=model.Patterns.Item(model.Patterns.Count);
            VerifyReferenceOccurrence(pattern,seed);
            VerifyPatternCenter(pattern);
            VerifyMachinedRing(model,seed,button.Drill*.0254/2,count);
        }
        Console.WriteLine("PASS BUTTON: verified seed link, axis link and every machined entry in two- and six-hole A2 patterns");
    }

    internal static void VerifySingleHolePlacement(Part.Hole hole,double[] pick)
    {
        var delta=HoleEngine.Difference(SeedPosition(hole),pick);
        var dims=(Support.Dimensions)((Part.Profile)hole.Profile).Dimensions;
        double radius=Math.Sqrt(pick[0]*pick[0]+pick[1]*pick[1]);
        // On this upper cap, the construction line runs from the hole to the axis.
        // Preserve its quadrant when comparing the native driving angle.
        double angle=Math.Atan2(pick[0],-pick[1]);
        if(angle<0)angle+=2*Math.PI;
        bool drivesRadius=false,drivesAngle=false;
        // Solid Edge may also expose automatic Hole dimensions through this collection.
        // Check the two actual placement measurements independent of ordering.
        for(int i=1;i<=dims.Count;i++)
        {
            var dim=dims.Item(i);
            if(!dim.Constraint)continue;
            drivesRadius |= Math.Abs(dim.Value-radius)<1e-8;
            drivesAngle |= Math.Abs(dim.Value-angle)<1e-8;
        }
        if(HoleEngine.Dot(delta,delta)>1e-16 || !drivesRadius || !drivesAngle)
            throw new Exception("Simple hole placement mismatch: delta="+String.Join(", ",delta)+" driving radius="+drivesRadius+" angle="+drivesAngle);
    }

    static void CheckSimpleHole(Part.PartDocument part,Part.Model model)
    {
        int holes=model.Holes.Count,patterns=model.Patterns.Count,groups=model.UserDefinedPatterns.Count;
        int planes=GlobalPlaneCount(part),geometries=model.HoleGeometries.Count;
        double z;
        var face=EndFace(model,true,out z);
        var pick=new[]{.018,-.014,z};
        // Use a stale quantity of six to exercise the engine guard independently of the UI.
        var hole=(Part.Hole)HoleEngine.Create(part,model,face,pick,HoleSize.NewSimpleHole(),false,6);
        if(model.Holes.Count!=holes+1 || model.HoleGeometries.Count!=geometries+1 ||
            model.Patterns.Count!=patterns || model.UserDefinedPatterns.Count!=groups || GlobalPlaneCount(part)!=planes)
            throw new Exception("Simple hole did not create exactly one independent hole on the selected face");
        var data=(Part.HoleData)hole.HoleData;
        if(hole.ExtentType!=Part.FeaturePropertyConstants.igFinite || data.HoleType!=Part.FeaturePropertyConstants.igRegularHole ||
            data.TreatmentType!=Part.FeaturePropertyConstants.igNone || data.VBottomDimType!=Part.FeaturePropertyConstants.igVBottomDimToFlat ||
            Math.Abs(data.HoleDiameter-.250*.0254)>1e-9 || Math.Abs(hole.Depth-.50*.0254)>1e-9)
            throw new Exception("Incorrect simple-hole diameter, depth or type");
        VerifySingleHolePlacement(hole,pick);
        MoveOriginalHole(part,hole);
        var before=SeedPosition(hole);
        // Redefine the same feature as a counterbore, just as the user intends.
        hole.HoleData=part.HoleDataCollection.Add(Part.FeaturePropertyConstants.igCounterboreHole,.250*.0254,
            CounterboreDiameter:.375*.0254,CounterboreDepth:.125*.0254,TreatmentType:Part.FeaturePropertyConstants.igNone,
            CounterboreProfileLocationType:Part.FeaturePropertyConstants.igCounterboreProfileIsAtTop,IgnoreSavedDefaultValues:true);
        part.Recompute();
        data=(Part.HoleData)hole.HoleData;
        var delta=HoleEngine.Difference(SeedPosition(hole),before);
        object description=null;
        if(data.HoleType!=Part.FeaturePropertyConstants.igCounterboreHole || Math.Abs(data.CounterboreDiameter-.375*.0254)>1e-9 ||
            hole.get_Status(out description)!=Part.FeatureStatusConstants.igFeatureOK || HoleEngine.Dot(delta,delta)>1e-16)
            throw new Exception("Could not redefine the simple hole in place");
        Console.WriteLine("PASS SIMPLE HOLE: one .250 x .50 blind hole, driving placement, and redefinition as a counterbore");
    }

    static void CheckFacePlacement(Part.PartDocument part,Part.Model model)
    {
        int planes=GlobalPlaneCount(part);
        var size=new HoleSize{Screw="1/4",Drill=.28,Bore=.41,Depth=.28};
        // The first two picks are on the same elevated face. This catches the older
        // second-hole regression where the new profile silently moved back to Z=0.
        for(int i=0;i<3;i++)
        {
            double z;
            var face=EndFace(model,i<2,out z);
            double[] point={.015+i*.008,.075,z};
            var selection=i==1 ? ThreadChart.Load(false)[3] : size;
            int quantity=i==0 ? 1 : (i==1 ? 6 : 3);
            // A circular pattern also owns a profile set. Inspect the seed's set.
            int seedSetIndex=part.ProfileSets.Count+1;
            object feature=HoleEngine.Create(part,model,face,point,selection,false,quantity);
            if(feature==null || GlobalPlaneCount(part)!=planes)throw new Exception("Face placement added a standalone plane");
            var set=part.ProfileSets.Item(seedSetIndex);
            for(int j=1;j<=set.Profiles.Count;j++)
            {
                var member=set.Profiles.Item(j);
                if(member.Holes2d.Count!=1)throw new Exception("Expected a hole center on the selected face");
                double u,v,x,y,actualZ;
                member.Holes2d.Item(1).GetCenterPoint(out u,out v);
                member.Convert2DCoordinate(u,v,out x,out y,out actualZ);
                if(Math.Abs(actualZ-z)>1e-9)throw new Exception("Hole is off the picked face");
            }
        }
        // A failure after the face-local support is allocated must remove it as well.
        int planesBeforeFailure=part.RefPlanes.Count, sets=part.ProfileSets.Count, holes=model.Holes.Count;
        double top;
        var upperFace=EndFace(model,true,out top);
        bool rejected=false;
        try{HoleEngine.Create(part,model,upperFace,new[]{.2,.18,top},size,false,1);}
        catch(InvalidOperationException){rejected=true;}
        if(!rejected || part.RefPlanes.Count!=planesBeforeFailure || part.ProfileSets.Count!=sets || model.Holes.Count!=holes)
            throw new Exception("Failed face placement left a plane, profile set, or hole");
        Console.WriteLine("PASS FACE: single counterbore, repeated top-face thread group, bottom-face counterbore pattern, and failed placement; no new standalone planes");
    }

    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out uint processId);
    [STAThread] static int Main()
    {
        Part.PartDocument part=null;
        SE.Application owned=null;
        string scratchPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pattern-center-"+Guid.NewGuid().ToString("N")+".par");
        try
        {
            // Never run the fixture against an operator's open document or session.
            var existing=System.Diagnostics.Process.GetProcessesByName("Edge");
            var app=(SE.Application)Activator.CreateInstance(Type.GetTypeFromProgID("SolidEdge.Application",true));
            uint pid;GetWindowThreadProcessId(new IntPtr(app.hWnd),out pid);
            foreach(var process in existing)if(process.Id==pid)throw new Exception("Expected a separate Solid Edge process.");
            if(app.Documents.Count!=0)throw new Exception("Expected a new, empty Solid Edge session.");
            owned=app;app.Visible=true;app.DisplayAlerts=false;
            part=(Part.PartDocument)app.Documents.Add("SolidEdge.PartDocument");
            part.ModelingMode=Part.ModelingModeConstants.seModelingModeOrdered;
            part.Activate();app.DoIdle();
            foreach(bool metric in new[]{false,true})foreach(var row in ThreadChart.Load(metric))
            {
                Part.HoleData data=null;
                try
                {
                    data=ThreadChart.AddData(part,row);ThreadChart.Configure(data,row);
                    if(Math.Abs(data.ThreadDepth-row.Thread.FullDepthInches*.0254)>1e-9)throw new Exception("Depth mismatch");
                    Console.WriteLine("PASS TABLE {0} tap_in={1:F6} thread_in={2:F3}",row.Screw,data.ThreadTapDrillDiameter/.0254,data.ThreadDepth/.0254);
                }
                finally{if(data!=null)data.Delete();}
            }
            Part.RefPlane plane=null;
            for(int i=1;i<=3;i++)
            {
                var p=part.RefPlanes.Item(i);Array n=new double[3];p.GetNormal(ref n);
                if(Math.Abs(HoleEngine.Vector(n)[2])>.99){plane=p;break;}
            }
            if(plane==null)throw new Exception("No XY plane");
            var profile=part.ProfileSets.Add().Profiles.Add(plane);
            profile.Circles2d.AddByCenterRadius(0,0,.1);
            if(profile.End(Part.ProfileValidationType.igProfileClosed)!=0)throw new Exception("Base profile failed");
            Array profiles=new object[]{profile};
            var model=part.Models.AddFiniteExtrudedProtrusion(1,ref profiles,Part.FeaturePropertyConstants.igSymmetric,.15);
            foreach(bool metric in new[]{false,true})
            {
                var size=ThreadChart.Load(metric)[metric ? 7 : 3];
                int before=model.Holes.Count,groups=model.UserDefinedPatterns.Count,geometryCount=model.HoleGeometries.Count;
                double beforeVolume=((Geometry.Body)model.Body).Volume;
                var group=(Part.UserDefinedPattern)HoleEngine.Create(part,model,plane,new[]{metric ? .065 : .04,0.0,0.0},size,false,6);
                object desc=null;
                if(group.get_Status(out desc)!=Part.FeatureStatusConstants.igFeatureOK)throw new Exception("Hole group status failed");
                if(model.Holes.Count!=before || model.UserDefinedPatterns.Count!=groups+1 || model.Patterns.Count!=0)
                    throw new Exception("Expected one native Hole group, no separate holes or circular Pattern");
                int count=0,features=0;group.GetNumberOfOccurrences(out count,out features);
                if(count!=6 || model.HoleGeometries.Count!=geometryCount+6)throw new Exception("Not all six physical holes were created");
                var set=part.ProfileSets.Item(part.ProfileSets.Count);
                if(set.Profiles.Count!=6)throw new Exception("Incorrect profile count");
                double drill=0;
                for(int i=1;i<=6;i++)
                {
                    var member=set.Profiles.Item(i);
                    if(member.Dimensions.Count!=0 || member.Holes2d.Count!=1)throw new Exception("Unexpected profile geometry/dimensions");
                    double u,v;member.Holes2d.Item(1).GetCenterPoint(out u,out v);
                    double x,y,z;member.Convert2DCoordinate(u,v,out x,out y,out z);
                    double radius=metric ? .065 : .04;
                    if(Math.Abs(Math.Sqrt(x*x+y*y)-radius)>1e-9 || Math.Abs(z)>1e-9)throw new Exception("Center moved");
                    var created=(Part.HoleData)model.HoleGeometries.Item(geometryCount+i).HoleData;
                    string expected=metric ? size.Thread.NominalText : size.Screw;
                    if(created.ThreadDescription!=expected)throw new Exception("Thread identity changed");
                    drill=created.ThreadTapDrillDiameter;
                }
                // The scratch cylinder contains each entire drill + point, so analytical
                // volume proves all six holes were cut, not just six saved sketch positions.
                double r=drill/2;
                double expectedVolume=6*Math.PI*r*r*(size.Depth.Value*.0254+r/Math.Tan(Math.PI/3)/3);
                double removed=beforeVolume-((Geometry.Body)model.Body).Volume;
                if(Math.Abs(removed-expectedVolume)>expectedVolume*1e-6)throw new Exception("Six-hole volume mismatch");
                Console.WriteLine("PASS GEOMETRY {0}: six physical holes in ONE {1}; zero dimensions and circular patterns",size.Screw,group.EdgebarName);
            }
            int oldHoles=model.Holes.Count,oldGroups=model.UserDefinedPatterns.Count,oldSets=part.ProfileSets.Count,oldData=part.HoleDataCollection.Count;
            double oldVolume=((Geometry.Body)model.Body).Volume;
            bool rejected=false;
            try{HoleEngine.Create(part,model,plane,new[]{.2,0.0,0.0},ThreadChart.Load(false)[3],false,6);}
            catch(InvalidOperationException){rejected=true;}
            if(!rejected || model.Holes.Count!=oldHoles || model.UserDefinedPatterns.Count!=oldGroups || part.ProfileSets.Count!=oldSets ||
                part.HoleDataCollection.Count!=oldData || Math.Abs(((Geometry.Body)model.Body).Volume-oldVolume)>1e-12)
                throw new Exception("Failed layout did not cleanly roll back");
            Console.WriteLine("PASS ROLLBACK: off-body layout rejected; existing groups and body preserved");
            CheckFacePlacement(part,model);
            var pattern=model.Patterns.Item(1);
            int seedIndex=model.Holes.Count;
            var seed=model.Holes.Item(seedIndex);
            VerifyReferenceOccurrence(pattern,seed);
            VerifyMachinedRing(model,seed,.41*.0254/2,3);
            MoveOriginalHole(part,seed);
            VerifyReferenceOccurrence(pattern,seed);
            VerifyMachinedRing(model,seed,.41*.0254/2,3);
            VerifyPatternCenter(pattern);
            // A full circle fits the requested count around one complete turn.
            const int editedCount=4;
            pattern.Profile.CircularPatterns2d.Item(1).Count=editedCount;
            part.Recompute();
            VerifyPatternCenter(pattern);
            VerifyReferenceOccurrence(pattern,seed);
            part.SaveAs(scratchPath);
            part.Close(false);
            part=null;
            part=(Part.PartDocument)app.Documents.Open(scratchPath);
            pattern=part.Models.Item(1).Patterns.Item(1);
            VerifyPatternCenter(pattern);
            VerifyReferenceOccurrence(pattern,part.Models.Item(1).Holes.Item(seedIndex));
            var savedPattern=pattern.Profile.CircularPatterns2d.Item(1);
            if(savedPattern.Count!=editedCount)throw new Exception("The full-circle count edit did not persist");
            VerifyMachinedRing(part.Models.Item(1),part.Models.Item(1).Holes.Item(seedIndex),.41*.0254/2,editedCount);
            Console.WriteLine("PASS FULL CIRCLE: count edit redistributes holes evenly through 360 degrees and preserves axis and seed links after save/reopen");
            CheckButtonPatterns(part,part.Models.Item(1));
            CheckSimpleHole(part,part.Models.Item(1));
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally
        {
            if(part!=null)part.Close(false);
            if(owned!=null && owned.Documents.Count==0)owned.Quit();
            if(File.Exists(scratchPath))File.Delete(scratchPath);
        }
    }
}
