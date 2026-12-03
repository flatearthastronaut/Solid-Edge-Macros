using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices;

namespace DetailAssistReader {
 // Active only during Documents.Open for one .par in the connected Solid Edge
 // process. This handles the observed context-assembly question, never general alerts.
 public sealed class ContextPrompt:IDisposable {
  delegate bool EnumProc(IntPtr window,IntPtr parameter);
  [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc callback,IntPtr parameter);
  [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr parent,EnumProc callback,IntPtr parameter);
  [DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder text,int max);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
  [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr window);
  [DllImport("user32.dll")]static extern IntPtr GetDlgItem(IntPtr window,int id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageTimeoutW")]
  static extern IntPtr GetText(IntPtr window,uint message,IntPtr capacity,StringBuilder text,uint flags,uint timeout,out IntPtr result);
  [DllImport("user32.dll",SetLastError=true)]static extern bool PostMessage(IntPtr window,uint message,IntPtr wParam,IntPtr lParam);
  readonly ManualResetEvent end=new ManualResetEvent(false);readonly object gate=new object();
  Thread worker;bool disposed;uint pid;string part;Action<string> log;
  public static bool Matches(string message,string expectedPart) {
   if(String.IsNullOrWhiteSpace(expectedPart)||!expectedPart.EndsWith(".par",StringComparison.OrdinalIgnoreCase))return false;
   string name=Path.GetFileNameWithoutExtension(expectedPart);
   string text=Regex.Replace(message??"",@"\s+"," ").Trim();
   return Regex.IsMatch(text,@"^The requested component in "+Regex.Escape(name)+@"(?:\.par)? was designed in the context of the assembly in .+\. Do you want to open this assembly\?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  }
  public static bool Eligible(uint connectedProcess,uint dialogProcess,string dialogClass,string title,string message,string expectedPart,string noText) {
   return connectedProcess!=0&&connectedProcess==dialogProcess&&dialogClass=="#32770"&&title.StartsWith("Solid Edge",StringComparison.OrdinalIgnoreCase)&&noText.Replace("&","").Trim().Equals("No",StringComparison.OrdinalIgnoreCase)&&Matches(message,expectedPart);
  }
  static string Class(IntPtr window){var b=new StringBuilder(256);GetClassName(window,b,b.Capacity);return b.ToString();}
  static string Text(IntPtr window){var b=new StringBuilder(4096);IntPtr result;GetText(window,0x000D,new IntPtr(b.Capacity),b,2,100,out result);return b.ToString();}
  public ContextPrompt(uint process,string path,Action<string> record) {
   pid=process;part=path;log=record??(s=>{});
   if(Environment.OSVersion.Platform!=PlatformID.Win32NT||pid==0||!path.EndsWith(".par",StringComparison.OrdinalIgnoreCase))return;
   worker=new Thread(Watch){IsBackground=true,Name="Detail Assist context prompt"};worker.Start();
  }
  void Watch(){
   var sent=new System.Collections.Generic.HashSet<IntPtr>();
   try{while(!end.WaitOne(200)){
    EnumWindows((dialog,p)=>{
     if(end.WaitOne(0))return false;
     uint process;GetWindowThreadProcessId(dialog,out process);
     if(process!=pid||!IsWindowVisible(dialog)||Class(dialog)!="#32770"||sent.Contains(dialog))return true;
     IntPtr no=GetDlgItem(dialog,7);if(no==IntPtr.Zero||!IsWindowVisible(no)||!IsWindowEnabled(no)||Class(no)!="Button")return true;
     var text=new StringBuilder();EnumChildWindows(dialog,(child,q)=>{if(Class(child)=="Static")text.Append(Text(child)).Append(' ');return !end.WaitOne(0);},IntPtr.Zero);
     if(!Eligible(pid,process,Class(dialog),Text(dialog),text.ToString(),part,Text(no)))return true;
     lock(gate){if(disposed)return false;
      // WM_COMMAND / BN_CLICKED for this verified dialog's IDNO button.
      if(PostMessage(dialog,0x0111,new IntPtr(7),no)){sent.Add(dialog);log("Sent No to the context-assembly prompt for "+Path.GetFileName(part)+".");}
     }
     return true;
    },IntPtr.Zero);
   }}catch(Exception e){lock(gate){if(!disposed)log("Automatic context prompt handling stopped: "+e.Message+". Answer this specific prompt No manually.");}}
  }
  public void Dispose(){lock(gate){disposed=true;end.Set();}if(worker==null||worker.Join(2000))end.Dispose();}
 }
}
