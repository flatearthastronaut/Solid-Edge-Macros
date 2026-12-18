using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace CoopManager
{
    internal static class BuildCatalog
    {
        static IEnumerable<string> OutputFolders(string root,bool direct)
        {
            if(Files.ExcludedFolder(root))yield break;
            Files.NoLinks(root);
            if(Path.GetFileName(root).Equals("Compiled Executables",StringComparison.OrdinalIgnoreCase)) { yield return root;yield break; }
            foreach(string child in Directory.GetDirectories(root))
            {
                // Prune before opening. Never descend into source control, tests, or SDK examples.
                string name=Path.GetFileName(child);
                if(Files.ExcludedFolder(child)||name.StartsWith(".")||name.Equals("tests",StringComparison.OrdinalIgnoreCase)||name.StartsWith("SDK_",StringComparison.OrdinalIgnoreCase))continue;
                if(direct && DirectPublisher.Archived(name))continue;
                foreach(string folder in OutputFolders(child,direct))yield return folder;
            }
        }
        public static List<Package> Scan(string root)
        { return ScanBuilds(root,false); }
        internal static List<Package> ScanBuilds(string root,bool direct)
        {
            if(!Directory.Exists(root))throw new IOException("Local builds folder cannot be reached: "+root);
            if(Files.ExcludedFolder(root))return new List<Package>();
            if(direct && DirectPublisher.Archived(Path.GetFileName(Files.Full(root))))return new List<Package>();
            var folders=OutputFolders(root,direct).ToList();
            if(folders.Count==0)folders.Add(root); // Also accept an explicitly selected distribution folder.
            var result=new List<Package>();
            foreach(string folder in folders)
            {
                var packages=Catalog.Scan(folder);
                // A root registration suite is published as one ZIP; registration still happens only
                // when the user installs it. Keep a stable family name instead of "Compiled Executables".
                foreach(var suite in packages.Where(p=>p.Bundle).ToArray())
                {
                    suite.Release=ReleaseName.Parse(Path.GetFileName(Path.GetDirectoryName(folder)),false);
                }
                // Older projects keep distribution ZIPs beside Build.cmd rather than in the output
                // directory. Include only matching families, never unrelated documents/source ZIPs.
                if(Path.GetFileName(folder).Equals("Compiled Executables",StringComparison.OrdinalIgnoreCase) &&
                    (!direct || Files.Inside(root,folder)))
                    foreach(string zip in Directory.GetFiles(Path.GetDirectoryName(folder),"*.zip"))
                    {
                        var release=ReleaseName.Parse(Path.GetFileName(zip),true);
                        if(packages.Any(p=>p.Release.Key==release.Key))packages.Add(new Package{Path=zip,Release=release,Kind="ZIP"});
                    }
                foreach(var family in packages.GroupBy(p=>p.Release.Key))
                {
                    if(direct && family.Any(p=>Directory.Exists(p.Path) && DirectPublisher.Archived(Path.GetFileName(p.Path))))continue;
                    var latest=family.OrderByDescending(p=>p.Release,Comparer<ReleaseName>.Create(ReleaseName.Compare)).First();
                    var candidates=family.Where(p=>ReleaseName.Compare(p.Release,latest.Release)==0).ToList();
                    if(candidates.Any(p=>p.Kind=="ZIP"))candidates=candidates.Where(p=>p.Kind=="ZIP").ToList();
                    // Identical copies of the same ZIP in project/output folders are harmless.
                    if(candidates.Count>1 && candidates.All(p=>p.Kind=="ZIP") && candidates.Select(p=>Files.Hash(p.Path)).Distinct().Count()==1)
                        candidates=candidates.Take(1).ToList();
                    result.AddRange(candidates);
                }
            }
            return result;
        }
        public static List<Entry> Compare(string builds,string shared)
        {
            Installer.ValidateRoots(builds,shared);
            if(!Directory.Exists(shared))throw new IOException("Shared publish folder cannot be reached: "+shared);
            var available=Scan(builds);var published=Catalog.Scan(shared);var rows=new List<Entry>();
            foreach(var family in available.GroupBy(p=>p.Release.Key))
            {
                var p=family.OrderByDescending(x=>x.Release,Comparer<ReleaseName>.Create(ReleaseName.Compare)).First();
                var same=family.Where(x=>ReleaseName.Compare(x.Release,p.Release)==0).ToList();
                var old=published.Where(x=>x.Key==p.Release.Key).OrderByDescending(x=>x.Release,Comparer<ReleaseName>.Create(ReleaseName.Compare)).ToList();
                string state=old.Count==0?"Not published":ReleaseName.Compare(old[0].Release,p.Release)>0?"Shared version newer":ReleaseName.Compare(old[0].Release,p.Release)<0?"New build available":"Published";
                if(state=="Published")
                {
                    string target=Files.Child(shared,Publisher.OutputName(p));
                    if(!File.Exists(target) || old.Any(x=>ReleaseName.Compare(x.Release,p.Release)==0 && !Files.Full(x.Path).Equals(Files.Full(target),StringComparison.OrdinalIgnoreCase)))state="Conflicting shared format";
                    else if(!Publisher.Matches(p,target))state="Published content differs";
                    else if(SupportingFiles.MissingShared(p,shared))state="Supporting files missing";
                    else if(Publisher.Obsolete(old,p).Any())state="Cleanup available";
                }
                if(same.Count>1)state="Ambiguous local builds";
                rows.Add(new Entry{Available=p,PackageKey=p.Release.Key,Name=p.Release.Name,Category=Categories.Detect(p),AvailableVersion=p.Release.Version==""?"Unversioned":p.Release.Version,
                    InstalledVersion=old.Count==0?"—":string.Join(", ",old.Select(x=>x.Release.Version==""?"Unversioned":x.Release.Version)),Status=state,
                    Actionable=state=="Not published"||state=="New build available"||state=="Published content differs"||state=="Cleanup available"||state=="Supporting files missing",
                    Details=p.Path+"\r\nPublish to: "+Path.Combine(shared,Publisher.OutputName(p))+(same.Count>1?"\r\nResolve duplicate build sources:\r\n"+string.Join("\r\n",same.Select(x=>x.Path)):"")});
            }
            foreach(var family in published.Where(p=>!available.Any(a=>a.Release.Key==p.Key)).GroupBy(p=>p.Key))
            {
                var p=family.OrderByDescending(x=>x.Release,Comparer<ReleaseName>.Create(ReleaseName.Compare)).First();
                rows.Add(new Entry{PackageKey=p.Key,Name=p.Label,Category=Categories.Detect(p),AvailableVersion="—",InstalledVersion=p.Release.Version,Status="Shared only",Details=p.Path});
            }
            return rows;
        }
    }
    internal static class Publisher
    {
        const string ControlFolder=".se-publisher";
        internal static IEnumerable<Package> Obsolete(IEnumerable<Package> shared,Package next)
        {
            // The admin explicitly publishes the authoritative release for this family. Unversioned
            // aliases of that same family are superseded by a numbered release as well.
            return shared.Where(p=>!p.Bundle && p.Key==next.Release.Key && ReleaseName.Compare(p.Release,next.Release)<0);
        }
        internal static void CheckRemovable(string path)
        {
            Files.NoLinks(path);
            if(Directory.Exists(path))
            {
                foreach(string child in Directory.GetFileSystemEntries(path))
                {
                    // Never open or remove an Exclude tree, even inside an old package. The admin
                    // must relocate that archive before this entire obsolete folder can be removed.
                    if(Directory.Exists(child) && Files.ExcludedFolder(child))throw new IOException("Older package contains an Exclude folder. Move it outside the old package before publishing: "+child);
                    CheckRemovable(child);
                }
            }
            else using(File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
        }
        public static IDisposable Lock(string shared)
        {
            if(!Directory.Exists(shared))throw new IOException("Shared publish folder cannot be reached: "+shared);
            string control=Files.Child(shared,ControlFolder);Directory.CreateDirectory(control);
            var gate=new FileStream(Files.Child(control,"publish.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            try
            {
                // A completed publication may have been interrupted only while deleting backups.
                // Retry that cleanup under the same exclusive lock, after verifying its live build.
                foreach(string txn in Directory.GetDirectories(control,"transaction-*"))ResumeCommittedCleanup(shared,control,txn);
                return gate;
            }
            catch{gate.Dispose();throw;}
        }
        internal static void WriteJournal(string txn,XElement journal)
        {
            // Never truncate the only recovery record while marking the publication committed.
            // If writing/replacing fails, the original uncommitted record remains available.
            string path=Files.Child(txn,"recovery.xml"),temporary=Files.Child(txn,"recovery.xml.tmp");
            new XDocument(journal).Save(temporary);
            if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
        }
        internal static void CleanupTransaction(string control,string txn)
        {
            if(!Files.Inside(control,txn) || !Files.Full(Path.GetDirectoryName(txn)).Equals(Files.Full(control),StringComparison.OrdinalIgnoreCase))
                throw new IOException("Refusing cleanup outside the publication transaction directory.");
            // Preflight catches locked backups and Exclude trees before deleting anything. A lock
            // can still arrive later, so explicitly delete recovery.xml LAST, never recursively
            // together with the backups. This preserves evidence even after partial cleanup.
            CheckRemovable(txn);
            string journal=Files.Child(txn,"recovery.xml");
            foreach(string child in Directory.GetFileSystemEntries(txn))
            {
                if(Files.Full(child).Equals(Files.Full(journal),StringComparison.OrdinalIgnoreCase))continue;
                if(Directory.Exists(child))Files.RemoveTree(txn,child);else File.Delete(child);
            }
            if(File.Exists(journal))File.Delete(journal);
            Directory.Delete(txn,false);
        }
        static string SharedJournalPath(string shared,string path)
        {
            // Journal data is not authority to inspect or modify arbitrary paths. Published
            // packages are direct children of this share; links and other roots are rejected.
            if(string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) ||
                !Files.Full(Path.GetDirectoryName(path)).Equals(Files.Full(shared),StringComparison.OrdinalIgnoreCase))
                throw new IOException("Recovery record contains a path outside the shared publish folder.");
            return Files.Child(shared,Path.GetFileName(path));
        }
        static void ResumeCommittedCleanup(string shared,string control,string txn)
        {
            Files.NoLinks(txn);
            // An empty directory can remain if shutdown occurred after the last file was removed.
            if(Directory.GetFileSystemEntries(txn).Length==0){Directory.Delete(txn,false);return;}
            string path=Files.Child(txn,"recovery.xml");
            if(!File.Exists(path))throw new IOException("Publication backup needs review at "+txn+". Its recovery.xml is missing; keep the remaining backups. Do not delete them to dismiss this warning.");
            XElement journal;
            try
            {
                using(var reader=System.Xml.XmlReader.Create(path,new System.Xml.XmlReaderSettings{DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1024*1024}))
                    journal=XDocument.Load(reader).Root;
            }
            catch(System.Xml.XmlException ex){throw new IOException("Publication recovery record is unreadable at "+path+". Keep the backups for review.",ex);}
            if(journal==null || journal.Name!="publication" || (string)journal.Attribute("committed")!="true" || string.IsNullOrEmpty((string)journal.Attribute("publishedHash")))
                throw new IOException("An interrupted or older publication needs recovery at "+txn+". Review recovery.xml and backups before publishing again.");
            string destination=SharedJournalPath(shared,(string)journal.Attribute("destination"));
            bool direct=(string)journal.Attribute("format")=="shared-folder";
            if(direct)DirectPublisher.VerifyHistory(control,journal);
            if(direct ? !Directory.Exists(destination) || MacroPayload.FolderHash(destination)!=(string)journal.Attribute("publishedHash") :
                !File.Exists(destination) || Files.Hash(destination)!=(string)journal.Attribute("publishedHash"))
                throw new IOException("Published build does not match its recovery record: "+destination+". Backups retained at "+txn);
            foreach(var support in journal.Elements("support"))
            {
                string pathToCheck=SharedJournalPath(shared,(string)support.Attribute("path"));
                if(!File.Exists(pathToCheck) || Files.Hash(pathToCheck)!=(string)support.Attribute("hash"))
                    throw new IOException("Published supporting file changed or is missing: "+pathToCheck+". Review backups at "+txn);
            }
            foreach(var obsolete in journal.Elements("obsolete"))
            {
                string original=SharedJournalPath(shared,(string)obsolete.Attribute("path"));
                if(File.Exists(original)||Directory.Exists(original))throw new IOException("An old release reappeared after publication: "+original+". Review backups at "+txn);
            }
            try{CleanupTransaction(control,txn);Diagnostics.Info("PUBLISH CLEANUP RESUMED "+txn);}
            catch(Exception ex){throw new IOException("Publication completed, but old backup cleanup is still blocked at "+txn+". Close programs using those backups, then retry. The recovery record is retained until all backups are removed.",ex);}
        }
        public static string OutputName(Package p)
        {
            if(p.Bundle)return p.Release.Name+(p.Release.Version==""?"":"-v"+p.Release.Version)+".zip";
            return Path.GetFileName(p.Path)+(Directory.Exists(p.Path)?".zip":"");
        }
        static Dictionary<string,string> Payload(Package p)
        {
            if(p.Bundle)return Catalog.SourceFiles(p);
            return Files.SourceTree(p.Path).ToDictionary(f=>Files.Relative(p.Path,f),f=>f,StringComparer.OrdinalIgnoreCase);
        }
        public static bool Matches(Package p,string target)
        {
            if(!Directory.Exists(p.Path))return Files.Hash(p.Path)==Files.Hash(target);
            var files=Payload(p);
            using(var archive=ZipFile.OpenRead(target))
            {
                var entries=archive.Entries.Where(e=>!string.IsNullOrEmpty(e.Name)).ToList();
                if(entries.Count!=files.Count)return false;
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var entry in entries)
                {
                    string relative=entry.FullName.Replace('/', '\\'),file;
                    if(!seen.Add(relative)||!files.TryGetValue(relative,out file))return false;
                    using(var sha=System.Security.Cryptography.SHA256.Create())using(var stream=entry.Open())
                        if(BitConverter.ToString(sha.ComputeHash(stream))!=Files.Hash(file))return false;
                }
                return true;
            }
        }
        static void Stage(Package p,string target)
        {
            if(!Directory.Exists(p.Path)){Files.Copy(p.Path,target);return;}
            var files=Payload(p);
            if(files.Count==0)throw new IOException("Build contains no publishable files.");
            using(var archive=ZipFile.Open(target,ZipArchiveMode.Create))
                foreach(var pair in files.OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase))
                    archive.CreateEntryFromFile(pair.Value,pair.Key.Replace('\\','/'),CompressionLevel.Optimal);
            if(!Matches(p,target))throw new IOException("Build changed during ZIP creation. Build again and refresh.");
        }
        public static void Publish(Package p,string builds,string shared,string category)
        {
            Installer.ValidateRoots(builds,shared);
            if(!Files.Inside(builds,p.Path) && !Files.Full(builds).Equals(Files.Full(p.Path),StringComparison.OrdinalIgnoreCase))throw new IOException("Build is outside the selected local folder.");
            // Revalidate stale rows at execution time, including Exclude and duplicate build sources.
            var current=BuildCatalog.Scan(builds).Where(x=>x.Release.Key==p.Release.Key).ToList();
            if(current.Any(x=>ReleaseName.Compare(x.Release,p.Release)>0) || current.Count(x=>ReleaseName.Compare(x.Release,p.Release)==0)!=1 ||
                !current.Any(x=>Files.Full(x.Path).Equals(Files.Full(p.Path),StringComparison.OrdinalIgnoreCase)))throw new IOException("Build selection changed. Refresh before publishing.");
            using(Lock(shared))
            {
                string name=OutputName(p),destination=Files.Child(shared,name);
                var old=Catalog.Scan(shared).Where(x=>x.Key==p.Release.Key).ToList();
                if(old.Any(x=>ReleaseName.Compare(x.Release,p.Release)>0))throw new IOException("A newer shared version already exists.");
                if(old.Any(x=>ReleaseName.Compare(x.Release,p.Release)==0 && !Files.Full(x.Path).Equals(Files.Full(destination),StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("Another distribution format exists for this shared version. Resolve it before publishing.");
                var obsolete=Obsolete(old,p).ToList();
                foreach(var item in obsolete)CheckRemovable(item.Path);
                var previous=CategoryPreferences.ReadShared(shared);var next=CategoryPreferences.ReadShared(shared);
                next.Set(new Entry{PackageKey=p.Release.Key},category);
                var missing=SupportingFiles.Required(p).Where(file=>!File.Exists(Files.Child(shared,file))).ToList();
                var createdLists=new List<XElement>();
                string control=Files.Child(shared,ControlFolder),txn=Files.Child(control,"transaction-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(txn);
                string staged=Path.Combine(txn,"payload"),backup=Path.Combine(txn,"previous-build"),categoryPath=Files.Child(shared,CategoryPreferences.FileName);
                bool existed=File.Exists(destination),hadCategories=File.Exists(categoryPath),categoryWritten=false,published=false;
                var moved=new List<KeyValuePair<string,string>>();
                try
                {
                    Stage(p,staged);
                    foreach(string file in missing)SupportingFiles.StageSeed(staged,file,Path.Combine(txn,file));
                    if(hadCategories)Files.Copy(categoryPath,Path.Combine(txn,"previous-categories.xml"));
                    var recovery=new XElement("publication",new XAttribute("destination",destination),new XAttribute("previousBuild",existed),new XAttribute("publishedHash",Files.Hash(staged)),
                        new XAttribute("previousCategories",hadCategories),new XAttribute("categoryFile",categoryPath),
                        obsolete.Select((item,index)=>new XElement("obsolete",new XAttribute("path",item.Path),new XAttribute("backup",Files.Child(txn,"obsolete-"+index)))));
                    foreach(string file in missing)
                        recovery.Add(new XElement("support",new XAttribute("path",Files.Child(shared,file)),new XAttribute("hash",Files.Hash(Path.Combine(txn,file)))));
                    WriteJournal(txn,recovery);
                    // Publish a complete file by rename/replace on the destination filesystem. A user
                    // can see the previous or new complete build, never a partially copied ZIP/EXE.
                    next.WriteShared(shared);categoryWritten=true;
                    // Move without overwrite: even a concurrent manual creation must
                    // never be replaced with the package's rollout default.
                    foreach(var record in recovery.Elements("support"))
                    {
                        string target=(string)record.Attribute("path");
                        File.Move(Path.Combine(txn,Path.GetFileName(target)),target);
                        createdLists.Add(record);
                    }
                    if(existed)File.Replace(staged,destination,backup);else File.Move(staged,destination);
                    published=true;
                    // Old releases move into the private transaction only after the new file is
                    // complete. Keep those backups until every move and journal update succeeds.
                    foreach(var item in recovery.Elements("obsolete"))
                    {
                        string from=(string)item.Attribute("path"),to=(string)item.Attribute("backup");
                        Files.NoLinks(from);Files.NoLinks(to);
                        if(Directory.Exists(from))Directory.Move(from,to);else File.Move(from,to);
                        moved.Add(new KeyValuePair<string,string>(from,to));
                    }
                    recovery.SetAttributeValue("committed",true);WriteJournal(txn,recovery);
                    Diagnostics.Info("PUBLISH SUCCESS package="+p.Release.Name+" destination="+destination+" category="+category);
                }
                catch(Exception error)
                {
                    try
                    {
                        foreach(var item in moved.AsEnumerable().Reverse())
                        {if(Directory.Exists(item.Value))Directory.Move(item.Value,item.Key);else File.Move(item.Value,item.Key);}
                        // File.Replace can report a metadata/IO failure after creating its backup.
                        // Never delete that only good copy during cleanup; restore it first, or keep
                        // the journal and backup intact when recovery itself cannot complete.
                        if(File.Exists(backup))
                        {
                            if(File.Exists(destination))File.Replace(backup,destination,null);else File.Move(backup,destination);
                        }
                        else if(published && !existed && File.Exists(destination))File.Delete(destination);
                        foreach(var record in createdLists)
                        {
                            // Only undo moves we completed. Preserve any concurrent
                            // administrator edits and leave the journal for review.
                            string target=(string)record.Attribute("path");
                            if(!File.Exists(target))continue;
                            if(Files.Hash(target)!=(string)record.Attribute("hash"))throw new IOException("Shared list changed during rollback. Keep it for review: "+target);
                            File.Delete(target);
                        }
                        if(categoryWritten){if(hadCategories)previous.WriteShared(shared);else if(File.Exists(categoryPath))File.Delete(categoryPath);}
                        CleanupTransaction(control,txn);
                    }
                    catch(Exception recovery){throw new IOException(error.Message+" Recovery required at "+txn+": "+recovery.Message,error);}
                    Diagnostics.Error("PUBLISH FAILED package="+p.Release.Name,error);throw;
                }
                if(published)
                {
                    // Deleting the committed transaction deletes the obsolete releases. If cleanup
                    // fails, they remain private (not in the user catalog) with a recovery journal.
                    try{CleanupTransaction(control,txn);}
                    catch(Exception error){throw new IOException("Build published, but old backup cleanup is blocked at "+txn+". Close programs using those backups, then retry publishing; the manager will verify the published build and retry cleanup. The recovery record is retained until all backups are removed.",error);}
                }
            }
        }
    }
}
