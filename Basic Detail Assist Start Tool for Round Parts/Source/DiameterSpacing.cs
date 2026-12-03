using System;
using System.Linq;
using System.Collections.Generic;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  sealed class DimFootprint {public object Dim;public double[] Text;public List<double[]> Lines;}

  // These are paper-space clearance envelopes, not substituted dimension text.
  // Use every native text run (symbol, metric, brackets and inch value). A
  // conservative glyph advance leaves room for the installed template fonts.
  static DimFootprint Footprint(object d){
   var data=N.Call(d,"GetDisplayData");double h=Convert.ToDouble(N.Get(N.Get(d,"Style"),"Height"))*Convert.ToDouble(N.Get(d,"TextScale"));
   var boxes=new List<double[]>();var segments=new List<double[]>();
   for(int i=0;i<Convert.ToInt32(N.Call(data,"GetTextCount"));i++){
    var a=N.Out(data,"GetTextAtIndex",new object[]{i,"",0.0,0.0,0.0,0.0,0.0,0.0,0.0,0.0,0.0},1,2,3,4,5,6,7,8,9,10);
    string text=Convert.ToString(a[1]);if(String.IsNullOrWhiteSpace(text))continue;
    if(Math.Abs(Convert.ToDouble(a[5])-1)>1e-6||Math.Abs(Convert.ToDouble(a[6]))>1e-6)throw new Exception("Diameter text orientation is not supported by the spacing pass.");
    double x=Convert.ToDouble(a[2]),y=Convert.ToDouble(a[3]);boxes.Add(new[]{x,y-h*1.25,x+Math.Max(1,text.Length)*h*.9,y+h*.2});
   }
   if(boxes.Count==0)throw new Exception("Cannot verify diameter text clearance: native text is unavailable.");
   for(int i=0;i<Convert.ToInt32(N.Call(data,"GetLineCount"));i++){
    var a=N.Out(data,"GetLineAtIndex",new object[]{i,0.0,0.0,0.0,0.0,0.0,0.0},1,2,3,4,5,6);
    segments.Add(new[]{Convert.ToDouble(a[1]),Convert.ToDouble(a[2]),Convert.ToDouble(a[4]),Convert.ToDouble(a[5])});
   }
   return new DimFootprint{Dim=d,Text=Union(boxes),Lines=segments};
  }
  static bool TextOverlaps(double[] a,double[] b,double gap){return a[0]<b[2]+gap&&a[2]>b[0]-gap&&a[1]<b[3]+gap&&a[3]>b[1]-gap;}
  static bool LineHits(double[] line,double[] box,double gap){
   // Slab clipping tests a finite line segment, including sloping leaders.
   double lo=0,hi=1;for(int axis=0;axis<2;axis++){
    double start=line[axis],delta=line[axis+2]-start,min=box[axis]-gap,max=box[axis+2]+gap;
    if(Math.Abs(delta)<1e-12){if(start<min||start>max)return false;}
    else{double a=(min-start)/delta,b=(max-start)/delta;if(a>b){double swap=a;a=b;b=swap;}lo=Math.Max(lo,a);hi=Math.Min(hi,b);if(lo>hi)return false;}
   }return true;
  }
  static bool ClearOf(DimFootprint a,DimFootprint b){return !TextOverlaps(a.Text,b.Text,.0015)&&!a.Lines.Any(l=>LineHits(l,b.Text,.0012))&&!b.Lines.Any(l=>LineHits(l,a.Text,.0012));}

  void StaggerDiameters(double[] bounds,List<object> dims){
   double centerX=(bounds[0]+bounds[2])/2;var all=new List<DimFootprint>();var rows=new List<object>();
   foreach(bool right in new[]{false,true}){
    var group=dims.Where(d=>Convert.ToInt32(N.Get(d,"DimensionType"))==9&&(N.KP(d,4)[0]>centerX)==right).OrderBy(d=>Convert.ToDouble(N.Get(d,"Value"))).ThenBy(d=>Math.Abs(N.KP(d,4)[0]-centerX)).ToList();
    var placed=new List<DimFootprint>();double edge=right?bounds[2]:bounds[0],lane=edge;int index=0;
    double largestSpan=group.Select(d=>Convert.ToDouble(N.Get(d,"Value"))*report.MainScale).DefaultIfEmpty(0).Max();
    foreach(var d in group){
     double value=Convert.ToDouble(N.Get(d,"Value")),span=value*report.MainScale;bool small=span<.025;
     N.Set(d,"BreakPosition",2);N.Set(d,"BreakDistance",.5);N.Call(d,"SetTextOffsets",0.0,0.0);
     var initial=Footprint(d);double x=N.KP(d,4)[0],half=Math.Max(x-initial.Text[0],initial.Text[2]-x);
     double previousHalf=placed.Count==0?0:Math.Max(lane-placed.Last().Text[0],placed.Last().Text[2]-lane);
     // Alternating rows can overlap horizontally, but a neighboring dimension
     // line must still stay outside the complete value envelope.
     // Outside-arrow dimensions shift their landing slightly when Solid Edge
     // regenerates after a view move/save. Reserve extra clearance beside
     // those values; ordinary in-line values keep the tighter lane spacing.
     bool previousPulled=placed.Count>0&&Convert.ToInt32(N.Get(placed.Last().Dim,"BreakPosition"))!=2;
     double step=placed.Count==0?half+.008:Math.Max(half,previousHalf)+(small||previousPulled?.007:.0025);
     double baseLane=lane+(right?1:-1)*step;bool accepted=false;DimFootprint chosen=null;
     double top=N.KP(d,0)[1],bottom=N.KP(d,3)[1],mid=(top+bottom)/2;
     double rowPitch=Math.Max(.012,initial.Text[3]-initial.Text[1]+.003);
     for(int wider=0;wider<=14&&!accepted;wider++){
      lane=baseLane+(right?1:-1)*wider*.002;Place(d,lane,null);
      var offsets=new List<double>{(index%2==0?1:-1)*rowPitch/2,-(index%2==0?1:-1)*rowPitch/2,0};
      for(int k=2;k<=12;k++){offsets.Add(k*rowPitch/2);offsets.Add(-k*rowPitch/2);}
      foreach(double offset in offsets){
       // Pulled-out small values must clear the largest upcoming projection
       // line, not merely the small feature's own arrow. Otherwise a later
       // larger diameter can draw its witness directly through this value.
       if(small){N.Set(d,"BreakPosition",3);N.Set(d,"BreakDistance",(largestSpan-span)/2+.014+Math.Abs(offset));N.Set(d,"LeaderDistance",.002);}
       else {double target=mid+offset;if(target>Math.Max(top,bottom)-.010||target<Math.Min(top,bottom)+.010)continue;N.Set(d,"BreakPosition",2);N.Set(d,"BreakDistance",(top-target)/(top-bottom));}
       N.Call(d,"SetTextOffsets",0.0,0.0);var candidate=Footprint(d);
       if(placed.All(p=>ClearOf(candidate,p))){accepted=true;chosen=candidate;break;}
      }
     }
     if(!accepted)throw new Exception("Could not find clear native diameter spacing for "+N.Name(d)+". No drawing was reported complete.");
     placed.Add(chosen);all.Add(chosen);rows.Add(new{Name=N.Name(d),Side=right?"Right":"Left",Lane=lane,TextBounds=chosen.Text,BreakPosition=N.Get(d,"BreakPosition"),BreakDistance=N.Get(d,"BreakDistance"),OutsideArrows=N.Get(d,"TerminatorPosition")});index++;
    }
   }
   // Include opposite-side annotations, since short parts can put them close.
   for(int i=0;i<all.Count;i++)for(int j=i+1;j<all.Count;j++)if(!ClearOf(all[i],all[j]))throw new Exception("Diameter clearance verification failed.");
   report.DiameterSpacing=new{NativeBreaks=true,FreeTextOffsets=false,CollisionPairs=0,Count=all.Count,Placements=rows};
  }
  void VerifyFinalDiameterSpacing(IEnumerable<object> created){
   var footprints=created.Where(d=>Convert.ToInt32(N.Get(d,"DimensionType"))==9).Select(Footprint).ToList();
   for(int i=0;i<footprints.Count;i++)for(int j=i+1;j<footprints.Count;j++)if(!ClearOf(footprints[i],footprints[j]))throw new Exception("Final diameter spacing needs review: "+N.Name(footprints[i].Dim)+" / "+N.Name(footprints[j].Dim));
   report.DiameterSpacing=new{NativeBreaks=true,FreeTextOffsets=false,FinalPositionsChecked=true,CollisionPairs=0,Count=footprints.Count,Placements=footprints.Select(f=>new{Name=N.Name(f.Dim),TextBounds=f.Text,BreakPosition=N.Get(f.Dim,"BreakPosition"),BreakDistance=N.Get(f.Dim,"BreakDistance")}).ToArray()};
  }
 }
}
