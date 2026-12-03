using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  readonly Dictionary<string,string> holeDefinitionCache=new Dictionary<string,string>();
  static string GroupNumber(double value){return Math.Round(value/1e-6).ToString(CultureInfo.InvariantCulture);}
  static string NativeGroupValue(object value){if(value==null)return "n/a";if(value is double||value is float)return GroupNumber(Convert.ToDouble(value));return Convert.ToString(value,CultureInfo.InvariantCulture);}

  string HoleGroupSignature(List<Cylinder> faces){
   var stages=new List<string>();
   foreach(var c in faces){
    int k=Array.IndexOf(c.Axis,c.Axis.OrderByDescending(Math.Abs).First());
    var feature=N.TryGet(cylinderFaces[c],"Parent",null);var data=feature==null?null:N.TryGet(feature,"HoleData",null);
    if(data!=null){
     // Pattern occurrences retain the seed's HoleData identity even when their
     // cylindrical faces are trimmed/split by different intersecting geometry.
     // Depth, direction and entry station keep opposite-side/different holes apart.
     string featureName=Convert.ToString(N.TryGet(feature,"SystemName",N.Name(feature))),definition;
     if(!holeDefinitionCache.TryGetValue(featureName,out definition)){
      string dataName=Convert.ToString(N.TryGet(data,"SystemName",N.Name(data)));
      if(String.IsNullOrWhiteSpace(dataName))throw new Exception("Native hole definition has no identity.");
      definition="hole:"+dataName+":"+NativeGroupValue(N.TryGet(feature,"ExtentType",null))+":"+NativeGroupValue(N.TryGet(feature,"ExtentSide",null))+":"+NativeGroupValue(N.TryGet(feature,"Depth",null));
      if(!String.IsNullOrWhiteSpace(featureName))holeDefinitionCache[featureName]=definition;
     }
     stages.Add(definition+":radius="+GroupNumber(c.R)+":entry="+GroupNumber(c.Base[k])+":axis="+String.Join(",",c.Axis.Select(GroupNumber)));
    }else{
     // Imported/non-hole features retain the previous exact geometry fallback.
     // Never merge different unknown holes merely because they share a circle.
     stages.Add("geometry:"+GroupNumber(c.R)+":"+GroupNumber(c.Min[k])+":"+GroupNumber(c.Max[k]));
    }
   }
   return String.Join("/",stages.Distinct().OrderBy(x=>x,StringComparer.Ordinal));
  }
 }
}
