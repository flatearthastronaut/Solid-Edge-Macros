using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using BoltCircleHoles;
using Part=SolidEdge.Part.Interop;
using SE=SolidEdge.Framework.Interop;

partial class VerifyHoleOptions
{
    [STAThread] static int Main(string[] args)
    {
        if(args.Length==2 && args[0]=="--macro-window")return RunShutdownCase(args[1]);
        if(Array.IndexOf(args,"--verify-shutdown")>=0 && !VerifyShutdown())return 1;
        var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"hole-options-"+Guid.NewGuid().ToString("N")+".par");
        SE.Application owned=null;
        Part.PartDocument part=null;
        uint pid=0;
        try
        {
            var existing=Process.GetProcessesByName("Edge");
            var app=(SE.Application)Activator.CreateInstance(Type.GetTypeFromProgID("SolidEdge.Application",true));
            GetWindowThreadProcessId(new IntPtr(app.hWnd),out pid);
            foreach(var process in existing)if(process.Id==pid)throw new Exception("A separate Solid Edge instance is required.");
            if(app.Documents.Count!=0)throw new Exception("Expected a new, empty Solid Edge session.");
            owned=app;app.Visible=true;app.DisplayAlerts=false;
            part=OpenScratch(app,path);

            // Create both holes in the open part, with no save or reopen between
            // placing the target and invoking the same handoff as the popup.
            var model=part.Models.Item(1);
            double z;
            var face=VerifyNativeThreads.EndFace(model,true,out z);
            HoleEngine.Create(part,model,face,new[]{-.015,-.022,z},HoleSize.NewSimpleHole(),false,1);
            face=VerifyNativeThreads.EndFace(model,true,out z);
            bool dismissToolbar=Array.IndexOf(args,"--dismiss-toolbar")>=0;
            var center=dismissToolbar ? new[]{.017,.023,z} : new[]{.0103763073773088,.0240952357176423,z};
            var placement=app.CreateCommand(2);
            placement.Start();
            placement.Done=true;
            var hole=(Part.Hole)HoleEngine.Create(part,model,face,center,HoleSize.NewSimpleHole(),false,1);
            var name=hole.Name;
            app.DisplayAlerts=true;
            if(dismissToolbar)
                OpenWithFirstToolbarDismissed(app,part,hole,center,pid);
            else HoleEditor.Open(app,part,hole,center);
            var dialog=Wait(delegate{return FindWindowInSession(pid,"Hole Options");});
            if(dialog==IntPtr.Zero)throw new Exception("The native Hole Options dialog did not open.");
            var diameter=Field(dialog,1654);
            var depth=Field(dialog,1685);
            Console.WriteLine("Native Hole Options opened. Diameter "+diameter.Current.Value+", depth "+depth.Current.Value);
            // The native distance combo commits typed input when focus leaves its
            // edit control. Exercise the same path as typing a new inch diameter.
            var diameterEdit=GetDlgItem(GetDlgItem(dialog,1654),1001);
            AutomationElement.FromHandle(diameterEdit).SetFocus();
            SendMessage(diameterEdit,0x00B1,IntPtr.Zero,new IntPtr(-1));
            foreach(char c in "0.375")SendMessage(diameterEdit,0x0102,new IntPtr(c),IntPtr.Zero);
            AutomationElement.FromHandle(GetDlgItem(GetDlgItem(dialog,1685),1001)).SetFocus();
            Console.WriteLine("Entered diameter "+diameter.Current.Value);
            Click(dialog,1);
            if(!WaitUntil(delegate{return !IsWindowVisible(dialog);}))throw new Exception("Hole Options remained open after OK.");
            var finish=Wait(delegate{return FinishButton(pid);});
            if(finish==IntPtr.Zero)throw new Exception("Missing Finish button on the Hole command bar.");
            PostMessage(finish,0x00F5,IntPtr.Zero,IntPtr.Zero);
            if(!WaitUntil(delegate{return !IsWindowVisible(finish);}))throw new Exception("Hole edit did not finish.");
            app.DoIdle();
            hole=model.Holes.Item(2);
            VerifyNativeThreads.VerifySingleHolePlacement(hole,center);
            if(model.Holes.Count!=2 || model.Patterns.Count!=0 || hole.Name!=name ||
                Math.Abs(((Part.HoleData)model.Holes.Item(1).HoleData).HoleDiameter-.250*.0254)>1e-9 ||
                Math.Abs(((Part.HoleData)hole.HoleData).HoleDiameter-.375*.0254)>1e-9 ||
                Math.Abs(hole.Depth-.50*.0254)>1e-9)
                throw new Exception("Editing the new hole did not preserve the expected features and placement.");
            Console.WriteLine("PASS: native dialog changed only the newly placed Single Hole to .375 in and retained its .50 in depth and constrained center.");
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally
        {
            if(owned!=null)
            {
                var modal=FindWindowInSession(pid,"Hole Options");
                if(modal!=IntPtr.Zero){Click(modal,2);WaitUntil(delegate{return !IsWindowVisible(modal);});}
                owned.DisplayAlerts=false;
                if(part!=null && Object.Equals(owned.ActiveDocument,part))
                {
                    owned.AbortCommand(false);part.Close(false);
                }
                if(owned.Documents.Count==0)owned.Quit();
            }
            if(File.Exists(path))File.Delete(path);
        }
    }

    static Part.PartDocument OpenScratch(SE.Application app,string path)
    {
        var part=(Part.PartDocument)app.Documents.Add("SolidEdge.PartDocument");
        part.ModelingMode=Part.ModelingModeConstants.seModelingModeOrdered;
        Part.RefPlane xy=null;
        for(int i=1;i<=3;i++)
        {
            var plane=part.RefPlanes.Item(i);
            Array normal=new double[3];plane.GetNormal(ref normal);
            if(Math.Abs(HoleEngine.Vector(normal)[2])>.99){xy=plane;break;}
        }
        var profile=part.ProfileSets.Add().Profiles.Add(xy);
        profile.Circles2d.AddByCenterRadius(0,0,.05);
        if(profile.End(Part.ProfileValidationType.igProfileClosed)!=0)throw new Exception("Invalid base profile.");
        Array profiles=new object[]{profile};
        part.Models.AddFiniteExtrudedProtrusion(1,ref profiles,Part.FeaturePropertyConstants.igSymmetric,.10);
        part.SaveAs(path);part.Close(false);
        part=(Part.PartDocument)app.Documents.Open(path);part.Activate();
        var window=(SE.Window)app.ActiveWindow;
        window.View.Fit();window.View.Update();
        return part;
    }

    // Inspect and change only controls within the isolated instance.
    static void OpenWithFirstToolbarDismissed(SE.Application app,Part.PartDocument part,Part.Hole hole,double[] center,uint pid)
    {
        // Hide the first native QuickBar as soon as it appears. This exercises
        // recovery from a real disappearing window while retaining the seed.
        bool dismissed=false;
        using(var stop=new ManualResetEvent(false))
        {
            var watcher=new Thread(delegate(){
                while(!stop.WaitOne(2))
                {
                    IntPtr toolbar=IntPtr.Zero;
                    EnumWindows(delegate(IntPtr win,IntPtr u){
                        if(!OwnedVisible(win,pid))return true;
                        var name=new StringBuilder(80);GetClassName(win,name,name.Capacity);
                        if(name.ToString()!="XTPToolBar")return true;
                        toolbar=win;return false;
                    },IntPtr.Zero);
                    if(toolbar!=IntPtr.Zero && ShowWindowAsync(toolbar,0))
                    {
                        dismissed=WaitUntil(delegate{return !IsWindowVisible(toolbar);});
                        return;
                    }
                }
            });
            watcher.Start();
            try{HoleEditor.Open(app,part,hole,center);}
            finally{stop.Set();watcher.Join();Console.WriteLine("First scratch toolbar dismissed: "+dismissed);}
        }
        if(!dismissed)throw new Exception("The first scratch feature toolbar was not dismissed during the test.");
        Console.WriteLine("PASS: recovered after the first Edit Definition toolbar disappeared.");
    }

    static ValuePattern Field(IntPtr dialog,int id)
    {
        var edit=GetDlgItem(GetDlgItem(dialog,id),1001);
        return (ValuePattern)AutomationElement.FromHandle(edit).GetCurrentPattern(ValuePattern.Pattern);
    }
    static void Click(IntPtr dialog,int id)
    {
        PostMessage(GetDlgItem(dialog,id),0x00F5,IntPtr.Zero,IntPtr.Zero);
    }
    static IntPtr FinishButton(uint pid)
    {
        IntPtr result=IntPtr.Zero;
        EnumWindows(delegate(IntPtr top,IntPtr unused){
            if(!OwnedVisible(top,pid))return true;
            EnumChildWindows(top,delegate(IntPtr child,IntPtr unused2){
                if(IsWindowVisible(child) && GetDlgCtrlID(child)==1159 && Caption(child)=="Finish"){result=child;return false;}
                return true;
            },IntPtr.Zero);
            return result==IntPtr.Zero;
        },IntPtr.Zero);
        return result;
    }
    static IntPtr FindWindowInSession(uint pid,string name)
    {
        IntPtr result=IntPtr.Zero;
        EnumWindows(delegate(IntPtr win,IntPtr u){
            if(OwnedVisible(win,pid) && Caption(win)==name){result=win;return false;}return true;
        },IntPtr.Zero);
        return result;
    }
    static bool OwnedVisible(IntPtr h,uint pid){uint p;GetWindowThreadProcessId(h,out p);return p==pid && IsWindowVisible(h);}
    static string Caption(IntPtr h){var b=new StringBuilder(160);GetWindowText(h,b,b.Capacity);return b.ToString();}
    static IntPtr Wait(Func<IntPtr> query)
    {
        IntPtr result=IntPtr.Zero;WaitUntil(delegate{result=query();return result!=IntPtr.Zero;});return result;
    }
    static bool WaitUntil(Func<bool> check)
    {
        var elapsed=Stopwatch.StartNew();
        while(!check()){if(elapsed.ElapsedMilliseconds>=4000)return false;Thread.Sleep(50);}return true;
    }
    delegate bool Visitor(IntPtr h,IntPtr u);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visit,IntPtr u);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,Visitor visit,IntPtr u);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int command);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr h,int id);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
}
