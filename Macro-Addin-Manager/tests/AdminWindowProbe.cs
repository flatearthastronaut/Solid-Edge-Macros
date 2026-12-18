using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;

// Load the shipped manager in separate processes. Only the settings path
// differs from production, so no operator preferences or live shares are used.
internal static class AdminWindowProbe
{
    static string name="SE Macro Manager Admin v2.0.exe";
    static Process Start(string path)
    {
        return Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"\""+path+"\"")
            {UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
    }
    static void Wait(Func<bool> done,string message)
    {
        var elapsed=Stopwatch.StartNew();
        while(!done())
        {
            if(elapsed.ElapsedMilliseconds>30000)throw new Exception(message);
            Thread.Sleep(50);
        }
    }
    static void Exercise(string folder,bool duplicate)
    {
        string ready=Path.Combine(folder,"ready"),stop=Path.Combine(folder,"stop");
        using(var primary=Start(folder))
        {
            try
            {
                Wait(()=>File.Exists(ready) || primary.HasExited,"Window did not load");
                if(primary.HasExited)throw new Exception("Primary instance failed or another Admin is already running.");
                if(duplicate)
                {
                    using(var second=Start(folder))
                        if(!second.WaitForExit(7000) || second.ExitCode!=0)throw new Exception("Duplicate instance did not exit.");
                    Wait(()=>File.Exists(Path.Combine(folder,"restored")),"Minimized primary window was not restored.");
                }
            }
            finally
            {
                File.WriteAllText(stop,"close");
                if(!primary.WaitForExit(30000) || primary.ExitCode!=0)throw new Exception("Admin could not close cleanly.");
            }
        }
        File.Delete(ready);File.Delete(stop);
    }

    static void Window(string folder)
    {
        var release=Assembly.LoadFrom(Path.Combine(folder,name));
        if(release.GetName().Version!=new Version(2,0,0,0))throw new Exception("Unexpected packaged version.");
        var method=release.GetType("CoopManager.Program").GetMethod("RunAdmin",BindingFlags.NonPublic|BindingFlags.Static);
        var timer=new System.Windows.Forms.Timer{Interval=75};
        var timeout=Stopwatch.StartNew();
        bool shown=false,restored=false;
        Form form=null;
        timer.Tick+=delegate{
            if(form==null && Application.OpenForms.Count!=0)form=Application.OpenForms[0];
            if(form==null)return;
            if(!shown)
            {
                // Changing ShowInTaskbar after Show recreates the handle
                // being tested. Keep it intact for the restore event.
                form.Opacity=0;
                if(!form.Text.Contains("v2.0"))throw new Exception("Unexpected window.");
                form.WindowState=FormWindowState.Minimized;
                File.WriteAllText(Path.Combine(folder,"ready"),form.Text);
                shown=true;
            }
            else if(!restored && form.WindowState==FormWindowState.Normal)
            {
                File.WriteAllText(Path.Combine(folder,"restored"),form.Text);
                restored=true;
            }
            if(File.Exists(Path.Combine(folder,"stop")) || timeout.ElapsedMilliseconds>45000)form.Close();
        };
        EventHandler start=delegate{if(!timer.Enabled)timer.Start();};
        Application.Idle+=start;
        try {method.Invoke(null,new object[]{Path.Combine(folder,"settings.xml")});}
        finally {Application.Idle-=start;timer.Dispose();}
    }

    [STAThread] static int Main(string[] args)
    {
        try
        {
            if(args.Length==1){Window(args[0]);return 0;}
            string root=Path.GetFullPath(Path.Combine("tests","work","ui-"+Guid.NewGuid().ToString("N").Substring(0,8)));
            var builds=Directory.CreateDirectory(Path.Combine(root,"builds"));
            var share=Directory.CreateDirectory(Path.Combine(root,"share"));
            new XDocument(new XElement("settings",new XElement("source",builds.FullName),new XElement("local",share.FullName))).Save(Path.Combine(root,"settings.xml"));
            string package=Path.Combine("Compiled Executables",name),exe=Path.Combine(root,name);
            File.Copy(package,exe);
            Exercise(root,true);
            File.Copy(package,exe+".next");
            File.Replace(exe+".next",exe,null);
            Exercise(root,false);
            Console.WriteLine("PASS packaged Admin duplicate launch, window restore, close, EXE replacement and relaunch.");
            return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error);return 1;}
    }
}
