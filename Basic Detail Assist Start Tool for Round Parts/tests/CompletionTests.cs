using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using BasicDetailAssist;

class CompletionTests {
 static readonly List<string> passed=new List<string>();
 static string root;
 static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
 static string Hash(string path){using(var f=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");}
 static void Run(string name,Action check){check();passed.Add(name);Console.WriteLine("PASS "+name);}
 static bool Incomplete(Report r){return !r.CompletionStatus.StartsWith("Completed",StringComparison.Ordinal);}
 internal static int RunAll(){try{
  root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CompletionTestFixtures",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  string source=Path.Combine(root,"source.txt"),drawing=Path.Combine(root,"saved-output.txt");
  File.WriteAllText(source,"Original source bytes");
  Run("Unchanged source completes after saving",()=>{
   var r=new Report{ModelHashBefore=Hash(source),Output=drawing,Dimensions=50,BlankCallouts=7};
   Completion.SaveAndCheckSource(r,()=>File.WriteAllText(drawing,"Saved output"),()=>Hash(source));
   Require(File.ReadAllText(drawing)=="Saved output"&&r.DrawingSaved&&r.SourceUnchanged&&r.CompletionStatus=="Completed","Normal completion failed.");
   Require(r.Notes.Count==0&&Completion.Summary(r).Contains("50 linked dimensions")&&Completion.Summary(r).Contains(drawing),"Completion summary lost result information.");
  });
  Run("Changed source preserves output and completes with warning",()=>{
   var r=new Report{ModelHashBefore=Hash(source),Output=drawing,Dimensions=50};
   Completion.SaveAndCheckSource(r,()=>{File.WriteAllText(drawing,"Saved changed-source output");File.WriteAllText(source,"Different source bytes");},()=>Hash(source));
   Require(r.DrawingSaved&&!r.SourceUnchanged&&r.CompletionStatus=="Completed with warning","Changed source did not complete with warning.");
   Require(File.ReadAllText(drawing)=="Saved changed-source output"&&r.ModelHashBefore!=r.ModelHashAfter&&r.Notes.Contains(Completion.SourceChangeWarning),"Warning or evidence was lost.");
   var roundtrip=new JavaScriptSerializer().Deserialize<Report>(new JavaScriptSerializer().Serialize(r));
   Require(!roundtrip.SourceUnchanged&&roundtrip.ModelHashBefore==r.ModelHashBefore&&roundtrip.ModelHashAfter==r.ModelHashAfter&&Completion.Summary(roundtrip).StartsWith("Completed with warning. Drawing saved:"),"Saved report or UI lost warning.");
  });
  Run("Reported Body_18370 hash mismatch is advisory",()=>{
   var r=new Report{ModelHashBefore="BD0337C47A22FD89EBFB77B691941BB1D32DE87C25D1A4004D8E41CB058193B4",Dimensions=50};
   Completion.SaveAndCheckSource(r,()=>{},()=>"081FBDED64978A4B1516F45D5E5A106F083FF682AA316E77ED90079032AEC37F");
   Require(!r.SourceUnchanged&&r.DrawingSaved&&r.CompletionStatus=="Completed with warning","Original reported failure was not corrected.");
  });
  Run("Save failure propagates without completion or source check",()=>{
   var r=new Report();bool read=false;var failure=new IOException("Save denied");
   try{Completion.SaveAndCheckSource(r,()=>{throw failure;},()=>{read=true;return "hash";});throw new Exception("Save error swallowed.");}
   catch(IOException ex){Require(Object.ReferenceEquals(ex,failure),"Save exception changed.");}
   Require(!r.DrawingSaved&&!read&&Incomplete(r),"Save failure was marked complete.");
  });
  Run("Unreadable source is not misreported as an ordinary mismatch",()=>{
   var r=new Report();var failure=new IOException("Source unavailable");
   try{Completion.SaveAndCheckSource(r,()=>File.WriteAllText(drawing,"Saved before source read"),()=>{throw failure;});throw new Exception("Source error swallowed.");}
   catch(IOException ex){Require(Object.ReferenceEquals(ex,failure),"Source exception changed.");}
   Require(r.DrawingSaved&&Incomplete(r)&&r.Notes.Count==0,"Unreadable source was incorrectly marked complete.");
  });
  Run("Engine preserves an existing draft before connecting to CAD",()=>{
   string part=Path.Combine(root,"BODY_12345.par"),template=Path.Combine(root,"Template.dft");
   File.WriteAllText(part,"Validation-only fixture; not CAD");File.WriteAllText(template,"Validation-only fixture; not CAD");
   var options=new Options{Part=part,Template=template,Drawing="12345",Detail="01",Description="BODY"};
   File.WriteAllText(options.Output,"Existing draft must remain unchanged");string before=Hash(options.Output);
   try{new Engine(s=>{}).Run(options);throw new Exception("Existing draft accepted.");}
   catch(IOException ex){Require(ex.Message.Contains("will not be overwritten"),"Unexpected validation failure.");}
   Require(Hash(options.Output)==before,"Existing output was overwritten.");
  });
  var result=new{Version="0.10.0",Passed=true,Count=passed.Count,Tests=passed,Scope="Focused completion/error-path tests; no source CAD files or user drawings modified."};
  File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"completion-tests.json"),new JavaScriptSerializer().Serialize(result));
  return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
