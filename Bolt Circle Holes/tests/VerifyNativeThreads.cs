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
    static Geometry.Face EndFace(Part.Model model, bool upper, out double z)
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

    [STAThread] static int Main()
    {
        Part.PartDocument part=null;
        string scratchPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pattern-center-"+Guid.NewGuid().ToString("N")+".par");
        try
        {
            var app=(SE.Application)Marshal.GetActiveObject("SolidEdge.Application");
            part=(Part.PartDocument)app.Documents.Add("SolidEdge.PartDocument");
            part.ModelingMode=Part.ModelingModeConstants.seModelingModeOrdered;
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
            VerifyPatternCenter(pattern);
            // Exercise a real change to the pattern sketch before persisting it.
            const double testSpacing=Math.PI*.6;
            pattern.Profile.CircularPatterns2d.Item(1).AngularSpacing=testSpacing;
            part.Recompute();
            VerifyPatternCenter(pattern);
            part.SaveAs(scratchPath);
            part.Close(false);
            part=null;
            part=(Part.PartDocument)app.Documents.Open(scratchPath);
            pattern=part.Models.Item(1).Patterns.Item(1);
            VerifyPatternCenter(pattern);
            if(Math.Abs(pattern.Profile.CircularPatterns2d.Item(1).AngularSpacing-testSpacing)>1e-9)
                throw new Exception("The pattern spacing edit did not persist");
            Console.WriteLine("PASS PATTERN: center constrained to both base-plane projections before and after editing, recomputing, saving and reopening");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally
        {
            if(part!=null)part.Close(false);
            if(File.Exists(scratchPath))File.Delete(scratchPath);
        }
    }
}
