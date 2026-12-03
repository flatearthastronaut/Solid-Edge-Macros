using System;
using System.Linq;
using System.Collections.Generic;

namespace BasicDetailAssist {
 public sealed partial class Engine {
  readonly HashSet<string> parkedBalloons=new HashSet<string>();
  object CopyStandard(string sourceSheetName,string collection,string sourceName){
   var sourceSheet=Find(N.Get(doc,"Sheets"),sourceSheetName);var source=Find(N.Get(sourceSheet,collection),sourceName);var sr=N.Range(source);
   var target=N.Get(sheet,collection);var before=new HashSet<string>();for(int i=1;i<=N.Count(target);i++)before.Add(N.Name(N.Item(target,i)));
   N.Call(doc,"Activate");N.Call(sourceSheet,"Activate");N.Call(source,"Copy");N.Call(sheet,"Activate");N.Call(N.Get(app,"ActiveWindow"),"Paste");N.Call(app,"DoIdle");
   var added=new List<object>();for(int i=1;i<=N.Count(target);i++){var item=N.Item(target,i);if(!before.Contains(N.Name(item)))added.Add(item);}if(added.Count!=1)throw new Exception("Standard note copy did not produce exactly one native object: "+sourceName);
   var note=added[0];var r=N.Range(note);if(Math.Abs(r[2]-r[0]-sr[2]+sr[0])>Eps||Math.Abs(r[3]-r[1]-sr[3]+sr[1])>Eps)throw new Exception("Standard note size changed during copying.");
   if(collection=="Balloons"){if(Convert.ToString(N.Get(source,"BalloonText"))!=Convert.ToString(N.Get(note,"BalloonText")))throw new Exception("Standard callout text changed.");parkedBalloons.Add(N.Name(note));}
   if(collection=="Groups")foreach(string member in new[]{"TextBoxes","SurfaceFinishSymbols"}){var a=N.Get(source,member);var b=N.Get(note,member);if(N.Count(a)!=N.Count(b))throw new Exception("Standard-note member count changed.");string property=member=="TextBoxes"?"Text":"RoughnessValue";for(int i=1;i<=N.Count(a);i++)if(Convert.ToString(N.Get(N.Item(a,i),property))!=Convert.ToString(N.Get(N.Item(b,i),property)))throw new Exception("Standard-note content changed.");}
   N.Call(N.Get(doc,"SelectSet"),"RemoveAll");return note;
  }
  void PutStandard(object note,string role,string source,double x,double y,string side){var r=N.Range(note);N.Call(note,"Move",r[0],r[1],x,y);r=N.Range(note);if(Math.Abs(r[0]-x)>Eps||Math.Abs(r[1]-y)>Eps)throw new Exception("Standard-note position verification failed.");double width=Convert.ToDouble(N.Get(N.Get(sheet,"SheetSetup"),"SheetWidth"));if(side=="Left"&&r[2]>=0||side=="Right"&&r[0]<=width)throw new Exception("Optional note was not fully parked outside the sheet.");report.StandardNotes.Add(new{Role=role,Name=N.Name(note),Source=source,Range=r,Parked=side!="Inside",Side=side,NativeCopy=true});}
  void StandardNotes(){
   var setup=N.Get(sheet,"SheetSetup");double width=Convert.ToDouble(N.Get(setup,"SheetWidth")),height=Convert.ToDouble(N.Get(setup,"SheetHeight"));
   const string starter="Template Notes (parked)";
   if(opt.Dual){var metric=CopyStandard(starter,"DrawingObjects","Symbol2d 40894");PutStandard(metric,"Metric [Inch]","Symbol2d 40894",width-.2010483207164759,.025,"Inside");}
   var grind=CopyStandard(starter,"DrawingObjects","Symbol2d 40893");var gr=N.Range(grind);PutStandard(grind,"Grind stock legend","Symbol2d 40893",-.012-(gr[2]-gr[0]),height-.025-(gr[3]-gr[1]),"Left");
   string group=opt.Dual?"Group 40378":"Group 9237";var finish=CopyStandard(opt.Dual?starter:"Notes To Copy","Groups",group);var fr=N.Range(finish);PutStandard(finish,"32 surface relationship note (.0005)",group,-.012-(fr[2]-fr[0]),.025,"Left");
   double x=width+.020,top=height-.025;
   foreach(var resource in new[]{
    new[]{"Balloons","Balloon 39525","Refer to 3D model"},
    new[]{"Balloons","Balloon 40895","Identify as required"},
    new[]{"Balloons","Balloon 40896","See lathe print"},
    new[]{"Balloons","Balloon 40757","Lifting holes"},
    new[]{"DrawingObjects","Symbol2d 40653","Hole location tolerances"},
    new[]{"Balloons","Balloon 40656","Hole table instructions"}
   }){var note=CopyStandard(starter,resource[0],resource[1]);var r=N.Range(note);double h=r[3]-r[1];PutStandard(note,resource[2],resource[1],x,top-h,"Right");top-=h+.012;}
   // Reuse the native table from this new document's template copy. The source template stays untouched.
   var tables=N.Get(doc,"Tables");for(int i=1;i<=N.Count(tables);i++){var table=N.Item(tables,i);var pages=N.Get(table,"Pages");for(int j=1;j<=N.Count(pages);j++){var page=N.Item(pages,j);if(Convert.ToString(N.Get(page,"Sheet"))!=starter)continue;double h=Convert.ToDouble(N.Get(page,"Height")),w=Convert.ToDouble(N.Get(page,"Width"));int rows=N.Count(N.Get(table,"Rows")),cols=N.Count(N.Get(table,"Columns"));N.Set(page,"Sheet",N.Name(sheet));N.Call(page,"SetOrigin",x,top);N.Call(table,"Update");var origin=N.Point(page,"GetOrigin");if(Math.Abs(origin[0]-x)>Eps||Math.Abs(origin[1]-top)>Eps||N.Count(N.Get(table,"Rows"))!=rows||N.Count(N.Get(table,"Columns"))!=cols)throw new Exception("Native starter table placement failed.");report.StandardNotes.Add(new{Role="Install separately ordered items",Name=N.Name(table),Source="Starter table",Range=new[]{x,top-h,x+w,top},Parked=true,Side="Right",NativeCopy=true});top-=h+.012;}}
  }
 }
}
