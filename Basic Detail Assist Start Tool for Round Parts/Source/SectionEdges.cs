using System;
using System.Collections.Generic;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  // Used only on the starter's newly created, centered axial revolved section.
  // A native Hide Edges override preserves the derived geometry and its links.
  public static List<string> HideRevolvedSectionSeam(object view,double centerY){
   var hidden=new List<string>();
   if(!Convert.ToBoolean(N.Get(view,"RevolvedSection")))return hidden;
   var edges=N.Get(view,"DVLines2d");
   for(int i=1;i<=N.Count(edges);i++){
    var edge=N.Item(edges,i);
    // Model edges, silhouettes, threads and annotation centerlines are untouched.
    if(Convert.ToInt32(N.Get(edge,"EdgeType"))!=3)continue;
    var start=N.Point(edge,"GetStartPoint");var end=N.Point(edge,"GetEndPoint");
    if(Math.Abs(start[1]-centerY)>1e-8||Math.Abs(end[1]-centerY)>1e-8||Math.Abs(start[0]-end[0])<1e-8)continue;
    N.Set(edge,"ShowHideEdgeOverride",2);
    if(Convert.ToInt32(N.Get(edge,"ShowHideEdgeOverride"))!=2)throw new Exception("Revolved section seam could not be hidden.");
    hidden.Add(N.Name(edge));
   }
   return hidden;
  }
 }
}
