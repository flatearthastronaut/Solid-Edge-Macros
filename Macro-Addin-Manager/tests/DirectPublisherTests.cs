using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;
using CoopManager;

internal static partial class Tests
{
    static Entry DirectRow(string builds,string shared,string key)
    {
        return DirectPublisher.Compare(builds,shared,CategoryPreferences.ReadShared(shared)).Single(x=>x.PackageKey==key);
    }
    static string[] History(string shared)
    {
        return Directory.GetFiles(Path.Combine(shared,".se-publisher","Archive"),"*",SearchOption.AllDirectories);
    }
    static void DirectPublisherCases()
    {
        Case("v2-release-and-archive",(s,l)=>{
            string output=Path.Combine(s,"Tool","Compiled Executables");
            Zip(Path.Combine(output,"Tool v1.9.zip"),"Tool v1.9.exe","readme.md","Exclude/Never.exe");
            Zip(Path.Combine(output,"Tool v1.10.zip"),"Tool v1.10/Tool v1.10.exe","Tool v1.10/Tool v1.10.exe.config",
                "Tool v1.10/Tool v1.10.exe.manifest","Tool v1.10/lib/Runtime.dll","Tool v1.10/Tool.ico","Tool v1.10/Source.cs",
                "Tool v1.10/Worker.exe","Tool v1.10/Tool.pdb","Tool v1.10/old.zip","Tool v1.10/eXcLuDe/secret.dll","Read Me.txt");
            Write(Path.Combine(s,"Exclude","Compiled Executables","Never v1.0.exe"),"excluded");
            Write(Path.Combine(s,"!OLD-OBS","Compiled Executables","Tool v9.0.exe"),"obsolete");
            Write(Path.Combine(l,"Unrelated.exe"),"untouched");
            string config=Path.Combine(l,"Hammill.Subfixes.txt");
            Write(config,"shop list");
            var entry=DirectRow(s,l,"tool");
            Assert(entry.Actionable && entry.AvailableVersion=="1.10" && entry.Details.Contains("Read Me.txt"),"V2 previews required files and skips source archives");
            DirectPublisher.Publish(entry,s,l);
            string first=Path.Combine(l,"Tool v1.10"),main=Path.Combine(first,"Tool.exe");
            Assert(File.ReadAllText(main)=="content Tool v1.10/Tool v1.10.exe","Unnumbered main file preserves original bytes");
            Assert(File.Exists(main+".config") && File.Exists(main+".manifest") && File.Exists(Path.Combine(first,@"lib\Runtime.dll")),"Config and runtime library follow the main executable");
            Assert(File.Exists(Path.Combine(first,"Read Me.txt")) && Files.Tree(first).Count()==5,"Keep README, omit development files, nested ZIPs, helpers and optional icons");
            Assert(!DirectRow(s,l,"tool").Actionable,"Matching release is current");
            Assert(!Directory.GetFiles(l,"*.zip",SearchOption.AllDirectories).Any(),"No shared ZIP files");
            Write(Path.Combine(output,"Tool v1.11.exe"),"new");
            Write(Path.Combine(s,"Tool","README.md"),"project readme");
            var next=DirectRow(s,l,"tool");
            Assert(next.Status=="New build available","Numerically newer build is offered");
            using(var held=File.Open(main,FileMode.Open,FileAccess.Read,FileShare.None))
                Throws(()=>DirectPublisher.Publish(next,s,l),"Locked release is preserved");
            Assert(File.Exists(main) && !Directory.Exists(Path.Combine(l,"Tool v1.11")),"Locked build remains live");
            DirectPublisher.Publish(next,s,l);
            Assert(!Directory.Exists(first) && History(l).Any(x=>x.EndsWith(@"Tool v1.10\Tool.exe")),"Intact older folder is archived");
            string live=Path.Combine(l,@"Tool v1.11\Tool.exe");
            Assert(File.ReadAllText(live)=="new" && File.ReadAllText(Path.Combine(l,@"Tool v1.11\README.md"))=="project readme","Stable EXE and fallback project README");
            Assert(File.ReadAllText(config)=="shop list" && File.ReadAllText(Path.Combine(l,"Unrelated.exe"))=="untouched","Unrelated share data preserved");
            Write(live,"damaged");var repair=DirectRow(s,l,"tool");
            Assert(repair.Actionable && repair.Status=="Content differs","Same-release repair offered");
            DirectPublisher.Publish(repair,s,l);
            Assert(History(l).Any(x=>x.EndsWith(@"Tool v1.11\Tool.exe") && File.ReadAllText(x)=="damaged") && File.ReadAllText(live)=="new","Same-version replacement also preserves history");
            Write(Path.Combine(l,@"Tool v3.0\Tool.exe"),"later");
            Assert(!DirectRow(s,l,"tool").Actionable,"No downgrades");
            Throws(()=>DirectPublisher.Publish(next,s,l),"Previously selected build cannot overwrite newer release");
        });
        Case("v2-migrate-legacy",(s,l)=>{
            Zip(Path.Combine(s,"O-Ring Finder v1.1.zip"),"O-Ring Finder v1.1.exe","Oring_table.txt","README.md");
            Zip(Path.Combine(l,"O-Ring Finder v1.1.zip"),"O-Ring Finder v1.1.exe","Oring_table.txt","old.bin");
            Write(Path.Combine(l,"O-Ring Finder.exe"),"alias");Write(Path.Combine(l,"O-Ring Finder v1.1.exe"),"loose");
            Write(Path.Combine(l,@"O-Ring Finder v1.1\O-Ring Finder v1.1.exe"),"folder");
            var entry=DirectRow(s,l,"oringfinder");
            DirectPublisher.Publish(entry,s,l);
            var files=History(l);
            Assert(files.Length==6 && files.Any(x=>x.EndsWith("old.bin")) && files.Any(x=>x.EndsWith(@"O-Ring Finder v1.1\O-Ring Finder v1.1.exe")),"Archive preserves legacy ZIP members, alias, numbered EXE and previous folder");
            Assert(!Files.Tree(l).Any(x=>x.EndsWith(".zip")) && Catalog.Scan(l).Count==1,"No ZIP or exposed duplicate after conversion");
            Assert(File.Exists(Path.Combine(l,@"O-Ring Finder v1.1\Oring_table.txt")) && !DirectRow(s,l,"oringfinder").Actionable,"O-ring data is beside current EXE and archive stays out of scans");
            Assert(CategoryPreferences.ReadShared(l).Save().Elements().Single().Attribute("category").Value==Categories.Macros,"Write launcher-compatible categories");
        });
        Case("v2-guardrails",(s,l)=>{
            Write(Path.Combine(s,"Tool v1.0.exe"),"one");
            var stale=DirectRow(s,l,"tool");Write(stale.Available.Path,"two");
            Throws(()=>DirectPublisher.Publish(stale,s,l),"Changes after file review require Refresh");
            var fresh=DirectRow(s,l,"tool");
            CategoryPreferences.AssignShared(l,fresh,Categories.Windows);
            Throws(()=>DirectPublisher.Publish(fresh,s,l),"Category change prevents publishing a Windows application");
            Assert(!DirectRow(s,l,"tool").Actionable,"Windows category excluded from publication");
            CategoryPreferences.AssignShared(l,fresh,Categories.Macros);
            using(Publisher.Lock(l))Throws(()=>DirectPublisher.Publish(fresh,s,l),"V1 and v2 share the publication lock");
            Write(Path.Combine(l,@"Tool v0.9\Tool.exe"),"old");
            Write(Path.Combine(l,@"Tool v0.9\Exclude\keep.txt"),"keep");
            Throws(()=>DirectPublisher.Publish(fresh,s,l),"An older release containing Exclude is never moved");
            Assert(File.Exists(Path.Combine(l,@"Tool v0.9\Exclude\keep.txt")),"Protected subtree intact");
            Write(Path.Combine(s,"Unversioned.exe"),"no version");
            Write(Path.Combine(s,"SE Macro Manager Admin v2.0.exe"),"admin");
            Zip(Path.Combine(s,"Launcher v1.0.zip"),"Register.cmd","Launcher.exe");
            Zip(Path.Combine(s,"O-Ring Finder v1.1.zip"),"O-Ring Finder v1.1.exe");
            Assert(DirectRow(s,l,"unversioned").Status=="Version required" && !DirectRow(s,l,"semacromanageradmin").Actionable,"Unnumbered tools and manager are not publishable macros");
            Assert(!DirectRow(s,l,"launcher").Actionable && DirectRow(s,l,"oringfinder").Status=="Review files","Registration package and incomplete data never replace a release");
            Zip(Path.Combine(s,"Bad v1.0.zip"),"Bad.exe","../escape.dll");
            Zip(Path.Combine(s,"Duplicate v1.0.zip"),"Duplicate.exe","DUPLICATE.EXE");
            Assert(!DirectRow(s,l,"bad").Actionable && !DirectRow(s,l,"duplicate").Actionable,"ZIP escapes and duplicate names rejected");
        });
        Case("v2-rollback",(s,l)=>{
            Write(Path.Combine(s,"Tool v2.0.exe"),"two");
            Write(Path.Combine(l,@"Tool v1.0\Tool.exe"),"one");
            string legacy=Path.Combine(l,"Tool v0.9.zip");
            Zip(legacy,"Tool v0.9.exe","README.txt");
            string original=Files.Hash(legacy);
            // Fail category commit after the old directory has been archived.
            // The publisher must put it back and leave no incomplete live release.
            var entry=DirectRow(s,l,"tool");
            Directory.CreateDirectory(Path.Combine(l,CategoryPreferences.FileName));
            Throws(()=>DirectPublisher.Publish(entry,s,l),"Failed metadata switch rolls back publication");
            Assert(File.ReadAllText(Path.Combine(l,@"Tool v1.0\Tool.exe"))=="one" && !Directory.Exists(Path.Combine(l,"Tool v2.0")),"Rollback returns original intact");
            Assert(Files.Hash(legacy)==original && !History(l).Any(),"Failed migration returns the original ZIP byte for byte");
            Assert(!Directory.GetDirectories(Path.Combine(l,".se-publisher"),"transaction-*").Any(),"No stale transaction after a successful rollback");
        });
        Case("v2-history-verification",(s,l)=>{
            string live=Path.Combine(l,"Tool v2.0"),control=Path.Combine(l,".se-publisher");
            string txn=Path.Combine(control,"transaction-review"),copy=Path.Combine(control,@"Archive\stamp\Tool v1.0 (from ZIP)");
            Write(Path.Combine(live,"Tool.exe"),"new");Write(Path.Combine(copy,"Tool.exe"),"original");
            Write(Path.Combine(txn,"legacy-0"),"old package");
            new XDocument(new XElement("publication",new XAttribute("format","shared-folder"),new XAttribute("committed",true),
                new XAttribute("destination",live),new XAttribute("publishedHash",MacroPayload.FolderHash(live)),new XAttribute("archive","stamp"),
                new XElement("expanded",new XAttribute("name",Path.GetFileName(copy)),new XAttribute("hash",MacroPayload.FolderHash(copy)))))
                .Save(Path.Combine(txn,"recovery.xml"));
            Write(Path.Combine(copy,"Tool.exe"),"changed");
            Throws(()=>{using(Publisher.Lock(l)){}},"Changed archive prevents original ZIP cleanup");
            Write(Path.Combine(copy,"Tool.exe"),"original");Write(Path.Combine(live,"Tool.exe"),"changed");
            Throws(()=>{using(Publisher.Lock(l)){}},"Changed live folder prevents automatic cleanup");
            Assert(File.Exists(Path.Combine(txn,"legacy-0")),"Interrupted archive retains originals");
            Write(Path.Combine(live,"Tool.exe"),"new");using(Publisher.Lock(l)){}
            Assert(!Directory.Exists(txn) && Directory.Exists(copy),"Verified cleanup leaves permanent history in place");
        });
        Case("v2-folder-and-custom-data",(s,l)=>{
            string folder=Path.Combine(s,"Example v1.0");
            Write(Path.Combine(folder,"Example.exe"),"example");Write(Path.Combine(folder,"Example.runtime.txt"),"Tables\\lookup.csv");
            Write(Path.Combine(folder,@"Tables\lookup.csv"),"table");Write(Path.Combine(folder,@"Exclude\Never.dll"),"excluded");
            Write(Path.Combine(folder,"README.txt"),"help");Write(Path.Combine(folder,"Notes.txt"),"notes");
            DirectPublisher.Publish(DirectRow(s,l,"example"),s,l);
            Assert(Files.Tree(Path.Combine(l,"Example v1.0")).Count()==3 && File.Exists(Path.Combine(l,@"Example v1.0\Tables\lookup.csv")),"Custom runtime paths are retained without the list, notes or Exclude");
        });
        Case("v2-admin-window",(s,l)=>{
            Zip(Path.Combine(s,"Turbo Callouts v1.13.zip"),"Turbo Callouts v1.13.exe","README.md");
            Zip(Path.Combine(s,"Hammill-Macro-Launcher-v0.15.zip"),"Register.cmd","Launcher.dll");
            Write(Path.Combine(s,"SolidEdgeConvert v1.15.exe"),"utility");
            using(var manager=new ManagerForm(Path.Combine(root,"admin2.xml"),false,true,true))
            {
                Configure(manager,s,l);
                Assert(manager.Text.Contains("v2.0") && !Row(manager,"Turbo Callouts").Cells[0].ReadOnly,"Shared UI enables macro publishing");
                Assert(Row(manager,"SolidEdgeConvert").Cells[0].ReadOnly && Row(manager,"Hammill-Macro-Launcher").Cells[0].ReadOnly,"Non-macro categories stay visible without publishing");
                var macro=Row(manager,"Turbo Callouts");
                macro.Cells[0].Value=true;macro.DataGridView.CurrentCell=macro.Cells[2];Application.DoEvents();
                using(var image=new Bitmap(manager.Width,manager.Height))
                {manager.DrawToBitmap(image,new Rectangle(Point.Empty,manager.Size));image.Save(Path.Combine("tests","bin","admin-v2.png"));}
                WaitUi(manager.ChangeCategory((Entry)macro.Tag,Categories.Windows));
                Assert(Row(manager,"Turbo Callouts").Cells[0].ReadOnly,"Moving a macro into Windows disables the publication checkbox");
                WaitUi(manager.ChangeCategory((Entry)Row(manager,"Turbo Callouts").Tag,Categories.Macros));
                Assert(!Row(manager,"Turbo Callouts").Cells[0].ReadOnly,"Returning to Macros recalculates the publication plan");
            }
        });
    }
}
