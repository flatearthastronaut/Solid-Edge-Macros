using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using BasicDetailAssist;

internal static class ReviewTests {
 static void Check(bool result,string message){if(!result)throw new Exception(message);}

 static void ReviewDecisions() {
  var stage=new StageReview{Number=3,Notice="Manual chamfers and radii"};
  var choices=new Queue<ReviewChoice>(new[]{ReviewChoice.Recheck,ReviewChoice.Approve,ReviewChoice.Stop});
  int saves=0,checks=0;
  bool approved=stage.AwaitApproval(s=>choices.Dequeue(),()=>saves++,()=>{
   if(++checks==2)throw new Exception("Lost Base relation");
  });
  Check(!approved&&saves==3&&checks==2&&stage.Notice.Contains("Base"),"Failed check advanced the stage.");
  Check(stage.AwaitApproval(s=>ReviewChoice.Approve,()=>{},()=>{}),"Explicit approval failed.");
  var existing=new Land{Radius=.02,SurfaceKey="OD",Top=new Line{X1=.01,X2=.02}};
  Check(Engine.CoversPhysicalLand(existing,.02,.015,.03,new string[0]),"Matching physical land was replaced.");
  Check(!Engine.CoversPhysicalLand(existing,.02,.03,.04,new string[0]),"Separate equal-size land was suppressed.");
  Check(!Engine.CoversPhysicalLand(existing,.03,.015,.03,new[]{"OD"}),"Different diameter was suppressed.");
  BaseOriginConstraints.Test();
  Console.WriteLine("PASS stage decisions, physical land preference, disjoint lands and Base incidence.");
 }

 public sealed class Candidate {
  public bool Accepted { get;set; }
  public string Source { get;set; }
  public string SurfaceKey { get;set; }
  public double Radius { get;set; }
  public double Start { get;set; }
  public double End { get;set; }
  public int ReplacedPhysicalDimensions { get;set; }
 }
 public sealed class ArchivedReport { public Candidate[] DiameterCandidates { get;set; } }
 static void ReplayBody18370() {
  // Optional local evidence supplied with the original tool. The regression
  // suite also runs independently of the customer's drawings and reports.
  string path=Path.Combine("Development","v0.9-validation","Body_18370","report.json");
  if(!File.Exists(path))return;
  var archived=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<ArchivedReport>(File.ReadAllText(path));
  var physical=archived.DiameterCandidates.Where(c=>c.Accepted&&c.Source==null)
   .Select(c=>new Land{SurfaceKey=c.SurfaceKey,Radius=c.Radius,Top=new Line{X1=c.Start,X2=c.End}}).ToList();
  int preferred=0;
  foreach(var profile in archived.DiameterCandidates.Where(c=>c.Accepted&&c.Source=="ROUND PROFILE")){
   bool retained=physical.Any(land=>Engine.CoversPhysicalLand(land,profile.Radius,profile.Start,profile.End,new string[0]));
   Check(retained==(profile.ReplacedPhysicalDimensions>0),"Unexpected attachment on "+profile.SurfaceKey);
   if(retained)preferred++;
  }
  Check(preferred==10,"Expected ten preserved physical diameter attachments.");
  Console.WriteLine("PASS replay of all 13 archived Body 18370 profile candidates, retaining all ten matching physical lands.");
 }
 static void CadFixture(bool dual) {
  string root=Path.GetFullPath(".");
  string folder=Path.Combine(root,"tests","bin","CAD-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(folder);
  var options=new Options{Part=Path.Combine(folder,"body_18111.par"),Drawing="18111",Detail="TEST",Description="BODY",
   Dual=dual,Template=Path.Combine(root,"Compiled Executables","Template","normal (new design).dft")};
  string original=Path.Combine(root,"Examples","Body_18111","body_18111.par");
  File.Copy(original,options.Part);
  using(var filter=new OleFilter()){
   object app=Engine.Connect(),prior=N.TryGet(app,"ActiveDocument",null);
   object docs=N.Get(app,"Documents");
   try {
    Engine.ModelProperties(options.Part);
    int visited=0;bool rechecking=false;
    double[] approvedPosition=null;
    var engine=new Engine(Console.WriteLine,layout=>{
     Check(layout.Current.Sheet=="B-Size","First preview must start at B.");
     return new LayoutDecision{Action="continue",SkipRoundProfile=!layout.Profile.Found,
      Settings=new LayoutSettings{Sheet="D-Size",MainScale=1,IsoScale=.5}};
    },stage=>{
     if(!rechecking)visited++;
     Check(stage.Number==visited&&File.Exists(options.Output),"Stage order or checkpoint missing.");
     object draft=N.Get(app,"ActiveDocument"),sheet=N.Get(draft,"ActiveSheet");
     object face=N.Item(N.Get(sheet,"DrawingViews"),1);
     int dims=N.Count(N.Get(sheet,"Dimensions")), marks=N.Count(N.Get(sheet,"CenterMarks"));
     if(visited==1){
      Check(marks==0&&dims==0,"Later objects preceded review.");
      var p=N.Point(face,"GetOrigin");
      N.Call(face,"SetOrigin",p[0]+.001,p[1]);N.Call(app,"DoIdle");
      approvedPosition=N.Point(face,"GetOrigin");
     }else{
      var actual=N.Point(face,"GetOrigin");
      Check(Math.Abs(actual[0]-approvedPosition[0])+Math.Abs(actual[1]-approvedPosition[1])<1e-8,"Approved view moved.");
      Check(marks==1,"Expected the part center mark.");
      if(visited<=3)Check(dims==0,"Premature machining dimensions.");
      if(visited==4){
       Check(dims>1&&N.Count(N.Get(sheet,"Balloons"))==0,"Missing sizes or premature notes.");
       object style=N.Get(N.Item(N.Get(sheet,"Dimensions"),1),"Style");
       string inches=dual?"SecondaryDecimalRoundOff":"PrimaryDecimalRoundOff";
       if(rechecking){
        Check(Convert.ToInt32(N.Get(style,inches))==5,"Manual precision was reset during recheck.");
        return ReviewChoice.Stop;
       }
       Check(Convert.ToInt32(N.Get(style,inches))==7,"Default inch precision changed.");
       if(dual)Check(Convert.ToInt32(N.Get(style,"PrimaryDecimalRoundOff"))==6,"Default metric precision changed.");
       N.Set(style,inches,5);
       if(dual){rechecking=true;return ReviewChoice.Recheck;}
      }
      if(visited==5)Check(Convert.ToInt32(N.Get(N.Get(N.Item(N.Get(sheet,"Dimensions"),1),"Style"),"PrimaryDecimalRoundOff"))==5,"Manual precision was reset.");
     }
     return ReviewChoice.Approve;
    });
    var result=engine.Run(options);
    Check(result.SourceUnchanged&&result.BaseOriginSegments>0,"Source hash or native Base tie failed.");
    if(dual){
     Check(visited==4&&result.LastApprovedStage==3&&result.LastSavedStage==4&&result.BlankCallouts==0
      &&result.CompletionStatus=="Stopped at review","Recheck or stop advanced beyond the dimension stage.");
     Console.WriteLine("PASS dual precision, same-stage recheck, stop before notes and saved dimension checkpoint.");
    }else{
     Check(visited==5&&result.LastApprovedStage==5&&result.BlankCallouts>0,"Incomplete native test.");
     Console.WriteLine("PASS five saved stages, native Base ties after movement and reopen, dimension parents, approved view position and manual precision.");
    }
   } finally {
    for(int i=N.Count(docs);i>=1;i--){
     var d=N.Item(docs,i);string path=Convert.ToString(N.TryGet(d,"FullName",""));
     if(String.Equals(path,options.Part,StringComparison.OrdinalIgnoreCase)||String.Equals(path,options.Output,StringComparison.OrdinalIgnoreCase))N.Call(d,"Close",false);
    }
    if(prior!=null)N.Call(prior,"Activate");
   }
  }
  Check(File.ReadAllBytes(original).SequenceEqual(File.ReadAllBytes(options.Part)),"Source bytes changed after closing.");
 }
 [STAThread] public static int Main(string[] args){
  try{if(CompletionTests.RunAll()!=0)return 1;ReviewDecisions();ReplayBody18370();if(args.Contains("cad")||args.Contains("cad-dual"))CadFixture(args.Contains("cad-dual"));return 0;}
  catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
