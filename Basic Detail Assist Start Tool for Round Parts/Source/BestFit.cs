using System;
using System.Linq;
using System.Collections.Generic;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  static double[] Union(IEnumerable<double[]> ranges){var r=ranges.ToArray();return new[]{r.Min(x=>x[0]),r.Min(x=>x[1]),r.Max(x=>x[2]),r.Max(x=>x[3])};}
  List<object> Items(object collection){var list=new List<object>();for(int i=1;i<=N.Count(collection);i++)list.Add(N.Item(collection,i));return list;}
  double[] AnnotationRange(bool faceGroup){
   var ranges=new List<double[]>{N.Range(faceGroup?face:section)};
   foreach(var d in Items(N.Get(sheet,"Dimensions")))if((Convert.ToInt32(N.Get(d,"DimensionType"))==4)==faceGroup)ranges.Add(N.Range(d));
   if(faceGroup){
    foreach(string c in new[]{"Balloons","CenterMarks","BoltHoleCircles"})foreach(var o in Items(N.Get(sheet,c)))if(!parkedBalloons.Contains(N.Name(o)))ranges.Add(N.Range(o));
    foreach(var o in Items(N.Get(face,"CuttingPlanes"))){var cut=Union(Items(N.Get(N.Get(o,"Profile"),"Lines2d")).Select(N.Range));ranges.Add(new[]{cut[0]-.003,cut[1]-.005,cut[2]+.024,cut[3]+.005});}
    // Blank callouts still reserve room for the user's future text.
    foreach(var g in report.Groups){var b=Find(N.Get(sheet,"Balloons"),Convert.ToString(N.Get(g,"Callout")));var p=N.KP(b,1);bool left=Convert.ToString(N.Get(g,"Side"))=="Left";ranges.Add(new[]{p[0]-(left?.035:0),p[1]-.008,p[0]+(left?0:.035),p[1]+.004});}
   }else foreach(var o in Items(N.Get(sheet,"CenterLines")))ranges.Add(N.Range(o));
   return Union(ranges);
  }
  void SpaceNewCallouts(){
   var fb=Bounds(face);
   foreach(bool left in new[]{true,false}){
    var groups=report.Groups.Where(g=>(Convert.ToString(N.Get(g,"Side"))=="Left")==left).OrderByDescending(g=>N.KP(Find(N.Get(sheet,"Balloons"),Convert.ToString(N.Get(g,"Callout"))),1)[1]).ToList();
    double band=Math.Max(fb[3]-fb[1]+.030,Math.Max(0,groups.Count-1)*.030);double next=(fb[1]+fb[3])/2+band/2;double step=groups.Count>1?band/(groups.Count-1):0;
    foreach(var g in groups){var b=Find(N.Get(sheet,"Balloons"),Convert.ToString(N.Get(g,"Callout")));double x=left?fb[0]-.025:fb[2]+.025,y=groups.Count==1?(fb[1]+fb[3])/2:next;next-=step;
     N.Call(b,"SetKeyPoint",1,x,y,0.0);N.Set(b,"CalloutHorizontalAlignment",left?2:0);N.Set(b,"CalloutLeaderTextConnectionPoint",left?4:0);N.Set(b,"CalloutBalloonBreaklineDirection",left?2:0);
    }
   }
  }
  static bool Inside(double[] r,double x0,double y0,double x1,double y1){return r[0]>=x0-1e-6&&r[1]>=y0-1e-6&&r[2]<=x1+1e-6&&r[3]<=y1+1e-6;}
  bool CheckFit(){
   var sr=AnnotationRange(false);var fr=AnnotationRange(true);var ir=N.Range(iso);
   var setup=N.Get(sheet,"SheetSetup");double w=Convert.ToDouble(N.Get(setup,"SheetWidth")),h=Convert.ToDouble(N.Get(setup,"SheetHeight"));
   bool fits=Inside(sr,.020,.090,w-.020,h-.025)&&Inside(fr,.020,.090,w-.020,ir[1]-.014)&&sr[2]+.016<=fr[0]+Eps;
   report.BestFit=new{FitsInside=fits,Section=sr,Face=fr,Iso=ir};
   return fits;
  }
 }
}
