using System;
using System.Linq;
using System.Collections.Generic;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  sealed class AxialSurface {public double Radius,Start,End;public bool Inside;public string Key;public List<Cylinder> Members=new List<Cylinder>();}
  readonly Dictionary<Cylinder,object> cylinderFaces=new Dictionary<Cylinder,object>();
  readonly Dictionary<Tuple<Line,Cylinder>,bool[]> surfaceProof=new Dictionary<Tuple<Line,Cylinder>,bool[]>();
  List<AxialSurface> SurfaceComponents(){
   var pieces=new List<AxialSurface>();
   foreach(var c in cylinders.Where(c=>Axial(c,face)&&Near(ModelPoint(face,c.Base),new[]{mainCircle.X,mainCircle.Y}))){
    int k=Array.IndexOf(c.Axis,c.Axis.OrderByDescending(Math.Abs).First());var p=(double[])c.Base.Clone();var q=(double[])c.Base.Clone();p[k]=c.Min[k];q[k]=c.Max[k];double a=ModelPoint(section,p)[0],b=ModelPoint(section,q)[0];
    var piece=new AxialSurface{Radius=c.R,Inside=c.Inside,Start=Math.Min(a,b),End=Math.Max(a,b)};piece.Members.Add(c);pieces.Add(piece);
   }
   var merged=new List<AxialSurface>();
   foreach(var g in pieces.GroupBy(p=>Math.Round(p.Radius/1e-9)+":"+p.Inside)){
    AxialSurface current=null;int index=0;
    foreach(var p in g.OrderBy(p=>p.Start)){if(current==null||p.Start>current.End+1e-8){current=new AxialSurface{Radius=p.Radius,Inside=p.Inside,Start=p.Start,End=p.End,Key=g.Key+":"+(index++)};merged.Add(current);}else current.End=Math.Max(current.End,p.End);current.Members.AddRange(p.Members);}
   }
   return merged;
  }
  AxialSurface ComponentFor(Line line,double radius,List<AxialSurface> components){
   return components.Where(c=>Math.Abs(c.Radius-radius)<1e-8).FirstOrDefault(c=>LineOnComponent(line,c));
  }
  bool LineOnComponent(Line line,AxialSurface component){
   // Matching a radius elsewhere on the part is insufficient. The entire edge
   // must be within this cylinder's axial span, with real trimmed-face evidence.
   if(line.MinX<component.Start-Eps||line.MaxX>component.End+Eps)return false;
   var proven=new bool[3];
   foreach(var cylinder in component.Members){var proof=ProveSurfaceSamples(line,cylinder);for(int i=0;i<3;i++)proven[i]|=proof[i];if(proven.All(x=>x))return true;}
   return false;
  }
  bool[] ProveSurfaceSamples(Line line,Cylinder cylinder){
   var key=Tuple.Create(line,cylinder);bool[] saved;if(surfaceProof.TryGetValue(key,out saved))return saved;
   // Native view projection is orthographic. Reconstruct points in the axial
   // cutting plane through the cylinder axis; no drawing view is rotated.
   var zero=ModelPoint(section,new double[3]);var basePoint=ModelPoint(section,cylinder.Base);
   var basis=new[]{ModelPoint(section,new[]{1.0,0.0,0.0}),ModelPoint(section,new[]{0.0,1.0,0.0}),ModelPoint(section,new[]{0.0,0.0,1.0})};
   var points=new double[9];var fractions=new[]{.2,.5,.8};
   for(int i=0;i<3;i++){double x=line.MinX+(line.MaxX-line.MinX)*fractions[i],y=line.MidY;for(int k=0;k<3;k++)points[i*3+k]=cylinder.Base[k]+(basis[k][0]-zero[0])*(x-basePoint[0])+(basis[k][1]-zero[1])*(y-basePoint[1]);}
   var f=cylinderFaces[cylinder];
   try{
    // Solid Edge requires allocated double guesses and a Boolean output array.
    var parameters=N.Out(f,"GetParamAtPoint",new object[]{3,points,new double[6],new[]{1e-6,1e-6,1e-6},new double[6],new int[3]},1,2,3,4,5);
    var uv=((Array)parameters[4]).Cast<object>().Select(Convert.ToDouble).ToArray();
    var flags=((Array)parameters[5]).Cast<object>().Select(Convert.ToInt32).ToArray();
    var actual=N.Out(f,"GetPointAtParam",new object[]{3,uv,new double[9]},1,2);
    var actualPoints=((Array)actual[2]).Cast<object>().Select(Convert.ToDouble).ToArray();
    var result=new bool[3];
    // A cylinder seam can be a trimmed boundary. Tiny angular samples on either
    // side accept a true seam, without moving the measured edge or axial station.
    foreach(double angularOffset in new[]{0.0,-1e-6,1e-6}){
     var test=(double[])uv.Clone();for(int i=0;i<3;i++)test[2*i]+=angularOffset;
     var membership=N.Out(f,"GetParamOnFace",new object[]{3,test,new bool[3]},1,2);
     var onFace=((Array)membership[2]).Cast<object>().Select(Convert.ToBoolean).ToArray();
     for(int i=0;i<3;i++){
      double distance=0;for(int k=0;k<3;k++){double delta=points[3*i+k]-actualPoints[3*i+k];distance+=delta*delta;}
      result[i]|=flags[i]==0&&distance<1e-14&&onFace[i];
     }
     if(result.All(x=>x))break;
    }
    surfaceProof[key]=result;return result;
   }catch(Exception e){throw new Exception("Could not verify cylindrical face "+cylinder.FaceID+": "+N.Error(e));}
  }
  void PreferOverallOdLeft(List<AxialSurface> components){
   double outer=components.Where(c=>!c.Inside).Select(c=>c.Radius).DefaultIfEmpty(-1).Max();
   foreach(var land in lands.Where(l=>Math.Abs(l.Radius-outer)<1e-8))land.Right=false;
  }
 }
}
