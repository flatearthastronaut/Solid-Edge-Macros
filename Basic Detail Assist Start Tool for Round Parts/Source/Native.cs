using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace BasicDetailAssist {
 public static class N {
  public static object Get(object o,string n,params object[] a){return o.GetType().InvokeMember(n,BindingFlags.GetProperty|BindingFlags.OptionalParamBinding,null,o,a);}
  public static void Set(object o,string n,object v){o.GetType().InvokeMember(n,BindingFlags.SetProperty|BindingFlags.OptionalParamBinding,null,o,new[]{v});}
  public static object Call(object o,string n,params object[] a){return o.GetType().InvokeMember(n,BindingFlags.InvokeMethod|BindingFlags.OptionalParamBinding,null,o,a);}
  public static object Item(object o,int i){return o.GetType().InvokeMember("Item",BindingFlags.GetProperty|BindingFlags.InvokeMethod|BindingFlags.OptionalParamBinding,null,o,new object[]{i});}
  public static int Count(object o){return Convert.ToInt32(Get(o,"Count"));}
  public static object[] Out(object o,string n,object[] a,params int[] ix){var pm=new ParameterModifier(a.Length);foreach(int i in ix)pm[i]=true;o.GetType().InvokeMember(n,BindingFlags.InvokeMethod|BindingFlags.OptionalParamBinding,null,o,a,new[]{pm},null,null);return a;}
  public static double[] Point(object o,string n){return Out(o,n,new object[]{0.0,0.0},0,1).Select(Convert.ToDouble).ToArray();}
  public static double[] Range(object o){return Out(o,"Range",new object[]{0.0,0.0,0.0,0.0},0,1,2,3).Select(Convert.ToDouble).ToArray();}
  public static double[] Sheet(object v,double x,double y){var a=Out(v,"ViewToSheet",new object[]{x,y,0.0,0.0},2,3);return new[]{Convert.ToDouble(a[2]),Convert.ToDouble(a[3])};}
  public static double[] KP(object o,int i){var a=Out(o,"GetKeyPoint",new object[]{i,0.0,0.0,0.0,0,0},1,2,3,4,5);return new[]{Convert.ToDouble(a[1]),Convert.ToDouble(a[2])};}
  public static object TryGet(object o,string n,object fallback){try{return Get(o,n);}catch{return fallback;}}
  public static string Name(object o){return Convert.ToString(TryGet(o,"Name",""));}
  public static string Error(Exception e){while(e.InnerException!=null)e=e.InnerException;return e.Message;}
  public static object Ref(object o){return Get(o,"Reference");}
 }
 [ComImport,Guid("00000016-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IOleMessageFilter {
  [PreserveSig]int HandleInComingCall(int type,IntPtr caller,int tick,IntPtr info);
  [PreserveSig]int RetryRejectedCall(IntPtr callee,int tick,int reject);
  [PreserveSig]int MessagePending(IntPtr callee,int tick,int pending);
 }
 public sealed class OleFilter:IOleMessageFilter,IDisposable {
  [DllImport("ole32.dll")]static extern int CoRegisterMessageFilter(IOleMessageFilter next,out IOleMessageFilter prev);
  IOleMessageFilter previous; public OleFilter(){CoRegisterMessageFilter(this,out previous);}
  public int HandleInComingCall(int t,IntPtr c,int k,IntPtr i){return 0;}
  public int RetryRejectedCall(IntPtr c,int t,int r){return r==2&&t<30000?150:-1;}
  public int MessagePending(IntPtr c,int t,int p){return 2;}
  public void Dispose(){IOleMessageFilter old;CoRegisterMessageFilter(previous,out old);}
 }
}
