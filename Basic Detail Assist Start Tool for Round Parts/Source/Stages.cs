using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using D=SolidEdge.Draft.Interop;
using S=SolidEdge.FrameworkSupport.Interop;
using F=SolidEdge.Framework.Interop;
using Hammill.Automation;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  readonly List<DimensionParents> generated=new List<DimensionParents>();
  bool ownsSavedDraft, generating, replacingApprovedStage;
  string approvedCopy, savedDocumentName;
  sealed class DimensionParents {
   internal string Name;
   internal double Value;
   internal bool Profile;
   internal string[] Edges;
  }

  // Solid Edge's parent-relative key survives fresh COM wrappers on reopen.
  static string EdgeKey(object edge) {
   string key=((D.DVLine2d)edge).get_Key(true);
   if(String.IsNullOrEmpty(key))throw new Exception("Missing projected-edge identity.");
   return key;
  }
  void RememberDimension(object dim,double value,bool profile,params object[] edges) {
   generated.Add(new DimensionParents { Name=N.Name(dim),Value=value,Profile=profile,Edges=edges.Select(EdgeKey).ToArray() });
  }
  void VerifyParents(DimensionParents expected) {
   var dim=(S.Dimension)Find(N.Get(sheet,"Dimensions"),expected.Name);
   bool diameter=expected.Edges.Length==1;
   CheckDim(dim,expected.Value,diameter?9:1);
   var keys=new List<string>();
   int axes=0,count;
   dim.GetRelatedCount(out count);
   for(int i=0;i<count;i++){
    // The interop exposes the VARIANT as out but marshals its previous
    // value on entry. Reset it before each call after releasing the last RCW.
    object related=null;double x=0,y=0,z=0;bool endpoint=false;
    dim.GetRelated(i,out related,out x,out y,out z,out endpoint);
    using(var scope=new ComScope()){
     scope.Own(related);
     var reference=related as F.Reference;
     object target=reference==null?related:scope.Own(reference.Object);
     var edge=target as D.DVLine2d;
     if(edge!=null){
      if(N.Name(scope.Own(edge.DrawingView))!=N.Name(section) || (!diameter&&!endpoint))
       throw new Exception("Unexpected view or extension origin on "+expected.Name);
      keys.Add(EdgeKey(edge));
     } else if(target is S.CenterLine && N.Name(target)==N.Name(axis)) axes++;
    }
   }
   if(count!=2||axes!=(diameter?1:0)||!keys.OrderBy(k=>k).SequenceEqual(expected.Edges.OrderBy(k=>k)))
    throw new Exception("Native dimension parents changed on "+expected.Name);
  }
  void BindBaseOrigin() {
   report.BaseOriginSegments=BaseOriginConstraints.Ensure((D.CuttingPlane)cuttingPlane);
  }
  void VerifyViews() {
   report.RevolvedSection=Convert.ToBoolean(N.Get(section,"RevolvedSection"));
   report.NoViewRotation=new[]{face,section,iso}.All(v=>Math.Abs(Convert.ToDouble(N.Out(v,"GetRotationAngle",new object[]{0.0},0)[0]))<1e-9);
   if(!report.RevolvedSection||!report.NoViewRotation||!Convert.ToBoolean(N.Get(iso,"Shading")))
    throw new Exception("Review the section orientation and shaded ISO.");
   if(BaseOriginConstraints.Ensure((D.CuttingPlane)cuttingPlane,true)!=report.BaseOriginSegments)
    throw new Exception("The cutting plane lost its connection to Base.");
  }

  void SaveCheckpoint() {
   N.Call(doc,"UpdatePropertyTextCacheAndDisplay");
   if(!ownsSavedDraft){
    if(File.Exists(opt.Output))throw new IOException("The destination already exists: "+opt.Output);
    N.Call(doc,"SaveAs",opt.Output);
    savedDocumentName=Convert.ToString(N.Get(doc,"FullName"));
    if(!File.Exists(opt.Output)||String.IsNullOrEmpty(savedDocumentName))throw new IOException("Solid Edge did not create the requested draft.");
    ownsSavedDraft=true;
   }
   if(!String.Equals(Convert.ToString(N.Get(doc,"FullName")),savedDocumentName,StringComparison.OrdinalIgnoreCase))
    throw new IOException("The draft was renamed during review. Your edits remain in Solid Edge.");
   if(generating&&approvedCopy!=null)replacingApprovedStage=true;
   N.Call(doc,"Save");
   report.DrawingSaved=true;
  }

  void ReopenForVerification() {
   string faceName=N.Name(face), sectionName=N.Name(section), isoName=N.Name(iso), axisName=N.Name(axis);
   string sheetName=N.Name(sheet),cutName=N.Name(cuttingPlane);
   var documents=N.Get(app,"Documents");
   N.Call(doc,"Close",false);
   doc=null;
   doc=N.Call(documents,"Open",opt.Output);
   sheet=Find(N.Get(doc,"Sheets"),sheetName);
   N.Call(sheet,"Activate");
   var views=N.Get(sheet,"DrawingViews");
   face=Find(views,faceName);section=Find(views,sectionName);iso=Find(views,isoName);
   cuttingPlane=Find(N.Get(face,"CuttingPlanes"),cutName);
   modelLink=N.Item(N.Get(doc,"ModelLinks"),1);
   if(!String.IsNullOrEmpty(axisName))axis=Find(N.Get(sheet,"CenterLines"),axisName);
   VerifyViews();
   report.DimensionChecks.Clear();
   foreach(var dimension in generated){
    VerifyParents(dimension);
    report.DimensionChecks.Add(new{dimension.Name,Value=dimension.Value,ParentEdgeKeys=dimension.Edges,
     FromRoundProfile=dimension.Profile,InchPrecisionAtCreation=5,VerifiedAfterReopen=true});
   }
  }
  void RestoreCheckpointAfterFailure() {
   if(!ownsSavedDraft){if(doc!=null)N.Call(doc,"Close",false);return;}
   // Only undo automatic changes to the draft we created. A user can make
   // unsaved edits during a review or rename the file in Solid Edge.
   if(!generating)return;
   if(doc!=null){
    if(!String.Equals(Convert.ToString(N.Get(doc,"FullName")),savedDocumentName,StringComparison.OrdinalIgnoreCase))return;
    N.Call(doc,"Close",false);
   }
   if(replacingApprovedStage){
    // A failed native save or reopen must leave the last approved bytes at
    // the original path so relative model links continue to resolve.
    if(File.Exists(opt.Output))File.Replace(approvedCopy,opt.Output,null);
    else File.Move(approvedCopy,opt.Output);
   }
   doc=N.Call(N.Get(app,"Documents"),"Open",opt.Output);
  }

  static readonly string[] StageNames={
   "Drawing views and cutting plane","Centerlines and center marks","Chamfers and radii",
   "Diameter and linear dimensions","Notes and hole callouts"
  };
  string PrepareStage(int number) {
   switch(number){
    case 1:
     BindBaseOrigin();
     return "Check the face view, aligned section, cutting plane and shaded ISO.";
    case 2:
     RefreshGeometry(false);
     Centers();
     report.CenterMarks=N.Count(N.Get(sheet,"CenterMarks"));report.CenterLines=N.Count(N.Get(sheet,"CenterLines"));
     if(mainCenterMark==null||axis==null)throw new Exception("Missing part center mark or section axis.");
     return "Check the part center mark and section centerlines.";
    case 3:
     return "Add or adjust native chamfer and radius dimensions in Solid Edge as needed. Approve this stage when ready, including when none apply.";
    case 4:
     RefreshGeometry(false);
     report.MainScale=Convert.ToDouble(N.Get(section,"ScaleFactor"));
     Dimensions();
     var dims=generated.Select(g=>Find(N.Get(sheet,"Dimensions"),g.Name)).ToList();
     StaggerDiameters(Bounds(section),dims);
     VerifyFinalDiameterSpacing(dims);
     foreach(var dimension in generated)VerifyParents(dimension);
     report.Dimensions=generated.Count;
     var profile=generated.Where(g=>g.Profile).Select(g=>g.Name).ToArray();
     string notice="Check the section diameters and overall length. You can adjust precision in Solid Edge.";
     if(profile.Length>0)notice+="\r\n\r\nROUND PROFILE supplies these diameters. Verify their turned sizes: "+String.Join(", ",profile)+".";
     return notice;
    case 5:
     RefreshGeometry(false);
     Patterns();SpaceNewCallouts();StandardNotes();AuditStarterCoverage();
     report.BlankCallouts=report.Groups.Count;
     return "Review the attached hole-group leaders and parked notes. You can fill the leaders in Solid Edge or with Turbo Callouts.";
    default:throw new ArgumentOutOfRangeException("number");
   }
  }
  void RunStages() {
   int last=opt.ProbeOnly?1:StageNames.Length;
   for(int number=1;number<=last;number++){
    if(number>1){
     approvedCopy=Path.Combine(evidence,"last-approved.dft");
     File.Copy(opt.Output,approvedCopy,true);
    }
    generating=true;
    replacingApprovedStage=false;
    string notice=PrepareStage(number);
    VerifyViews();
    if(number>=4&&!CheckFit())notice+="\r\n\r\nSome annotation extents need a placement check at this sheet size.";
    SaveCheckpoint();
    if(number==1||number==4)ReopenForVerification();
    generating=false;
    replacingApprovedStage=false;
    report.LastSavedStage=number;
    report.CompletionStatus="Awaiting review";
    Write("report.json",report);
    if(!ReviewCheckpoint(number,last,notice))return;
   }
   Completion.CheckSavedSource(report,()=>Hash(opt.Part));
   if(!report.SourceUnchanged)Say(Completion.SourceChangeWarning);
   Snapshot();
  }
  bool ReviewCheckpoint(int number,int last,string notice) {
   var review=new StageReview { Number=number,Title=StageNames[number-1],Output=opt.Output,Notice=notice,
    Last=number==last, Instructions="Inspect or edit the saved draft in Solid Edge. Approve to advance. Stop here saves your edits and ends this run." };
   N.Call(doc,"Activate");N.Call(sheet,"Activate");N.Call(app,"DoIdle");
   Say("Saved stage "+number+" — "+review.Title);
   if(!review.AwaitApproval(reviewStage,SaveCheckpoint,VerifyViews)){
    Completion.RecordSourceHash(report,()=>Hash(opt.Part));
    if(!report.SourceUnchanged)Say(Completion.SourceChangeWarning);
    report.CompletionStatus="Stopped at review";
    return false;
   }
   report.LastApprovedStage=number;
   Write("report.json",report);
   return true;
  }
 }
}
