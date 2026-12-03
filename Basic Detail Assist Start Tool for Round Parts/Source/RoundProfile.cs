using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace BasicDetailAssist {
 public sealed class RoundProfileState {
  public bool Found,Displayed,Skipped,Editing;
  public string Message;
  public List<string> Features=new List<string>(),Members=new List<string>(),Bodies=new List<string>();
 }
 public sealed partial class Engine {
  object modelLink;
  HashSet<string> referenceEdges=new HashSet<string>();
  RoundProfileState roundProfile=new RoundProfileState();
  // Match the complete feature name, case-insensitively, including native body prefixes.
  public static bool IsRoundProfileName(string value){return Regex.IsMatch(value??"",@"(?:^|\.)\s*round\s+profile\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);}
  static IEnumerable<object> Members(object collection){for(int i=1;i<=N.Count(collection);i++){var member=N.Item(collection,i);yield return member;foreach(var child in Members(N.Get(member,"ModelMembers")))yield return child;}}
  public static RoundProfileState ShowRoundProfile(object model,object view){
   var state=new RoundProfileState();
   var curves=N.Get(N.Get(model,"Constructions"),"IntersectionCurves");
   for(int i=1;i<=N.Count(curves);i++){var curve=N.Item(curves,i);if(IsRoundProfileName(N.Name(curve))&&!Convert.ToBoolean(N.Get(curve,"Suppress")))state.Features.Add(N.Name(curve));}
   state.Found=state.Features.Count>0;
   if(!state.Found){state.Message="No active intersection curve named ROUND PROFILE was found. Add it now, or choose Not needed for this part.";return state;}
   // Drawing member labels may retain the old feature name after a rename.
   // Match the construction body belonging to the CURRENT intersection feature.
   var constructions=N.Get(model,"Constructions");
   for(int i=1;i<=N.Count(constructions);i++){
    var body=N.Item(constructions,i);var features=N.Get(body,"Features");
    for(int k=1;k<=N.Count(features);k++)if(state.Features.Contains(N.Name(N.Item(features,k)))){state.Bodies.Add(Convert.ToString(N.Get(body,"BodyName")));break;}
   }
   var matches=Members(N.Get(view,"ModelMembers")).Where(m=>{string name=Convert.ToString(N.Get(m,"ComponentName"));return state.Bodies.Any(b=>name.StartsWith(b+".",StringComparison.OrdinalIgnoreCase));}).ToList();
   foreach(var member in matches){
    N.Set(member,"DisplayType",0);N.Set(member,"DisplayPart",true);N.Set(member,"DisplaySection",false);
    N.Set(member,"DeriveDisplayAsReferenceFromAsm",false);N.Set(member,"DisplayAsReference",true);
    N.Set(member,"VisibleEdgeStyleName","Phantom");N.Set(member,"ShowHiddenEdges",false);N.Set(member,"ShowTangentEdges",false);N.Set(member,"ShowEdgesHiddenByOtherParts",false);
    state.Members.Add(Convert.ToString(N.Get(member,"ComponentName")));
   }
   N.Call(view,"ForceUpdate");
   var shown=Members(N.Get(view,"ModelMembers")).Where(m=>state.Members.Contains(Convert.ToString(N.Get(m,"ComponentName")))).ToList();
   state.Displayed=shown.Count>0&&shown.All(m=>Convert.ToBoolean(N.Get(m,"DisplayPart"))&&!Convert.ToBoolean(N.Get(m,"DisplaySection"))&&Convert.ToBoolean(N.Get(m,"DisplayAsReference"))&&Convert.ToString(N.Get(m,"VisibleEdgeStyleName")).Equals("Phantom",StringComparison.OrdinalIgnoreCase));
   state.Message=state.Displayed?"ROUND PROFILE is shown in Section A-A as reference geometry with Phantom lines.":"ROUND PROFILE exists, but its section display could not be verified. Refresh after checking the feature in Solid Edge.";
   return state;
  }
  void RefreshGeometry(bool updateViews){
   pointCache.Clear();surfaceProof.Clear();cylinderFaces.Clear();cylinders.Clear();
   ReadCylinders(N.Get(modelLink,"ModelDocument"));
   if(updateViews){N.Call(face,"ForceUpdate");N.Call(section,"ForceUpdate");N.Call(iso,"ForceUpdate");}
   circles=ReadCircles(face);mainCircle=circles.OrderByDescending(c=>c.R).FirstOrDefault(c=>circles.Count(a=>Math.Abs(a.X-c.X)<Eps&&Math.Abs(a.Y-c.Y)<Eps)>=2);
   if(mainCircle==null)throw new Exception("The updated model no longer has an identifiable round-part axis.");
   referenceEdges=ReferenceEdges(section);
   lines=ReadLines(section);var b=BoundsNative(lines);axisY=(b[1]+b[3])/2;
   var main=cylinders.Where(c=>Axial(c,face)&&Near(ModelPoint(face,c.Base),new[]{mainCircle.X,mainCircle.Y})).OrderByDescending(c=>c.R).FirstOrDefault();
   if(main!=null)axisY=ModelPoint(section,main.Base)[1];FindHoles();FindLandsAndStations();
  }
  static bool IsConstructionMember(object member){
   var type=(SolidEdge.Draft.Interop.ModelMemberComponentTypeConstants)Convert.ToInt32(N.Get(member,"ComponentType"));
   return Convert.ToBoolean(N.Get(member,"DisplayAsReference"))
    || type==SolidEdge.Draft.Interop.ModelMemberComponentTypeConstants.seCoordinateSystemMemberType
    || type==SolidEdge.Draft.Interop.ModelMemberComponentTypeConstants.seConstructionMemberType
    || type==SolidEdge.Draft.Interop.ModelMemberComponentTypeConstants.seReferencePlaneMemberType
    || type==SolidEdge.Draft.Interop.ModelMemberComponentTypeConstants.seSketchMemberType;
  }
  public static HashSet<string> ReferenceEdges(object view){
   var names=new HashSet<string>();
   foreach(var member in Members(N.Get(view,"ModelMembers")).Where(IsConstructionMember))
    foreach(string kind in new[]{"DVLines2d","DVCircles2d","DVArcs2d","DVEllipses2d","DVEllipticalArcs2d","DVBSplineCurves2d"}){
     var edges=N.Get(member,kind);for(int i=1;i<=N.Count(edges);i++)names.Add(N.Name(N.Item(edges,i)));
    }
   return names;
  }
  void RefreshRoundProfile(){
   // Only runs before review or after an explicit Refresh/Resume action. No
   // polling or CAD calls occur while the user is editing the model.
   N.Call(modelLink,"ForceUpdateViews");roundProfile=ShowRoundProfile(N.Get(modelLink,"ModelDocument"),section);
   EnsureCuttingPlaneExtent();RefreshGeometry(true);report.RoundProfile=roundProfile;
  }
 }
}
