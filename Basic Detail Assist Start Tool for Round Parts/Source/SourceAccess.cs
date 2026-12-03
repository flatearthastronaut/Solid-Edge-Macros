using System;
using DetailAssistReader;

namespace BasicDetailAssist {
 // Saving a draft can also cause Solid Edge to save a writable linked part.
 // Hold native read-only access while the starter owns the drawing operation.
 internal sealed class SourceAccess : IDisposable {
  readonly object part;
  readonly bool originallyReadOnly;
  bool changed;
  internal SourceAccess(object application,string path) {
   var documents=N.Get(application,"Documents");
   for(int i=1;i<=N.Count(documents);i++){
    var candidate=N.Item(documents,i);
    if(String.Equals(Convert.ToString(N.TryGet(candidate,"FullName","")),path,StringComparison.OrdinalIgnoreCase)){
     part=candidate;break;
    }
   }
   if(part==null){
    uint pid;ContextPrompt.GetWindowThreadProcessId(new IntPtr(Convert.ToInt64(N.Get(application,"hWnd"))),out pid);
    using(var prompt=new ContextPrompt(pid,path,null))part=N.Call(documents,"Open",path);
   }
   originallyReadOnly=ReadOnly;
   Protect();
  }
  bool ReadOnly { get { return Convert.ToBoolean(N.Get(part,"ReadOnly")); } }
  internal void Protect() {
   if(ReadOnly)return;
   if(Convert.ToBoolean(N.Get(part,"Dirty")))throw new InvalidOperationException("Save the part in Solid Edge before starting or resuming the drawing.");
   N.Out(part,"SeekReadOnlyAccess",new object[]{false},0);
   if(!ReadOnly)throw new InvalidOperationException("Solid Edge could not obtain read-only access to the source part.");
   changed=!originallyReadOnly;
  }
  internal void AllowEdit() {
   if(!changed)return;
   N.Out(part,"SeekWriteAccess",new object[]{false},0);
   if(ReadOnly)throw new InvalidOperationException("Solid Edge could not restore write access to the source part.");
   changed=false;
  }
  public void Dispose(){AllowEdit();}
 }
}
