using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;
using Hammill.MacroLauncher;

internal static class FolderTests
{
    private static void Touch(string root, string relative)
    {
        string path=Path.Combine(root,relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path,"fixture, not an executable");
    }

    private static void Reject(Action action,Action<bool,string> check,string reason)
    {
        try { action(); } catch (IOException) { check(true,reason);return; }
        catch (InvalidDataException) { check(true,reason);return; }
        check(false,reason);
    }

    // Drive the real form on the STA without displaying it over the operator.
    private static void Pump(Func<bool> done)
    {
        var watch=Stopwatch.StartNew();
        while(!done())
        {
            Application.DoEvents();
            if(watch.Elapsed.TotalSeconds>10) throw new Exception("Folder preview or save timed out.");
            System.Threading.Thread.Sleep(10);
        }
    }

    internal static void Run(string run,Action<bool,string> check)
    {
        string root=Path.Combine(run,"Folders"), local=Path.Combine(root,"Macros"), shared=Path.Combine(root,"Available");
        string next=Directory.CreateDirectory(Path.Combine(root,"New local")).FullName;
        string other=Directory.CreateDirectory(Path.Combine(root,"Other share")).FullName;
        string settings=Path.Combine(root,"settings.xml");
        foreach(string file in new[]{"BoltCircleHoles.exe","BoltCircleHoles-v1.0.exe","Turbo Callouts v1.9.exe",
            "Turbo Callouts v1.13.exe","Turbo Callouts v1.13.png","O-Ring Finder\\O-Ring Finder.exe","O-Ring Finder\\Worker.exe",
            "SketchToModels\\Compiled Executables\\SketchToModels.exe","SketchToModels\\Compiled Executables\\Worker.exe",
            "Exclude\\Never.exe","Tests\\Artifact.exe",
            ".hidden\\Private.exe","backups\\Old.exe","setup.exe","SE Macro Manager Admin v1.17.exe","Register.cmd",
            "SE Macro Manager v1.17.exe","Hammill Macro Catalog Check.exe","An add-in\\Register.cmd","An add-in\\Agent.exe"})
            Touch(local,file);
        foreach(string file in new[]{"Hammill.DimensionStyles.txt","Hammill.Subfixes.txt","normal (new design).dft"})Touch(shared,file);

        var initial=new MacroFolders(settings,root);
        initial.Save(local,shared);
        var catalog=MacroCatalog.Scan(settings,root);
        check(catalog.Entries.Count==4 && catalog.Entries.All(e=>e.Manual) && catalog.Notices.Count==0,"manual root, subfolder and Compiled Executables discovery without manifests");
        check(catalog.Entries.Single(e=>e.Key=="boltcircleholes").Path.EndsWith("BoltCircleHoles.exe"),"stable manual name beats numbered copies");
        var turbo=catalog.Entries.Single(e=>e.Key=="turbocallouts");
        check(turbo.Version=="1.13" && turbo.IconPath.EndsWith("v1.13.png"),"latest numeric manual build and companion artwork selected");
        check(!Directory.Exists(Path.Combine(local,".se-manager")),"discovery creates no installation records");
        string ribbon=Path.Combine(root,"state.xml");
        RibbonState.Update(ribbon,catalog);
        Touch(local,"Turbo Callouts v1.14.exe");
        var updated=MacroCatalog.ScanFolder(local);
        RibbonState.Update(ribbon,updated);
        check(updated.Entries.Single(e=>e.Key=="turbocallouts").CommandId==turbo.CommandId,"manual upgrades retain command identity");
        Touch(local,"Left\\Gauge.exe"); Touch(local,"Right\\Gauge.exe");
        check(MacroCatalog.ScanFolder(local).Notices.Any(n=>n.Contains("gauge")),"duplicate manual targets need an explicit selection");
        File.WriteAllText(Path.Combine(local,"HammillMacros.xml"),@"<macros><macro package='gauge' path='Right\Gauge.exe' name='Gauge Check' environments='draft'/></macros>");
        check(MacroCatalog.ScanFolder(local).Entries.Any(e=>e.Name=="Gauge Check" && e.Environments=="draft" && e.Path.EndsWith(@"Right\Gauge.exe")),"manual override chooses an eligible candidate");
        File.WriteAllText(Path.Combine(local,"HammillMacros.xml"),"<macros><macro package='gauge' enabled='false'/></macros>");
        Touch(local,"Dual Dimension Toggle.exe");
        Touch(local,"O-Ring Finder v1.1\\O-Ring Finder.exe");
        check(MacroCatalog.ScanFolder(local).Entries.Single(e=>e.Key=="oringfinder").Path.EndsWith(@"O-Ring Finder\O-Ring Finder.exe"),
            "stable manual folder wins over a numbered wrapper");
        string control=Directory.CreateDirectory(Path.Combine(local,".se-manager")).FullName;
        File.WriteAllText(Path.Combine(control,"dualdimensiontoggle.xml"),"<package version='1.9' stableCopies='1'><file path='Dual Dimension Toggle.exe'/></package>");
        Touch(local,"Duplicate\\Dual Dimension Toggle v9.1.exe");
        var saved=MacroCatalog.ScanFolder(local);
        check(saved.Entries.Count==5 && saved.Entries.Count(e=>!e.Manual)==1 && saved.Entries.Single(e=>!e.Manual).Version=="1.9","managed package wins and disabled manual family stays hidden");

        var folders=new MacroFolders(settings,root);
        string original=File.ReadAllText(settings);
        Reject(()=>folders.Save("relative",shared),check,"relative local paths rejected");
        Reject(()=>folders.Save(local,local),check,"existing managed installation cannot be used as the publish share");
        Reject(()=>folders.Save(local,control),check,"nested folders rejected");
        Reject(()=>folders.Save(Path.GetPathRoot(root),shared),check,"drive root rejected");
        Reject(()=>folders.Save(next,Path.Combine(root,"missing")),check,"changed unavailable share rejected");
        Reject(()=>folders.Save(Path.Combine(root,"missing"),shared),check,"changed unavailable local folder rejected");
        Touch(shared,".se-manager-categories.xml"); Touch(shared,"Published.exe");
        Reject(()=>folders.Save(shared,other),check,"publisher destination cannot become the manual EXE folder");
        check(MacroCatalog.ScanFolder(shared).Entries.Count==0,"shared published EXEs are not automatically exposed as manually copied macros");
        check(File.ReadAllText(settings)==original,"invalid selections do not alter settings");
        var config=XDocument.Load(settings);config.Root.Add(new XElement("extra","keep"));config.Save(settings);
        var subfix=Addin.SharedSubfixSequence(settings);
        var styles=Addin.SharedStyleSequence(settings);
        Touch(next,"Manual.exe");
        using(var form=new MacroFoldersForm(folders))
        {
            form.StartPosition=FormStartPosition.Manual; form.Location=new Point(-30000,-30000);
            form.Show();
            var list=(ListView)form.Controls.Find("MacroPreview",true).Single();
            Pump(()=>list.Items.Count==5 && form.Controls.Find("Notices",true).Single().Text.Length>0);
            check(list.Items.Cast<ListViewItem>().Any(i=>i.SubItems[2].Text=="Macro Manager") &&
                  list.Items.Cast<ListViewItem>().Any(i=>i.SubItems[2].Text=="Manual"),"preview shows installed and manual sources");
            using(var image=new Bitmap(form.Width,form.Height))
            {
                form.DrawToBitmap(image,new Rectangle(Point.Empty,form.Size));
                image.Save(Path.Combine(run,"Macro settings.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            form.Controls.Find("LocalFolder",true).Single().Text=next;
            form.Controls.Find("SharedFolder",true).Single().Text=other;
            ((Button)form.Controls.Find("Refresh",true).Single()).PerformClick();
            Pump(()=>list.Items.Count==1);
            check(list.Items[0].Text=="Manual" && MacroCatalog.ManagerFolder(settings,root)==local,"Refresh previews unsaved edits without writing");
            ((Button)form.Controls.Find("Cancel",true).Single()).PerformClick();
            check(MacroCatalog.ManagerSourceFolder(settings)==shared,"Cancel preserves paths");
        }
        using(var form=new MacroFoldersForm(folders))
        {
            form.StartPosition=FormStartPosition.Manual; form.Location=new Point(-30000,-30000);
            form.Shown+=delegate {
                form.Controls.Find("LocalFolder",true).Single().Text=next;
                form.Controls.Find("SharedFolder",true).Single().Text=other;
                ((Button)form.Controls.Find("Save",true).Single()).PerformClick();
            };
            check(form.ShowDialog()==DialogResult.OK,"Save closes the dialog successfully");
        }
        check(MacroCatalog.Scan(settings,root).Entries.Single().Name=="Manual" && File.Exists(turbo.Path),"next startup follows new local path without moving files");
        check(styles.Path==Path.Combine(other,"Hammill.DimensionStyles.txt") && subfix.Path==Path.Combine(other,"Hammill.Subfixes.txt"),"both shared paths follow the saved folder immediately");
        check((string)XDocument.Load(settings).Root.Element("extra")=="keep","folder change preserves other settings");
        Reject(()=>folders.Save(local,shared),check,"stale dialog cannot silently overwrite manager edits");
        SharedLaunch(run,root,settings,next,shared,other,check);
    }

    private static void SharedLaunch(string run,string root,string settings,string local,string shared,string other,Action<bool,string> check)
    {
        string categories=Path.Combine(shared,".se-manager-categories.xml");
        var broken=MacroCatalog.ScanFolder(shared,true);
        check(broken.Entries.Count==0 && broken.Notices.Any(n=>n.Contains("stopped")),"invalid category data stops shared discovery");
        const string xml=@"<categories>
            <package key='turbocallouts' category='Solid Edge Macros'/>
            <package key='turboholetablecallouts' category='Solid Edge Macros'/>
            <package key='solidEdgeConvert' category='Windows Programs'/>
            <package key='published' category='Windows Programs'/>
            <package key='hammillmacrolauncher' category='Solid Edge Add-ins'/>
            <package key='otheraddin' category='Solid Edge Add-ins'/>
        </categories>";
        File.WriteAllText(categories,xml);
        const string packaged=@"Turbo Callouts v1.13\Turbo Callouts v1.13.exe";
        foreach(string file in new[]{packaged,@"Turbo Callouts v1.13\Turbo Callouts.png","Turbo Callouts v1.13.exe",
            "Turbo Callouts v1.13.zip","Turbo Callouts.exe","Turbo Callouts v1.9.exe","Turbo Hole Table Callouts v0.10.zip",
            @"Turbo Callouts v1.13\Tools\Diagnostics.exe",@"Hammill-Macro-Launcher-v0.14\Hammill Macro Catalog Check.exe",
            @"Engineering\Draft\Tools\O-Ring Finder-v1.10\Compiled Executables\O-Ring Finder.exe",
            @"Engineering\Draft\Tools\O-Ring Finder-v1.10\Compiled Executables\Worker.exe",
            @"Engineering\Draft\Tools\O-Ring Finder v1.9.exe",@"Engineering\Draft\Tools\Hand Copied.exe",
            @"Engineering\Draft\eXcLuDe\Never\Nested.exe",@"Exclude\Test.exe",@"Engineering\backups\Old.exe",
            @"Engineering\.hidden\No.exe",@"Engineering\Tools\Setup.exe",@".se-publisher\transaction-old\Previous.exe",
            @"Engineering\Draft\Other Addin v1.0\Agent.exe",@"Another Addin\Register.cmd",@"Another Addin\Engine.exe",
            "SolidEdgeConvert-v1.15.exe",@"SolidEdgeConvert-v1.15\Tools\External.exe","Other Addin.exe",
            "SE Macro Manager v1.16.exe","SE Macro Manager Admin v1.16.exe","Hammill Macro Catalog Check.exe"})
            Touch(shared,file);
        var original=Directory.GetFiles(shared,"*",SearchOption.AllDirectories);
        var folders=new MacroFolders(settings,root);
        using(var closing=new MacroFoldersForm(folders))
        {
            closing.StartPosition=FormStartPosition.Manual; closing.Location=new Point(-30000,-30000);
            closing.Show();
            closing.Controls.Find("SharedFolder",true).Single().Text=shared;
            ((CheckBox)closing.Controls.Find("RunShared",true).Single()).Checked=true;
            ((Button)closing.Controls.Find("Refresh",true).Single()).PerformClick();
            closing.Close();
            Application.DoEvents();
            check(closing.IsDisposed && !new MacroFolders(settings,root).Direct,"close during shared preview discards unsaved changes");
        }
        using(var form=new MacroFoldersForm(folders))
        {
            form.StartPosition=FormStartPosition.Manual; form.Location=new Point(-30000,-30000);
            form.Show();
            var list=(ListView)form.Controls.Find("MacroPreview",true).Single();
            var direct=(CheckBox)form.Controls.Find("RunShared",true).Single();
            var install=(TextBox)form.Controls.Find("LocalFolder",true).Single();
            form.Controls.Find("SharedFolder",true).Single().Text=shared;
            direct.Checked=true;
            ((Button)form.Controls.Find("Refresh",true).Single()).PerformClick();
            Pump(()=>list.Items.Count==3 && form.Controls.Find("Notices",true).Single().Text.Length>0);
            check(!install.Enabled && list.Items.Cast<ListViewItem>().All(i=>i.SubItems[2].Text=="Shared") &&
                list.Items.Cast<ListViewItem>().Any(i=>i.SubItems[3].Text==packaged),"shared preview shows package paths and disables installation edits");
            check(MacroCatalog.Scan(settings,root).Entries.Single().Name=="Manual","preview leaves local selection untouched");
            using(var image=new Bitmap(form.Width,form.Height))
            {
                form.DrawToBitmap(image,new Rectangle(Point.Empty,form.Size));
                image.Save(Path.Combine(run,"Shared settings.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            ((Button)form.Controls.Find("Save",true).Single()).PerformClick();
            Pump(()=>form.DialogResult==DialogResult.OK);
        }
        check(new MacroFolders(settings,root).Direct && MacroCatalog.ManagerFolder(settings,root)==local &&
            MacroCatalog.ManagerSourceFolder(settings)==shared,"direct launch preserves separate manager install path");
        // Simulate the manager replacing its XML and dropping all extra fields.
        new XDocument(new XElement("settings",new XElement("source",shared),new XElement("local",local))).Save(settings);
        var active=MacroCatalog.Scan(settings,root);
        check(active.Direct && active.Entries.Count==3 && active.Entries.All(x=>x.Group=="Shared macros") &&
            active.Entries.Any(x=>x.Name=="Hand Copied"),"nested manual and published macros survive manager refresh, utilities and excluded trees stay hidden");
        check(active.Notices.Count==1 && active.Notices[0].Contains("Turbo Hole Table Callouts v0.10.zip"),"only an unextracted macro package needs a notice");
        var turbo=active.Entries.Single(x=>x.Key=="turbocallouts");
        check(turbo.Version=="1.13" && turbo.Path==Path.Combine(shared,packaged) && turbo.IconPath.EndsWith("Turbo Callouts.png"),
            "one latest button prefers extracted family folder with unversioned artwork");
        var oring=active.Entries.Single(x=>x.Key=="oringfinder");
        check(oring.Version=="1.10" && active.ResolveExecutable(oring)==oring.Path,"nested versioned wrapper beats a lower numbered EXE");
        check(active.ResolveExecutable(turbo)==turbo.Path && original.SequenceEqual(Directory.GetFiles(shared,"*",SearchOption.AllDirectories)),
            "launch resolves to the shared EXE in place without installing files");
        string state=Path.Combine(root,"shared-ribbon.xml");
        var before=RibbonState.Update(state,active);
        const string newer=@"Engineering\Draft\Turbo Callouts v1.14\Turbo Callouts v1.14.exe";
        Touch(shared,newer);
        Touch(shared,@"Engineering\Draft\Turbo Callouts v1.14\Turbo Callouts.png");
        check(active.ResolveExecutable(turbo)==Path.Combine(shared,newer),"existing shared button follows a new release between clicks");
        Touch(shared,"Turbo Callouts v1.15.zip");
        var changed=MacroCatalog.Scan(settings,root);
        check(changed.Notices.Any(n=>n.Contains("Turbo Callouts v1.15.zip")) && changed.ResolveExecutable(turbo)==Path.Combine(shared,newer),
            "newer ZIP gets a reminder and is never launched");
        check(RibbonState.Update(state,changed).Version==before.Version && changed.Entries.Single(x=>x.Key==turbo.Key).CommandId==turbo.CommandId,
            "shared file version and path changes keep the button and cached layout");
        File.WriteAllText(categories,xml.Replace("Solid Edge Macros","Windows Programs"));
        Reject(()=>active.ResolveExecutable(turbo),check,"category changes stop a stale shared button");
        File.WriteAllText(categories,xml);
        Touch(shared,@"One\Ambiguous.exe"); Touch(shared,@"Two\Ambiguous.exe");
        check(MacroCatalog.Scan(settings,root).Notices.Any(n=>n.Contains("ambiguous")),"conflicting equal shared paths require explicit choice");
        File.WriteAllText(Path.Combine(shared,"HammillMacros.xml"),@"<macros><macro package='ambiguous' path='Two\Ambiguous.exe' environments='draft'/><macro package='handcopied' enabled='false'/></macros>");
        var configured=MacroCatalog.Scan(settings,root);
        check(configured.Entries.Count==3 && configured.Entries.Any(x=>x.Environments=="draft" && x.Path.EndsWith(@"Two\Ambiguous.exe")),"shared overrides select eligible macros and hide disabled ones");
        new XDocument(new XElement("settings",new XElement("source",other),new XElement("local",local))).Save(settings);
        check(MacroCatalog.Scan(settings,root).Entries.Count==0 && MacroCatalog.Scan(settings,root).Notices.Any(n=>n.Contains("changed")),
            "a different manager source cannot redirect a trusted share silently");
        new MacroFolders(settings,root).Save(local,other);
        check(MacroCatalog.Scan(settings,root).Entries.Single().Name=="Manual","turning shared launch off restores local discovery");
        new MacroFolders(settings,root).Save(shared,shared);
        check(MacroCatalog.Scan(settings,root).Direct && MacroCatalog.ManagerFolder(settings,root)==local,
            "choosing the share in both boxes runs shared with a separate local destination");
        Reject(()=>new MacroFolders(settings,root).Save(local,Path.GetPathRoot(root),true),check,"shared launch refuses a whole drive");
        Reject(()=>new MacroFolders(settings,root).Save(local,Path.Combine(root,"offline"),true),check,"offline shares cannot be newly selected");
        string probe=Directory.CreateDirectory(Path.Combine(shared,@"Engineering\Draft\Launch Probe v1.0")).FullName;
        string executable=Path.Combine(probe,"Launch Probe v1.0.exe");
        File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LaunchProbe.exe"),executable);
        File.WriteAllText(Path.Combine(probe,"Probe.txt"),"shared companion");
        var launchCatalog=MacroCatalog.Scan(settings,root);
        var start=Addin.MacroStartInfo(launchCatalog,launchCatalog.Entries.Single(x=>x.Key=="launchprobe"));
        check(start.FileName==executable && start.WorkingDirectory==probe && !start.UseShellExecute,
            "shared start targets the nested EXE directly");
        using(var process=Process.Start(start))
            check(process.WaitForExit(10000) && process.ExitCode==0,"test macro runs in place and reads a companion file by relative path");
        string offline=Path.Combine(root,"Offline");
        Directory.Move(shared,offline);
        try { Reject(()=>launchCatalog.ResolveExecutable(turbo),check,"disconnected share never falls back to a local executable"); }
        finally { Directory.Move(offline,shared); }
    }
}
