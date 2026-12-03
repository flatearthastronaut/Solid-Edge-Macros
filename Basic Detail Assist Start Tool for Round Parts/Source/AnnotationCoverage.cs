using System;
using System.Linq;
using System.Collections.Generic;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  object mainCenterMark;
  double overallHeightValue;
  sealed class EndPoint {public Line Edge;public double X,Y;}

  void OverallHeightDimension(){
   // The section's horizontal axis is the part's axial height. Pick actual
   // model-edge endpoints at both outermost ends, including chamfer endpoints.
   var ends=lines.SelectMany(l=>new[]{new EndPoint{Edge=l,X=l.X1,Y=l.Y1},new EndPoint{Edge=l,X=l.X2,Y=l.Y2}}).ToList();
   if(ends.Count==0)throw new Exception("Cannot link the required overall height: no section-edge endpoints found.");
   double min=ends.Min(e=>e.X),max=ends.Max(e=>e.X);
   var start=ends.Where(e=>Math.Abs(e.X-min)<1e-8).OrderByDescending(e=>e.Y).First();
   var finish=ends.Where(e=>Math.Abs(e.X-max)<1e-8).OrderByDescending(e=>e.Y).First();
   var a=N.Sheet(section,start.X,start.Y);var b=N.Sheet(section,finish.X,finish.Y);var bounds=Bounds(section);var solidBounds=Bounds(section,referenceEdges);
   // Curved-only extremes need a different native attachment. Stop for review
   // instead of silently omitting the required dimension or measuring a shoulder.
   if(max-min<Eps||Math.Abs(a[0]-solidBounds[0])>Eps||Math.Abs(b[0]-solidBounds[2])>Eps)
    throw new Exception("Cannot link the full overall height to section-edge endpoints. Review the part's end geometry.");
   var d=N.Call(N.Get(sheet,"Dimensions"),"AddDistanceBetweenObjects",N.Ref(start.Edge.Obj),a[0],a[1],0.0,true,N.Ref(finish.Edge.Obj),b[0],b[1],0.0,true);
   Style(d,true);N.Set(d,"MeasurementAxisEx",1);N.Set(d,"MeasurementAxisDirection",false);N.Set(d,"BreakPosition",2);N.Set(d,"BreakDistance",.5);
   N.Set(d,"TerminatorPosition",(max-min)*report.MainScale<.025);Place(d,null,bounds[3]+.014);
   if((max-min)*report.MainScale<.025){int key=Convert.ToInt32(N.Get(d,"KeyPointCount"))-1;N.Call(d,"SetKeyPoint",key,a[0]-.025,bounds[3]+.014,0.0);}
   overallHeightValue=max-min;CheckDim(d,overallHeightValue,1);
   RememberDimension(d,overallHeightValue,false,start.Edge.Obj,finish.Edge.Obj);
   report.OverallHeight=new{Name=N.Name(d),ValueMetres=overallHeightValue,Inches=overallHeightValue/.0254,StartEdge=N.Name(start.Edge.Obj),EndEdge=N.Name(finish.Edge.Obj),StartX=start.X,EndX=finish.X};
  }

  void AuditStarterCoverage(){
   var groups=report.Groups;
   // Review can add native dimensions, notes and center marks. Audit only
   // the starter's own leaders and anchors, leaving the user's work alone.
   var notes=Items(N.Get(sheet,"Balloons"));
   if(groups.Count!=families.Count||groups.Select(g=>Convert.ToString(N.Get(g,"Callout"))).Distinct().Count()!=families.Count||groups.Select(g=>Convert.ToString(N.Get(g,"Anchor"))).Distinct().Count()!=families.Count)
    throw new Exception("Expected one attached blank leader per recognized hole group.");
   foreach(var g in groups){
    var members=(string[])N.Get(g,"Members");if(members.Distinct().Count()!=members.Length||!members.Contains(Convert.ToString(N.Get(g,"Anchor"))))throw new Exception("Hole-group callout does not identify a unique member.");
    var note=notes.Single(b=>N.Name(b)==Convert.ToString(N.Get(g,"Callout")));
    if(!Convert.ToBoolean(N.Get(note,"Leader"))||!Convert.ToBoolean(N.Get(note,"BreakLine"))||!Convert.ToBoolean(N.Get(note,"IsTerminatorAttachedToEntity"))||!String.IsNullOrWhiteSpace(Convert.ToString(N.Get(note,"BalloonText"))))throw new Exception("Hole-group blank leader audit failed.");
   }
  }
 }
}
