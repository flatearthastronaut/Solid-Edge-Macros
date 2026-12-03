using System;
using System.Linq;
using System.Collections.Generic;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  object cuttingPlane;
  Land physicalAxisLand;
  void EnsureCuttingPlaneExtent(){
   double radius=mainCircle.R;
   foreach(var cylinder in cylinders.Where(c=>Axial(c,face)&&Near(ModelPoint(face,c.Base),new[]{mainCircle.X,mainCircle.Y})))radius=Math.Max(radius,cylinder.R);
   // Read the MODEL curve, not its already-clipped drawing projection. The
   // eight range corners provide a conservative radial envelope for any plane.
   if(roundProfile.Found){var curves=N.Get(N.Get(N.Get(modelLink,"ModelDocument"),"Constructions"),"IntersectionCurves");
    for(int i=1;i<=N.Count(curves);i++){var curve=N.Item(curves,i);if(!roundProfile.Features.Contains(N.Name(curve)))continue;
     var r=N.Out(curve,"Range",new object[]{0.0,0.0,0.0,0.0,0.0,0.0},0,1,2,3,4,5).Select(Convert.ToDouble).ToArray();
     for(int mask=0;mask<8;mask++){var p=ModelPoint(face,new[]{r[(mask&1)==0?0:3],r[(mask&2)==0?1:4],r[(mask&4)==0?2:5]});double dx=p[0]-mainCircle.X,dy=p[1]-mainCircle.Y;radius=Math.Max(radius,Math.Sqrt(dx*dx+dy*dy));}
    }
   }
   double scale=Convert.ToDouble(N.Get(face,"ScaleFactor")),target=radius*scale+.012;
   var profile=N.Get(cuttingPlane,"Profile");var edges=N.Get(profile,"Lines2d");
   if(N.Count(edges)!=2)throw new Exception("The starter cutting plane was changed. Keep its two connected vertical segments while using automatic extent sizing.");
   var upper=N.Item(edges,1);var lower=N.Item(edges,2);var a=N.Point(upper,"GetStartPoint");var center=N.Point(upper,"GetEndPoint");var joint=N.Point(lower,"GetStartPoint");var end=N.Point(lower,"GetEndPoint");
   if(Math.Abs(a[0]-center[0])>Eps||Math.Abs(end[0]-center[0])>Eps||!Near(center,joint)||a[1]<=center[1]||end[1]>=center[1])throw new Exception("Automatic extent sizing requires the starter's connected vertical cutting plane. The edited profile was preserved.");
   if(a[1]-center[1]<target-Eps||center[1]-end[1]<target-Eps){
    N.Call(profile,"BeginEdit");try{
     // Length's setter does not drive this constrained sketch. Moving its free
     // endpoint solves the existing Equal relation and moves the other end.
     N.Call(upper,"SetStartPoint",center[0],center[1]+target);
     if(Convert.ToInt32(N.Call(profile,"Validate"))!=0)throw new Exception("Extended cutting plane is invalid.");
    }finally{N.Call(profile,"EndEdit");}
    N.Call(section,"ForceUpdate");
   }
   a=N.Point(upper,"GetStartPoint");end=N.Point(lower,"GetEndPoint");double top=a[1]-center[1],bottom=center[1]-end[1];
   if(top<target-Eps||bottom<target-Eps||Math.Abs(top-bottom)>Eps)throw new Exception("Cutting-plane extent or equal-length verification failed.");
   report.CuttingPlaneExtent=new{ModelRadius=radius,ModelDiameter=2*radius,Scale=scale,UpperHalfLength=top,LowerHalfLength=bottom,Clearance=Math.Min(top,bottom)-radius*scale,IncludesRoundProfile=roundProfile.Found,EqualLengths=true};
  }
  List<Line> RoundProfileLines(){
   var result=new List<Line>();var known=new HashSet<string>();
   foreach(var member in Members(N.Get(section,"ModelMembers")).Where(m=>roundProfile.Members.Contains(Convert.ToString(N.Get(m,"ComponentName"))))){
    var edges=N.Get(member,"DVLines2d");for(int i=1;i<=N.Count(edges);i++){var edge=N.Item(edges,i);if(!known.Add(N.Name(edge)))continue;var a=N.Point(edge,"GetStartPoint");var b=N.Point(edge,"GetEndPoint");result.Add(new Line{Obj=edge,X1=a[0],Y1=a[1],X2=b[0],Y2=b[1]});}
   }
   return result;
  }
  sealed class ProfileLand {public double Radius,Start,End;public Line Top,Bottom;}
  internal static bool CoversPhysicalLand(Land land, double radius, double start, double end, IEnumerable<string> keys){
   if(land.FromRoundProfile || Math.Abs(land.Radius-radius)>=1e-8) return false;
   var edge=land.DimensionEdge ?? land.Top;
   return keys.Contains(land.SurfaceKey) || Math.Min(edge.MaxX,end)-Math.Max(edge.MinX,start)>Eps;
  }
  void AddRoundProfileDiameters(List<AxialSurface> components){
   if(!roundProfile.Displayed)return;
   var profile=RoundProfileLines();var horizontal=profile.Where(l=>Math.Abs(l.Y1-l.Y2)<Eps&&l.Length>.0003).ToList();var candidates=new List<ProfileLand>();
   foreach(var top in horizontal.Where(l=>l.MidY>axisY+Eps)){
    double radius=top.MidY-axisY;
    var bottom=horizontal.Where(l=>Math.Abs((l.MidY+top.MidY)/2-axisY)<Eps&&Math.Min(l.MaxX,top.MaxX)-Math.Max(l.MinX,top.MinX)>.0003).OrderByDescending(l=>Math.Min(l.MaxX,top.MaxX)-Math.Max(l.MinX,top.MinX)).FirstOrDefault();
    if(bottom==null){report.DiameterCandidates.Add(new{Line=N.Name(top.Obj),Radius=radius,Accepted=false,Source="ROUND PROFILE",Reason="No opposite profile trace at this station"});continue;}
    candidates.Add(new ProfileLand{Radius=radius,Start=Math.Max(top.MinX,bottom.MinX),End=Math.Min(top.MaxX,bottom.MaxX),Top=top,Bottom=bottom});
   }
   // Both revolved cut segments can expose the same curve. Merge only touching
   // axial runs at the same radius; separated equal-size features remain separate.
   var merged=new List<ProfileLand>();
   foreach(var candidate in candidates.OrderBy(c=>c.Radius).ThenBy(c=>c.Start)){
    var same=merged.FirstOrDefault(c=>Math.Abs(c.Radius-candidate.Radius)<1e-8&&candidate.Start<=c.End+Eps&&candidate.End>=c.Start-Eps);
    if(same==null)merged.Add(candidate);else{if(candidate.Top.Length>same.Top.Length){same.Top=candidate.Top;same.Bottom=candidate.Bottom;}same.Start=Math.Min(same.Start,candidate.Start);same.End=Math.Max(same.End,candidate.End);}
   }
   var solidBounds=BoundsNative(lines);double mid=(solidBounds[0]+solidBounds[2])/2;int number=0;
   foreach(var p in merged){
    var matching=components.Where(c=>Math.Abs(c.Radius-p.Radius)<1e-8&&Math.Min(c.End,p.End)-Math.Max(c.Start,p.Start)>Eps).ToList();
    if (lands.Any(land => CoversPhysicalLand(land, p.Radius, p.Start, p.End, matching.Select(c => c.Key))))
     continue;

    // A milled-away side can leave only one measurable physical trace. Use it
    // for the diameter while retaining the symmetric pair for the axis fallback.
    var physical = lines.Where(line => Math.Abs(line.Y1-line.Y2)<Eps
      && Math.Abs(Math.Abs(line.MidY-axisY)-p.Radius)<1e-8
      && Math.Min(line.MaxX,p.End)-Math.Max(line.MinX,p.Start)>Eps)
     .OrderByDescending(line=>line.Length).FirstOrDefault(line=>matching.Any(c=>LineOnComponent(line,c)));
    var landToAdd = new Land {
     SurfaceKey = "round-profile:" + number++, Radius = p.Radius, Top = p.Top, Bottom = p.Bottom,
     DimensionEdge = physical ?? p.Top, FromRoundProfile = physical == null,
     Right = (p.Start+p.End)/2 > mid, Inside = matching.Count>0 && matching.All(c=>c.Inside),
     PhysicalKeys = matching.Select(c=>c.Key).ToArray()
    };
    lands.Add(landToAdd);
    report.DiameterCandidates.Add(new { Radius=p.Radius, Source=physical==null?"ROUND PROFILE":"Physical section edge",
     Edge=N.Name(landToAdd.DimensionEdge.Obj), Accepted=true, RequiresReview=physical==null });
   }
   double outer=lands.Where(l=>!l.Inside).Select(l=>l.Radius).DefaultIfEmpty(-1).Max();foreach(var land in lands.Where(l=>Math.Abs(l.Radius-outer)<1e-8))land.Right=false;
  }
 }
}
