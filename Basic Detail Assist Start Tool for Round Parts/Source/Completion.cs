using System;

namespace BasicDetailAssist {
 public static class Completion {
  public const string SourceChangeWarning="Source-file change detected. The drawing was saved and native-link checks passed. The file comparison cannot identify whether geometry changed.";

  // Called only after native view and annotation audits pass. Save and hash-read
  // errors propagate to the existing stop handler; a differing hash is advisory.
  public static void SaveAndCheckSource(Report report,Action saveDrawing,Func<string> readSourceHash){
   saveDrawing();
   report.DrawingSaved=true;
   CheckSavedSource(report,readSourceHash);
  }
  public static void CheckSavedSource(Report report,Func<string> readSourceHash){
   RecordSourceHash(report,readSourceHash);
   report.CompletionStatus=report.SourceUnchanged?"Completed":"Completed with warning";
  }
  public static void RecordSourceHash(Report report,Func<string> readSourceHash){
   report.ModelHashAfter=readSourceHash();
   report.SourceUnchanged=String.Equals(report.ModelHashAfter,report.ModelHashBefore,StringComparison.Ordinal);
   if(!report.SourceUnchanged)report.Notes.Add(SourceChangeWarning);
  }

  public static string Summary(Report report){
   if(report.CompletionStatus=="Stopped at review")
    return "Stopped at stage "+report.LastSavedStage+". Drawing saved at "+report.Output;
   return report.CompletionStatus+". Drawing saved: "+report.Dimensions+" linked dimensions, "+report.BlankCallouts+" blank callouts.\r\n"+report.Output;
  }
 }
}
