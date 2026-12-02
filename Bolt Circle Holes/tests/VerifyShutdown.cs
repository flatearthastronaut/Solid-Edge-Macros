using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using BoltCircleHoles;
using Part=SolidEdge.Part.Interop;
using SE=SolidEdge.Framework.Interop;

partial class VerifyHoleOptions
{
    // Each child runs the release's normal message loop in its own process. Supplying
    // its private application avoids selecting an operator's part from the global ROT.
    static int RunShutdownCase(string scenario)
    {
        string folder=AppDomain.CurrentDomain.BaseDirectory;
        string path=Path.Combine(folder,scenario+".par");
        SE.Application owned=null;
        Part.PartDocument part=null;
        uint pid=0;
        Exception setupError=null;
        try
        {
            var existing=Process.GetProcessesByName("Edge");
            var app=(SE.Application)Activator.CreateInstance(Type.GetTypeFromProgID("SolidEdge.Application",true));
            GetWindowThreadProcessId(new IntPtr(app.hWnd),out pid);
            foreach(var process in existing)if(process.Id==pid)throw new Exception("Expected a private Solid Edge process.");
            if(app.Documents.Count!=0)throw new Exception("Expected an empty Solid Edge session.");
            owned=app;app.Visible=true;app.DisplayAlerts=false;
            part=OpenScratch(app,path);
            int selectCommand=app.GetActiveCommand();
            EventHandler setup=null;
            setup=delegate
            {
                Application.Idle-=setup;
                var form=Application.OpenForms[0];
                try
                {
                    if(form.Controls["part"].Text!="Part: "+part.Name)throw new Exception("Unexpected macro document.");
                    if(scenario=="log")
                    {
                        ((Button)form.Controls["log"]).PerformClick();
                        if(Application.OpenForms.Count!=2)throw new Exception("Log viewer did not open.");
                    }
                    else if(scenario=="pick")
                    {
                        ((RadioButton)form.Controls["single"]).PerformClick();
                        ((Button)form.Controls["place"]).PerformClick();
                        if(form.Controls["close"].Text!="Back")throw new Exception("Face selection did not start.");
                    }
                    else
                    {
                        var model=part.Models.Item(1);double z;
                        var face=VerifyNativeThreads.EndFace(model,true,out z);
                        var center=new[]{.017,.023,z};
                        var hole=(Part.Hole)HoleEngine.Create(part,model,face,center,HoleSize.NewSimpleHole(),false,1);
                        app.DisplayAlerts=true;
                        form.GetType().GetMethod("EditSingleHole",BindingFlags.Instance|BindingFlags.NonPublic)
                            .Invoke(form,new object[]{hole,center});
                        if(FindWindowInSession(pid,"Hole Options")==IntPtr.Zero || form.WindowState!=FormWindowState.Minimized)
                            throw new Exception("Single Hole did not enter Hole Options with the macro minimized.");
                    }
                    File.WriteAllText(Path.Combine(folder,scenario+".ready"),form.Controls["close"].Handle.ToInt64().ToString());
                }
                catch(Exception ex){setupError=ex;form.Close();}
            };
            Application.Idle+=setup;
            var program=typeof(HoleEngine).Assembly.GetType("BoltCircleHoles.Program",true);
            var result=(int)program.GetMethod("Run",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,new object[]{new string[0],app});
            if(setupError!=null)throw setupError;
            if(result!=0)throw new Exception("Macro exit code "+result);
            if(scenario=="pick" && app.GetActiveCommand()!=selectCommand)throw new Exception("Left the face-pick command active.");
            if(scenario=="options" && FindWindowInSession(pid,"Hole Options")==IntPtr.Zero)throw new Exception("Closed Solid Edge's dialog.");
            File.WriteAllText(Path.Combine(folder,scenario+".closed"),"released");
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally
        {
            if(owned!=null)
            {
                var dialog=FindWindowInSession(pid,"Hole Options");
                if(dialog!=IntPtr.Zero){Click(dialog,2);WaitUntil(delegate{return !IsWindowVisible(dialog);});}
                owned.DisplayAlerts=false;
                if(part!=null){owned.AbortCommand(false);part.Close(false);}
                if(owned.Documents.Count==0)owned.Quit();
            }
        }
    }

    static bool VerifyShutdown()
    {
        string tests=AppDomain.CurrentDomain.BaseDirectory;
        string folder=Path.Combine(tests,".verify-shutdown-"+Guid.NewGuid().ToString("N"));
        string source=Path.Combine(tests,"..","Compiled Executables","BoltCircleHoles-v1.0.exe");
        string binary=Path.Combine(folder,Path.GetFileName(source));
        string runner=Path.Combine(folder,"VerifyHoleOptions.exe");
        try
        {
            Mutex existing;
            if(Mutex.TryOpenExisting("Local\\SolidEdgeBoltCircleHoles",out existing))
            {
                existing.Dispose();throw new Exception("An interactive macro is already running.");
            }
            Directory.CreateDirectory(folder);
            File.Copy(Path.Combine(tests,"..","C'bore Chart.xls"),Path.Combine(folder,"C'bore Chart.xls"));
            File.Copy(Assembly.GetExecutingAssembly().Location,runner);
            foreach(var scenario in new[]{"log","pick","options"})
            {
                File.Copy(source,binary);
                using(var child=Process.Start(new ProcessStartInfo(runner,"--macro-window "+scenario){UseShellExecute=false,CreateNoWindow=true}))
                {
                    try
                    {
                        var timer=Stopwatch.StartNew();
                        string ready=Path.Combine(folder,scenario+".ready");
                        while(!File.Exists(ready) && !child.HasExited && timer.ElapsedMilliseconds<90000)Thread.Sleep(50);
                        if(!File.Exists(ready))throw new Exception("Private macro failed to prepare "+scenario);
                        var window=FindWindowInSession((uint)child.Id,"Bolt Circle Holes v1.0");
                        if(window==IntPtr.Zero)throw new Exception("Could not find the private macro window.");
                        if(scenario=="log")
                        {
                            // This is the actual distribution EXE, launched while the first window is open.
                            using(var duplicate=Process.Start(new ProcessStartInfo(binary){UseShellExecute=false}))
                            {
                                if(!duplicate.WaitForExit(5000)){duplicate.Kill();throw new Exception("Duplicate macro stayed open.");}
                                if(duplicate.ExitCode!=0 || child.HasExited)throw new Exception("Duplicate launch affected the primary macro.");
                            }
                            // UI Automation also exposes a title-bar control named Close.
                            // Click the WinForms footer button identified by the test process.
                            var close=new IntPtr(Int64.Parse(File.ReadAllText(ready)));
                            uint buttonOwner;GetWindowThreadProcessId(close,out buttonOwner);
                            if(buttonOwner!=(uint)child.Id)throw new Exception("Close button owner mismatch.");
                            timer.Restart();
                            if(!PostMessage(close,0x00F5,IntPtr.Zero,IntPtr.Zero))throw new Exception("Could not click Close.");
                        }
                        else {timer.Restart();PostMessage(window,0x0010,IntPtr.Zero,IntPtr.Zero);}
                        string closed=Path.Combine(folder,scenario+".closed");
                        while(!File.Exists(closed) && !child.HasExited && timer.ElapsedMilliseconds<8000)Thread.Sleep(25);
                        if(!File.Exists(closed))throw new Exception("Macro shutdown timed out: "+scenario);
                        long elapsed=timer.ElapsedMilliseconds;
                        if(!child.WaitForExit(30000) || child.ExitCode!=0)throw new Exception("Fixture process did not exit cleanly.");
                        File.Delete(binary);
                        Console.WriteLine("PASS SHUTDOWN {0}: macro closed in {1} ms; process exited and release executable was deletable.",scenario,elapsed);
                    }
                    finally
                    {
                        if(!child.HasExited)
                        {
                            var active=FindWindowInSession((uint)child.Id,"Bolt Circle Holes v1.0");
                            if(active!=IntPtr.Zero)PostMessage(active,0x0010,IntPtr.Zero,IntPtr.Zero);
                            child.WaitForExit(30000);
                        }
                    }
                }
            }
            return true;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return false;}
        finally
        {
            if(Directory.Exists(folder) && Path.GetDirectoryName(folder)==tests.TrimEnd('\\'))
                Directory.Delete(folder,true);
        }
    }
}
