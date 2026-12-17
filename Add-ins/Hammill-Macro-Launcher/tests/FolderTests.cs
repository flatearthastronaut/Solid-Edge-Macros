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
            "SketchToModels\\Compiled Executables\\SketchToModels.exe","Exclude\\Never.exe","Tests\\Artifact.exe",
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
        Reject(()=>folders.Save(local,local),check,"same folders rejected");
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
    }
}
