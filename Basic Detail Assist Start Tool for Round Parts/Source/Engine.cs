using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using DetailAssistReader;

namespace BasicDetailAssist {
 public class Options {public string Part,Drawing,Detail,Description,Template; public bool Dual=true,ProbeOnly=false; public string Output {get{return Path.Combine(Path.GetDirectoryName(Part),Drawing+"-"+Detail+"_"+Description+".dft");}}}
 public class Circle {public object Obj;public double X,Y,R; public string Signature;}
 public class Line {public object Obj;public double X1,Y1,X2,Y2;public double MinX{get{return Math.Min(X1,X2);}}public double MaxX{get{return Math.Max(X1,X2);}}public double MidY{get{return (Y1+Y2)/2;}}public double Length{get{return Math.Sqrt((X2-X1)*(X2-X1)+(Y2-Y1)*(Y2-Y1));}}}
 public class Hole {public double X,Y,BC;public List<Circle> Circles=new List<Circle>();public string Signature;public Circle Anchor{get{return Circles.OrderBy(c=>c.R).First();}}}
 public class Family {public List<Hole> Holes=new List<Hole>();public double Radius;public string Signature;}
 public class GroupPlacement {public Family Family;public Hole Anchor;public bool Left;}
 public class Land {public string SurfaceKey;public string[] PhysicalKeys;public double Radius;public Line Top,Bottom,DimensionEdge;public bool Right,Inside,FromRoundProfile;}
 public class Cylinder {public int FaceID;public double R;public double[] Base,Axis,Min,Max;public bool Inside;}
 public class Report {public int LastSavedStage,LastApprovedStage,BaseOriginSegments;public string Version="0.10.0",CompletionStatus="In progress",Part,Output,Units,Started,Finished,ModelHashBefore,ModelHashAfter,Sheet;public bool DrawingSaved,SourceUnchanged,RevolvedSection,NoViewRotation,LayoutConfirmed;public double MainScale,IsoScale; public int CenterMarks,CenterLines,BoltCircles,BlankCallouts,Dimensions;public object MainCenterMark,DiameterSpacing,BestFit,OverallHeight,MainCenterline,CuttingPlaneConstraint,CuttingPlaneExtent;public RoundProfileState RoundProfile;public List<string> Notes=new List<string>(),HiddenSectionSeams=new List<string>();public List<object> Groups=new List<object>(),DimensionChecks=new List<object>(),LayoutChoices=new List<object>(),StandardNotes=new List<object>(),DiameterCandidates=new List<object>(),DiameterDimensions=new List<object>();}

 public sealed partial class Engine {
  public const double Eps=0.000001;
  Options opt;Action<string> log;object app,doc,sheet,face,section,iso,axis;Circle mainCircle;double axisY;
  SourceAccess sourceAccess;
  string evidence;Report report=new Report();List<Circle> circles;List<Line> lines;List<Hole> holes;List<Family> families;List<Land> lands;List<Line> stations;List<Cylinder> cylinders=new List<Cylinder>();
  static JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
  readonly Func<LayoutReview,LayoutDecision> reviewLayout;
  readonly Func<StageReview,ReviewChoice> reviewStage;
  public Engine(Action<string> progress,Func<LayoutReview,LayoutDecision> review=null,Func<StageReview,ReviewChoice> stages=null){
   log=progress??(s=>{});reviewLayout=review;reviewStage=stages??StageDialog.Review;
  }
  void Say(string s){log(s);}
  static string Hash(string p){using(var f=new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(f)).Replace("-","");}
  void Write(string name,object value){File.WriteAllText(Path.Combine(evidence,name),json.Serialize(value));}
  object Find(object c,string name){for(int i=1;i<=N.Count(c);i++){var x=N.Item(c,i);if(N.Name(x).Equals(name,StringComparison.OrdinalIgnoreCase))return x;}throw new Exception("Template sheet missing: "+name);}
  public static object Connect(){object a;try{a=Marshal.GetActiveObject("SolidEdge.Application");}catch(COMException){a=Activator.CreateInstance(Type.GetTypeFromProgID("SolidEdge.Application",true));}N.Set(a,"Visible",true);return a;}
  public static Dictionary<string,string> ModelProperties(string path){
   object app=Connect(),ds=N.Get(app,"Documents"),part=null;
   for(int i=1;i<=N.Count(ds);i++){var d=N.Item(ds,i);if(String.Equals(Convert.ToString(N.TryGet(d,"FullName","")),path,StringComparison.OrdinalIgnoreCase)){part=d;break;}}
   if(part==null){uint pid;ContextPrompt.GetWindowThreadProcessId(new IntPtr(Convert.ToInt64(N.Get(app,"hWnd"))),out pid);using(var p=new ContextPrompt(pid,path,null))part=N.Call(ds,"Open",path);}
   var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);var props=N.Get(part,"Properties");
   for(int i=1;i<=N.Count(props);i++){var set=N.Item(props,i);for(int k=1;k<=N.Count(set);k++){var p=N.Item(set,k);result[N.Name(p)]=Convert.ToString(N.TryGet(p,"Value",""));}}
   // Leave the inspected model open; never close a user document through path-alias assumptions.
   return result;
  }
  public Report Run(Options options){using(var gate=new Mutex(false,"Local\\CoopBasicDetailAssistGeneration")){bool owned=false;try{try{owned=gate.WaitOne(0);}catch(AbandonedMutexException){owned=true;}if(!owned)throw new Exception("Another round-part starting drawing is being created. Let it finish first.");return RunCore(options);}finally{if(owned)gate.ReleaseMutex();}}}
  Report RunCore(Options options){
   opt=options;Validate();report.Started=DateTimeOffset.Now.ToString("o");report.Part=opt.Part;report.Output=opt.Output;report.Units=opt.Dual?"Metric [Inch]":"Inch only";report.ModelHashBefore=Hash(opt.Part);
   evidence=Path.Combine(Path.GetDirectoryName(opt.Output),"Basic Detail Start Reports",Path.GetFileNameWithoutExtension(opt.Output)+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(evidence);
   try{
    Say("Connecting to Solid Edge...");app=Connect();sourceAccess=new SourceAccess(app,opt.Part);Say("Creating native drawing views...");
    doc=N.Call(N.Get(app,"Documents"),"Add","SolidEdge.DraftDocument",opt.Template);
    var sheets=N.Get(doc,"Sheets");for(int i=1;i<=N.Count(sheets);i++){var s=N.Item(sheets,i);if(Convert.ToInt32(N.Get(s,"SectionType"))==0){N.Set(s,"Name","Template Notes (parked)");break;}}
    sheet=N.Call(sheets,"AddSheet","Sheet1",0,Type.Missing,Type.Missing);SetSheet("B-Size");N.Call(sheet,"Activate");
    CreateStartingViews();
    Say("Checking ROUND PROFILE and finding section geometry...");RefreshRoundProfile();ReviewLayout();RefreshGeometry(false);
    Write("geometry.json",new{MainCircle=new{mainCircle.X,mainCircle.Y,mainCircle.R},Circles=circles.Select(c=>new{Name=N.Name(c.Obj),c.X,c.Y,c.R,c.Signature}),Cylinders=cylinders,Lines=lines.Select(l=>new{Name=N.Name(l.Obj),l.X1,l.Y1,l.X2,l.Y2}),AxisY=axisY,HoleFamilies=families.Select(f=>new{f.Radius,f.Signature,Count=f.Holes.Count}),Lands=lands.Select(l=>new{l.Radius,l.Right,l.Inside,l.FromRoundProfile,l.SurfaceKey,Top=N.Name(l.Top.Obj),Bottom=N.Name(l.Bottom.Obj),TopStart=l.Top.MinX,TopEnd=l.Top.MaxX}),Stations=stations.Select(s=>s.X1)});
    report.HiddenSectionSeams=HideRevolvedSectionSeam(section,axisY);
    N.Set(N.Get(sheet,"SheetSetup"),"DrawingViewForSheetScale",face);
    RunStages();
    report.Finished=DateTimeOffset.Now.ToString("o");Write("report.json",report);
    Say(Completion.Summary(report));return report;
   }catch(Exception e){
    report.CompletionStatus="Stopped";report.Notes.Add("Stopped: "+N.Error(e));
    report.Finished=DateTimeOffset.Now.ToString("o");
    try { RestoreCheckpointAfterFailure(); } finally { Write("report.json",report); }
    throw;
   }finally{if(sourceAccess!=null)sourceAccess.Dispose();}
  }
  void CreateStartingViews(){
   var application=(SolidEdge.Framework.Interop.Application)app;
   const SolidEdge.Framework.Interop.ApplicationGlobalConstants projection=SolidEdge.Framework.Interop.ApplicationGlobalConstants.seApplicationGlobalProjectionAngleDraft;
   int third=(int)SolidEdge.Draft.Interop.DrawingViewProjectionAngleConstants.ProjectionAngleThird;
   object previous=null;application.GetGlobalParameter(projection,ref previous);
   bool changed=Convert.ToInt32(previous)!=third;
   if(changed)application.SetGlobalParameter(projection,third);
   try{
    N.Set(doc,"MaintainAlignmentSet",true);
    CreateNativeViews();
   }finally{if(changed)application.SetGlobalParameter(projection,previous);}
  }
  void CreateNativeViews(){
   var link=N.Call(N.Get(doc,"ModelLinks"),"Add",opt.Part);modelLink=link;var views=N.Get(sheet,"DrawingViews");ReadCylinders(N.Get(link,"ModelDocument"));
   face=N.Call(views,"AddPartView",link,1,1.0,.30,.17,0);N.Set(face,"Defaults_ShowHiddenEdges",true);Hidden(N.Get(face,"ModelMembers"),true);N.Call(face,"ForceUpdate");
   circles=ReadCircles(face);mainCircle=circles.OrderByDescending(c=>c.R).FirstOrDefault(c=>circles.Count(a=>Math.Abs(a.X-c.X)<Eps&&Math.Abs(a.Y-c.Y)<Eps)>=2);
   if(mainCircle==null)throw new Exception("The native top view has no identifiable concentric round-part axis. This prototype needs a round Body-style orientation.");
   var cut=N.Call(N.Get(face,"CuttingPlanes"),"Add");cuttingPlane=cut;N.Set(cut,"Caption","A");var ctr=N.Sheet(face,mainCircle.X,mainCircle.Y);var b=Bounds(face);double half=(b[3]-b[1])/2+.012;
   var profile=N.Get(cut,"Profile");N.Call(profile,"BeginEdit");try{
    var ls=N.Get(profile,"Lines2d");var upper=N.Call(ls,"AddBy2Points",ctr[0],ctr[1]+half,ctr[0],ctr[1]);var lower=N.Call(ls,"AddBy2Points",ctr[0],ctr[1],ctr[0],ctr[1]-half);var rel=N.Get(profile,"Relations2d");
    N.Call(rel,"AddKeypoint",upper,1,lower,0,false);N.Call(rel,"AddVertical",upper,false);N.Call(rel,"AddVertical",lower,false);N.Call(rel,"AddKeypoint",upper,1,N.Ref(mainCircle.Obj),0,false);
    // Keep the two halves equal while leaving their common length editable.
    var equal=N.Call(rel,"AddEqual",upper,lower,false);report.CuttingPlaneConstraint=new{EqualLength=true,RelationType=N.Get(equal,"Type"),Upper=N.Name(upper),Lower=N.Name(lower)};
    if(Convert.ToInt32(N.Call(profile,"Validate"))!=0)throw new Exception("Cutting plane profile is invalid.");
   }finally{N.Call(profile,"EndEdit");}
   BindBaseOrigin();
   N.Set(cut,"ViewSide",1);N.Set(cut,"FoldSegment",1);section=N.Call(cut,"CreateView",1);N.Set(section,"Defaults_ShowHiddenEdges",false);Hidden(N.Get(section,"ModelMembers"),false);N.Call(section,"ForceUpdate");
   iso=N.Call(views,"AddPartView",link,9,.45,.20,.07,0);N.Set(iso,"Shading",true);N.Set(iso,"ShadingShowVisibleEdges",true);N.Set(iso,"DisplayCaptionPrimary",false);N.Set(iso,"DisplayCaptionSecondary",false);
  }

  void Validate(){if(!File.Exists(opt.Part)||!opt.Part.EndsWith(".par",StringComparison.OrdinalIgnoreCase))throw new Exception("Select an existing Solid Edge part (.par).");if(!File.Exists(opt.Template))throw new Exception("Drawing template not found.");opt.Part=Path.GetFullPath(opt.Part);opt.Template=Path.GetFullPath(opt.Template);foreach(string s in new[]{opt.Drawing,opt.Detail,opt.Description})if(String.IsNullOrWhiteSpace(s)||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new Exception("Enter valid drawing number, detail number and description.");if(File.Exists(opt.Output))throw new IOException("A draft with this name already exists. It will not be overwritten: "+opt.Output);}
  static bool Near(double[] a,double[] b){return Math.Abs(a[0]-b[0])<Eps&&Math.Abs(a[1]-b[1])<Eps;}
  readonly Dictionary<Tuple<object,double,double,double>,double[]> pointCache=new Dictionary<Tuple<object,double,double,double>,double[]>(); double[] ModelPoint(object v,double[] p){var k=Tuple.Create(v,p[0],p[1],p[2]);double[] q;if(pointCache.TryGetValue(k,out q))return q;var a=N.Out(v,"ModelToView",new object[]{p[0],p[1],p[2],0.0,0.0},3,4);q=new[]{Convert.ToDouble(a[3]),Convert.ToDouble(a[4])};pointCache[k]=q;return q;}
  bool Axial(Cylinder c,object v){return Near(ModelPoint(v,c.Base),ModelPoint(v,new[]{c.Base[0]+c.Axis[0],c.Base[1]+c.Axis[1],c.Base[2]+c.Axis[2]}));}
  static double[] Vector(object o,string method){return ((Array)N.Out(o,method,new object[]{new double[3]},0)[0]).Cast<object>().Select(Convert.ToDouble).ToArray();}
  void ReadCylinders(object model){var body=N.Get(N.Item(N.Get(model,"Models"),1),"Body");var faces=N.Get(body,"Faces",1);for(int i=1;i<=N.Count(faces);i++){var f=N.Item(faces,i);var g=N.Get(f,"Geometry");if(Convert.ToInt32(N.Get(g,"Type"))!=-114972029)continue;var a=N.Out(f,"GetRange",new object[]{new double[3],new double[3]},0,1);var cylinder=new Cylinder{FaceID=Convert.ToInt32(N.Get(f,"ID")),R=Convert.ToDouble(N.Get(g,"Radius")),Base=Vector(g,"GetBasePoint"),Axis=Vector(g,"GetAxisVector"),Min=((Array)a[0]).Cast<object>().Select(Convert.ToDouble).ToArray(),Max=((Array)a[1]).Cast<object>().Select(Convert.ToDouble).ToArray(),Inside=Convert.ToBoolean(N.Get(f,"IsParamReversed"))};cylinders.Add(cylinder);cylinderFaces[cylinder]=f;}}
  void Hidden(object ms,bool show){for(int i=1;i<=N.Count(ms);i++){var m=N.Item(ms,i);N.Set(m,"ShowHiddenEdges",show);Hidden(N.Get(m,"ModelMembers"),show);}}
  void SetSheet(string name){var bg=Find(N.Get(doc,"Sheets"),name);N.Set(sheet,"Background",bg);N.Set(sheet,"BackgroundVisible",true);N.Set(N.Get(sheet,"SheetSetup"),"SheetSizeOption",N.Get(N.Get(bg,"SheetSetup"),"SheetSizeOption"));report.Sheet=name;}
  static List<Circle> ReadCircles(object view){var a=new List<Circle>();var cs=N.Get(view,"DVCircles2d");for(int i=1;i<=N.Count(cs);i++){var c=N.Item(cs,i);var p=N.Point(c,"GetCenterPoint");a.Add(new Circle{Obj=c,X=p[0],Y=p[1],R=Convert.ToDouble(N.Get(c,"Diameter"))/2});}return a;}
  List<Line> ReadLines(object view){var a=new List<Line>();var ls=N.Get(view,"DVLines2d");for(int i=1;i<=N.Count(ls);i++){var l=N.Item(ls,i);if(referenceEdges.Contains(N.Name(l)))continue;var p=N.Point(l,"GetStartPoint");var q=N.Point(l,"GetEndPoint");a.Add(new Line{Obj=l,X1=p[0],Y1=p[1],X2=q[0],Y2=q[1]});}return a;}
  static double[] BoundsNative(List<Line> ls){return new[]{ls.Min(l=>l.MinX),ls.Min(l=>Math.Min(l.Y1,l.Y2)),ls.Max(l=>l.MaxX),ls.Max(l=>Math.Max(l.Y1,l.Y2))};}
  static double[] Bounds(object v,HashSet<string> excluded=null){var r=new[]{Double.MaxValue,Double.MaxValue,Double.MinValue,Double.MinValue};int count=0;foreach(string type in new[]{"DVLines2d","DVCircles2d","DVArcs2d","DVEllipses2d","DVEllipticalArcs2d","DVBSplineCurves2d"}){var c=N.Get(v,type);for(int i=1;i<=N.Count(c);i++){var edge=N.Item(c,i);if(excluded!=null&&excluded.Contains(N.Name(edge)))continue;var b=N.Range(edge);foreach(var p in new[]{new[]{b[0],b[1]},new[]{b[2],b[3]}}){r[0]=Math.Min(r[0],p[0]);r[1]=Math.Min(r[1],p[1]);r[2]=Math.Max(r[2],p[0]);r[3]=Math.Max(r[3],p[1]);}count++;}}if(count==0)throw new Exception("Empty drawing view.");var lo=N.Sheet(v,r[0],r[1]);var hi=N.Sheet(v,r[2],r[3]);return new[]{Math.Min(lo[0],hi[0]),Math.Min(lo[1],hi[1]),Math.Max(lo[0],hi[0]),Math.Max(lo[1],hi[1])};}
  void Fit(object v,double scale,double x,double y){N.Set(v,"ScaleFactor",scale);N.Call(v,"Update");var b=Bounds(v);var p=N.Point(v,"GetOrigin");N.Call(v,"SetOrigin",p[0]+x-(b[0]+b[2])/2,p[1]+y-(b[1]+b[3])/2);}
  void FindHoles(){
   holeDefinitionCache.Clear();holes=new List<Hole>();foreach(var c in circles){double dx=c.X-mainCircle.X,dy=c.Y-mainCircle.Y,rr=Math.Sqrt(dx*dx+dy*dy);if(rr<Eps||c.R>=mainCircle.R*.5)continue;var h=holes.FirstOrDefault(x=>Math.Abs(c.X-x.X)<Eps&&Math.Abs(c.Y-x.Y)<Eps);if(h==null){h=new Hole{X=c.X,Y=c.Y,BC=rr};holes.Add(h);}if(!h.Circles.Any(x=>Math.Abs(x.R-c.R)<Eps))h.Circles.Add(c);}
   var qualified=new List<Hole>();foreach(var h in holes){var cy=cylinders.Where(c=>c.Inside&&Axial(c,face)&&Near(ModelPoint(face,c.Base),new[]{h.X,h.Y})).ToList();if(cy.Count==0){report.Notes.Add("Projected circle excluded: no matching axial internal cylinder at "+h.X+", "+h.Y);continue;}h.Signature=HoleGroupSignature(cy);qualified.Add(h);}holes=qualified;
   families=new List<Family>();foreach(var h in holes.OrderBy(h=>h.BC).ThenBy(h=>h.Signature)){var f=families.FirstOrDefault(x=>Math.Abs(x.Radius-h.BC)<Eps&&x.Signature==h.Signature);if(f==null){f=new Family{Radius=h.BC,Signature=h.Signature};families.Add(f);}f.Holes.Add(h);}
  }
  void FindLandsAndStations(){
   var horizontal=lines.Where(l=>Math.Abs(l.Y1-l.Y2)<Eps&&l.Length>.0003).ToList();lands=new List<Land>();var b=BoundsNative(lines);double mid=(b[0]+b[2])/2;var components=SurfaceComponents();surfaceProof.Clear();report.DiameterCandidates.Clear();
   foreach(var top in horizontal.Where(l=>l.MidY>axisY+Eps).OrderBy(l=>l.MidY)){
    double rad=top.MidY-axisY;var component=ComponentFor(top,rad,components);
    if(component==null){report.DiameterCandidates.Add(new{Line=N.Name(top.Obj),Radius=rad,Accepted=false,Reason="No local cylindrical-face match",Start=top.MinX,End=top.MaxX});continue;}
    var lower=horizontal.Where(l=>Math.Abs((l.MidY+top.MidY)/2-axisY)<Eps&&Math.Min(l.MaxX,top.MaxX)-Math.Max(l.MinX,top.MinX)>Eps).OrderByDescending(l=>l.Length).FirstOrDefault(l=>LineOnComponent(l,component));
    if(lower==null){report.DiameterCandidates.Add(new{Line=N.Name(top.Obj),Radius=rad,Accepted=false,Reason="No opposite cylindrical edge in the same surface",Start=top.MinX,End=top.MaxX});continue;}
    report.DiameterCandidates.Add(new{Line=N.Name(top.Obj),Radius=rad,Accepted=true,SurfaceKey=component.Key,Inside=component.Inside,Start=top.MinX,End=top.MaxX});bool right=(top.MinX+top.MaxX)/2>mid;
    string surfaceKey=component.Key;var old=lands.FirstOrDefault(l=>l.SurfaceKey==surfaceKey);if(old==null)lands.Add(new Land{SurfaceKey=surfaceKey,Radius=rad,Inside=component.Inside,Top=top,Bottom=lower,Right=right});else if(top.Length>old.Top.Length){old.Top=top;old.Bottom=lower;old.Right=right;}
   }
   // Axial shoulders come from coaxial cylindrical faces. Thread teeth and the
   // intersections of inclined bores are not independent axial shoulders.
   var shoulderX=new List<double>{b[0],b[2]};foreach(var c in cylinders.Where(c=>Axial(c,face)&&Near(ModelPoint(face,c.Base),new[]{mainCircle.X,mainCircle.Y}))){int k=Array.IndexOf(c.Axis,c.Axis.OrderByDescending(Math.Abs).First());foreach(double end in new[]{c.Min[k],c.Max[k]}){var p=(double[])c.Base.Clone();p[k]=end;shoulderX.Add(ModelPoint(section,p)[0]);}}
   stations=new List<Line>();foreach(var l in lines.Where(l=>Math.Abs(l.X1-l.X2)<Eps&&l.Length>.0005&&shoulderX.Any(x=>Math.Abs(x-l.X1)<Eps)).OrderBy(l=>l.X1).ThenByDescending(l=>l.Length))if(!stations.Any(x=>Math.Abs(x.X1-l.X1)<Eps))stations.Add(l);
   PreferOverallOdLeft(components);physicalAxisLand=lands.OrderByDescending(l=>l.Inside).ThenByDescending(l=>Math.Min(l.Top.MaxX,l.Bottom.MaxX)-Math.Max(l.Top.MinX,l.Bottom.MinX)).FirstOrDefault();AddRoundProfileDiameters(components);if(lands.Count==0)throw new Exception("No symmetric cylindrical section lands found. Review the part orientation.");
  }
  object Mark(Circle c){var p=N.Sheet(face,c.X,c.Y);var m=N.Call(N.Get(sheet,"CenterMarks"),"AddByCenter",N.Ref(c.Obj),p[0],p[1],0.0,true);N.Set(N.Get(m,"Style"),"CenterMarkSize",.003);return m;}
  object Center(Line a,Line b){var c=N.Call(N.Get(sheet,"CenterLines"),"AddBetweenTwoLines",N.Ref(a.Obj),N.Ref(b.Obj));N.Set(N.Get(c,"Style"),"CenterMarkExtension",0.0);double start=Math.Max(a.MinX,b.MinX),end=Math.Min(a.MaxX,b.MaxX),y=(a.MidY+b.MidY)/2;var p=N.Sheet(section,start,y);var q=N.Sheet(section,end,y);N.Call(c,"SetKeyPoint",0,p[0],p[1],0.0);N.Call(c,"SetKeyPoint",2,q[0],q[1],0.0);return c;}
  void Centers(){
   var m=Mark(mainCircle);mainCenterMark=m;report.MainCenterMark=new{Name=N.Name(m),SourceCircle=N.Name(mainCircle.Obj),X=mainCircle.X,Y=mainCircle.Y};N.Set(N.Get(m,"Style"),"CenterMarkSize",mainCircle.R*report.MainScale+.008);N.Set(N.Get(m,"Style"),"CenterMarkExtension",0.0);
   // Prefer a proven bore-edge pair, then the longest usable pair in that class.
   // Every symmetric diameter below references this same native By 2 Lines axis.
   var longest=physicalAxisLand??lands.OrderByDescending(l=>l.Inside).ThenByDescending(l=>Math.Min(l.Top.MaxX,l.Bottom.MaxX)-Math.Max(l.Top.MinX,l.Bottom.MinX)).First();axis=Center(longest.Top,longest.Bottom);
   // Retain the overall part-axis display span; only its model-edge parents change.
   var b=BoundsNative(lines);var p=N.Sheet(section,b[0],axisY);var q=N.Sheet(section,b[2],axisY);N.Call(axis,"SetKeyPoint",0,p[0],p[1],0.0);N.Call(axis,"SetKeyPoint",2,q[0],q[1],0.0);
   report.MainCenterline=new{Name=N.Name(axis),Inside=longest.Inside,Source=longest.Inside?"I.D.":"O.D. fallback: no usable I.D. pair",Radius=longest.Radius,Top=N.Name(longest.Top.Obj),Bottom=N.Name(longest.Bottom.Obj),SurfaceKey=longest.SurfaceKey};
   // Require actual internal cylinders and two visible section traces. This
   // also covers radial and inclined bores whose axes lie in the section.
   var done=new HashSet<string>();foreach(var cy in cylinders.Where(c=>c.Inside)){
    if(Axial(cy,face)&&Near(ModelPoint(face,cy.Base),new[]{mainCircle.X,mainCircle.Y}))continue;
    var cp=ModelPoint(section,cy.Base);var end=ModelPoint(section,new[]{cy.Base[0]+cy.Axis[0],cy.Base[1]+cy.Axis[1],cy.Base[2]+cy.Axis[2]});double ux=end[0]-cp[0],uy=end[1]-cp[1],len=Math.Sqrt(ux*ux+uy*uy);if(Math.Abs(len-1)>.00001)continue;if(ux<-Eps||(Math.Abs(ux)<Eps&&uy<0)){ux=-ux;uy=-uy;}double nx=-uy,ny=ux,c=cp[0]*nx+cp[1]*ny;
    var parallel=lines.Where(l=>l.Length>.0005&&Math.Abs((l.X2-l.X1)*uy-(l.Y2-l.Y1)*ux)<Eps).ToList();foreach(var upper in parallel.Where(l=>Math.Abs(l.X1*nx+l.Y1*ny-c-cy.R)<Eps))foreach(var lower in parallel.Where(l=>Math.Abs(l.X1*nx+l.Y1*ny-c+cy.R)<Eps)){
     double a0=upper.X1*ux+upper.Y1*uy,a1=upper.X2*ux+upper.Y2*uy,b0=lower.X1*ux+lower.Y1*uy,b1=lower.X2*ux+lower.Y2*uy,lo=Math.Max(Math.Min(a0,a1),Math.Min(b0,b1)),hi=Math.Min(Math.Max(a0,a1),Math.Max(b0,b1));if(hi-lo<.0005)continue;
     string key=Math.Round(ux/Eps)+":"+Math.Round(uy/Eps)+":"+Math.Round(c/Eps)+":"+Math.Round(lo/Eps)+":"+Math.Round(hi/Eps);if(!done.Add(key))continue;
     var cl=N.Call(N.Get(sheet,"CenterLines"),"AddBetweenTwoLines",N.Ref(upper.Obj),N.Ref(lower.Obj));N.Set(N.Get(cl,"Style"),"CenterMarkExtension",0.0);var start=N.Sheet(section,lo*ux+c*nx,lo*uy+c*ny);var finish=N.Sheet(section,hi*ux+c*nx,hi*uy+c*ny);N.Call(cl,"SetKeyPoint",0,start[0],start[1],0.0);N.Call(cl,"SetKeyPoint",2,finish[0],finish[1],0.0);
    }
   }
  }
  void Style(object d,bool two){var s=N.Get(d,"Style");N.Set(s,"Name","2 2 place m[i]");N.Set(s,"PrimaryUnits",opt.Dual?3:5);N.Set(s,"DualDisplay",opt.Dual);N.Set(s,"SecondaryUnits",5);N.Set(s,"PrimaryDecimalRoundOff",opt.Dual?6:7);N.Set(s,"SecondaryDecimalRoundOff",7);N.Set(s,"PrimaryTrailingZeros",true);N.Set(s,"SecondaryTrailingZeros",true);N.Set(s,"RoundOffType",1);N.Set(s,"SecondaryLinearRoundOffType",1);N.Set(s,"DrivenColor",8421376);N.Set(s,"LineConnect",false);N.Set(s,"ProjectionOffsetGap",.5);if(two){N.Set(s,"TerminatorDisplay",3);N.Set(s,"TerminatorSize",1.0);N.Set(s,"OrigTerminatorSize",1.0);}N.Set(d,"OverrideString","");N.Set(d,"DisplayType",1);}
  void Patterns(){
   var fb=Bounds(face);var ctr=N.Sheet(face,mainCircle.X,mainCircle.Y);var plan=new List<GroupPlacement>();var used=new List<Hole>();int leftCount=0,rightCount=0;
   foreach(var f in families){var chosen=f.Holes.OrderBy(h=>Math.Min(Math.Abs(h.X-mainCircle.X),Math.Abs(h.Y-mainCircle.Y))<Eps?0:1).ThenBy(h=>used.Count(u=>Math.Abs(Math.Atan2(h.Y-mainCircle.Y,h.X-mainCircle.X)-Math.Atan2(u.Y-mainCircle.Y,u.X-mainCircle.X))<.25)).ThenBy(h=>Math.Abs(h.X-mainCircle.X)).ThenByDescending(h=>h.Y).First();bool left=Math.Abs(chosen.X-mainCircle.X)<Eps?leftCount<=rightCount:chosen.X<mainCircle.X;if(left)leftCount++;else rightCount++;used.Add(chosen);plan.Add(new GroupPlacement{Family=f,Anchor=chosen,Left=left});}
   var lastY=new Dictionary<bool,double>{{true,fb[3]+.055},{false,fb[3]+.055}};foreach(var placement in plan.OrderByDescending(x=>x.Anchor.Y)){
    var f=placement.Family;var chosen=placement.Anchor;bool left=placement.Left;double tx=left?fb[0]-.035:fb[2]+.035;var anchorPoint=N.Sheet(face,chosen.X,chosen.Y);double ty=Math.Min(anchorPoint[1]+.018,lastY[left]-.046);lastY[left]=ty;
    // Exactly one single-leader callout per family; no hole marks or bolt circles.
    // A single space stays visually blank but prevents Solid Edge from resetting justification.
    // Break direction runs from text toward the knee: East on the left, West on the right.
    var note=N.Call(N.Get(sheet,"Balloons"),"Add",tx,ty,0.0);N.Set(note,"Callout",true);N.Set(note,"BalloonText"," ");N.Set(note,"Leader",true);N.Set(note,"BreakLine",true);N.Set(N.Get(note,"Style"),"Name","2 2 place m[i]");N.Set(N.Get(note,"Style"),"TextPosition",2);double ux=left?-1:1;var pick=N.Sheet(face,chosen.X+ux*chosen.Anchor.R,chosen.Y);N.Call(note,"SetTerminator",N.Ref(chosen.Anchor.Obj),pick[0],pick[1],0.0,false);N.Call(note,"SetKeyPoint",1,tx,ty,0.0);N.Set(note,"CalloutHorizontalAlignment",left?2:0);N.Set(note,"CalloutLeaderTextConnectionPoint",left?4:0);N.Set(note,"CalloutBalloonBreaklineDirection",left?2:0);
    if(Convert.ToInt32(N.Get(note,"CalloutHorizontalAlignment"))!=(left?2:0)||Convert.ToInt32(N.Get(note,"CalloutBalloonBreaklineDirection"))!=(left?2:0))throw new Exception("Callout direction verification failed.");
    report.Groups.Add(new{Count=f.Holes.Count,RadiusMetres=f.Radius,Signature=f.Signature,Callout=N.Name(note),Side=left?"Left":"Right",HorizontalAlignment=N.Get(note,"CalloutHorizontalAlignment"),BreaklineDirection=N.Get(note,"CalloutBalloonBreaklineDirection"),Anchor=N.Name(chosen.Anchor.Obj),Members=f.Holes.Select(h=>N.Name(h.Anchor.Obj)).ToArray(),AnchorOnAxis=Math.Min(Math.Abs(chosen.X-mainCircle.X),Math.Abs(chosen.Y-mainCircle.Y))<Eps});
   }
  }
  void Place(object d,double? x,double? y){var p=N.KP(d,4);N.Call(d,"SetKeyPoint",4,x??p[0],y??p[1],0.0);N.Call(d,"SetTextOffsets",0.0,0.0);}
  static double[] NumericPoint(object d){var data=N.Call(d,"GetDisplayData");int count=Convert.ToInt32(N.Call(data,"GetTextCount"));for(int i=0;i<=count;i++){object[] a;try{a=N.Out(data,"GetTextAtIndex",new object[]{i,"",0.0,0.0,0.0,0.0,0.0,0.0,0.0,0.0,0.0},1,2,3,4,5,6,7,8,9,10);}catch{continue;}string text=Convert.ToString(a[1]);if(Regex.IsMatch(text,@"\d")&&!Regex.IsMatch(text,@"[A-Za-z]"))return new[]{Convert.ToDouble(a[2]),Convert.ToDouble(a[3])};}throw new Exception("Numeric display data unavailable.");}
  static void MoveNumeric(object d,double x,double y){var p=NumericPoint(d);var old=N.Out(d,"GetTextOffsets",new object[]{0.0,0.0},0,1);double ox=Convert.ToDouble(old[0]),oy=Convert.ToDouble(old[1]);N.Call(d,"SetTextOffsets",ox+.001,oy);var a=NumericPoint(d);N.Call(d,"SetTextOffsets",ox,oy+.001);var b=NumericPoint(d);double ax=(a[0]-p[0])/.001,ay=(a[1]-p[1])/.001,bx=(b[0]-p[0])/.001,by=(b[1]-p[1])/.001,det=ax*by-ay*bx;if(Math.Abs(det)<.5){N.Call(d,"SetTextOffsets",ox,oy);throw new Exception("Native text displacement unavailable.");}double dx=x-p[0],dy=y-p[1];N.Call(d,"SetTextOffsets",ox+(dx*by-dy*bx)/det,oy+(dy*ax-dx*ay)/det);}
  void Dimensions(){
   var sb=Bounds(section);double smallRadius=lands.Where(l=>l.Radius*2*report.MainScale<.025).Select(l=>l.Radius).DefaultIfEmpty(0).Max();int li=0,ri=0;foreach(var land in lands.OrderBy(l=>l.Radius)){
    var e=land.DimensionEdge??land.Top;double xx=land.Right?e.MaxX:e.MinX;var p=N.Sheet(section,xx,e.MidY);var a=N.Sheet(section,xx,axisY);var d=N.Call(N.Get(sheet,"Dimensions"),"AddSymmetricalDiameter",axis,a[0],a[1],0.0,false,N.Ref(e.Obj),p[0],p[1],0.0,false);Style(d,true);N.Set(d,"MeasurementAxisDirection",true);N.Set(d,"DisplayHalf",true);N.Set(d,"BreakPosition",2);N.Set(d,"BreakDistance",.5);N.Set(d,"TerminatorPosition",land.Radius*2*report.MainScale<.025);double lane=land.Right?sb[2]+.030*(++ri):sb[0]-.030*(++li);Place(d,lane,null);if(land.Radius*2*report.MainScale<.025){N.Set(d,"BreakPosition",3);N.Set(d,"BreakDistance",(smallRadius-land.Radius)*report.MainScale+.018);N.Set(d,"LeaderDistance",.002);N.Call(d,"SetTextOffsets",0.0,0.0);}CheckDim(d,land.Radius*2,9);RememberDimension(d,land.Radius*2,land.FromRoundProfile,e.Obj);report.DiameterDimensions.Add(new{Name=N.Name(d),land.FromRoundProfile,land.SurfaceKey,land.PhysicalKeys,Radius=land.Radius,Edge=N.Name(e.Obj),Axis=N.Name(axis)});
   }
   OverallHeightDimension();
  }
  void CheckDim(object d,double expected,int type){N.Call(d,"UpdateStatus");double value=Convert.ToDouble(N.Get(d,"Value"));int status=Convert.ToInt32(N.Get(d,"StatusOfDimension")),actualType=Convert.ToInt32(N.Get(d,"DimensionType"));if(Math.Abs(value-expected)>Eps||status!=4||(type>=0&&actualType!=type))throw new Exception("Dimension verification failed: "+N.Name(d)+" expected "+expected+" actual "+value+" status "+status);}
  void Snapshot(){try{N.Call(doc,"Activate");N.Call(sheet,"Activate");N.Call(app,"DoIdle");var w=N.Get(app,"ActiveWindow");N.Call(w,"FitEx",4);N.Call(w,"Update");N.Call(app,"DoIdle");N.Call(w,"SaveAsImage",Path.Combine(evidence,"preview.jpg"),3000,2200,1,24,0,false);N.Call(w,"FitEx",2);N.Call(w,"Update");N.Call(app,"DoIdle");N.Call(w,"SaveAsImage",Path.Combine(evidence,"parked-notes.jpg"),3200,2200,1,24,0,false);}catch(Exception e){report.Notes.Add("Preview: "+N.Error(e));Write("report.json",report);}}
 }
}
