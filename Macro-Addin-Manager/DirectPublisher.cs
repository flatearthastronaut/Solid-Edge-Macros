using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CoopManager
{
    // V2 is a publishing option in the existing admin form. V1's installer
    // and distribution formats remain independent of this workflow.
    internal static class DirectPublisher
    {
        static readonly StringComparer Names=StringComparer.OrdinalIgnoreCase;
        internal static bool Archived(string name)
        {
            return new[]{"Archive","Archives","!OLD-OBS","backup","backups",".se-publisher",".se-manager"}.Contains(name,Names);
        }
        internal static string FolderName(Package p) { return p.Release.Name+" v"+p.Release.Version; }
        static string Version(Package p) { return p.Release.Parts==null?"Unversioned":p.Release.Version; }
        static bool Manager(Package p) { return p.Key=="semacromanager" || p.Key=="semacromanageradmin"; }
        static string DefaultCategory(Package p)
        {
            if(Manager(p) || p.Key=="solidedgeconvert" || p.Key=="referenceretriever")return Categories.Windows;
            return Categories.Detect(p);
        }
        static void Validate(string builds,string shared)
        {
            Installer.ValidateRoots(builds,shared);
            if(!Directory.Exists(shared))throw new IOException("Shared publish folder cannot be reached: "+shared);
            if(Files.Full(shared).Split('\\','/').Any(x=>Files.ExcludedFolder(x) || Archived(x)))
                throw new IOException("Choose the active shared folder outside Exclude and archive folders.");
            if(Directory.Exists(Files.Child(shared,".se-manager")))
                throw new IOException("Select the shared publish folder, not a user's installation.");
        }

        internal static List<Entry> Compare(string builds,string shared,CategoryPreferences categories)
        {
            Validate(builds,shared);
            var published=Catalog.Scan(shared);
            var rows=new List<Entry>();
            foreach(var family in BuildCatalog.ScanBuilds(builds,true).GroupBy(p=>p.Release.Key))
            {
                var latest=family.OrderByDescending(p=>p.Release,Comparer<ReleaseName>.Create(ReleaseName.Compare)).First();
                var old=published.Where(x=>x.Key==family.Key).OrderByDescending(p=>p.Release,Comparer<ReleaseName>.Create(ReleaseName.Compare)).ToList();
                var row=new Entry{Available=latest,PackageKey=family.Key,Name=latest.Release.Name,Category=DefaultCategory(latest),
                    AvailableVersion=Version(latest),InstalledVersion=old.Count==0?"—":String.Join(", ",old.Select(Version).Distinct()),
                    Details=latest.Path};
                rows.Add(row);
                if(Manager(latest) || latest.Bundle || categories.Get(row)!=Categories.Macros)
                {row.Status="Use v1.17";row.Details+="\r\nAdmin v2.0 publishes Solid Edge macros only.";continue;}
                if(latest.Release.Parts==null){row.Status="Version required";row.Details+="\r\nBuild a numbered release first.";continue;}
                var same=family.Where(x=>ReleaseName.Compare(x.Release,latest.Release)==0).ToList();
                if(same.Count!=1){row.Status="Ambiguous local builds";row.Details=String.Join("\r\n",same.Select(x=>x.Path));continue;}
                if(old.Any(x=>ReleaseName.Compare(x.Release,latest.Release)>0)){row.Status="Shared version newer";continue;}
                try
                {
                    string target=Files.Child(shared,FolderName(latest));
                    using(var plan=MacroPayload.Open(latest,builds))
                    {
                        row.Details+="\r\n"+target+"\\   •   "+String.Join(", ",plan.Paths);
                        row.PayloadHash=plan.Hash;
                        bool matches=Directory.Exists(target) && MacroPayload.FolderHash(target)==plan.Hash;
                        row.Status=old.Count==0?"Not published":matches && old.Count==1?"Published":
                            matches?"Archive older copies":Directory.Exists(target)?"Content differs":
                            ReleaseName.Compare(old[0].Release,latest.Release)==0?"Convert to folder":"New build available";
                        row.Actionable=row.Status!="Published";
                    }
                }
                catch(Exception error)
                {
                    row.Status="Review files";
                    row.Details+="\r\n"+error.Message;
                }
            }
            var keys=new HashSet<string>(rows.Select(x=>x.PackageKey),Names);
            foreach(var group in published.Where(x=>!keys.Contains(x.Key)).GroupBy(x=>x.Key))
            {
                var first=group.First();
                rows.Add(new Entry {Name=first.Label,PackageKey=first.Key,Category=DefaultCategory(first),
                    AvailableVersion="—",InstalledVersion=String.Join(", ",group.Select(Version).Distinct()),
                    Status="Shared only",Details=String.Join("\r\n",group.Select(x=>x.Path))});
            }
            return rows;
        }

        static void Move(string from,string to)
        {
            Files.NoLinks(from);Files.NoLinks(to);
            if(Directory.Exists(from))Directory.Move(from,to);else File.Move(from,to);
        }

        // Only move a matching application directory. An unrelated folder with
        // a similar name, a junction or a protected subtree requires review.
        static void CheckOld(Package old)
        {
            Publisher.CheckRemovable(old.Path);
            if(!Directory.Exists(old.Path))return;
            bool matched=false;
            foreach(string file in Files.SourceTree(old.Path))
            {
                if(Names.Equals(Path.GetExtension(file),".zip") || Names.Equals(Path.GetFileName(file),"Register.cmd"))
                    throw new IOException("Move the mixed or registration folder aside before publishing: "+old.Path);
                if(Names.Equals(Path.GetExtension(file),".exe") && ReleaseName.Parse(Path.GetFileName(file),true).Key==old.Key)matched=true;
            }
            if(!matched)throw new IOException("No matching macro in the existing directory. Check its contents: "+old.Path);
        }

        internal static void Publish(Entry row,string builds,string shared)
        {
            Validate(builds,shared);
            Package p=row.Available;
            if(!row.Actionable || p==null || Manager(p) || p.Bundle || !Files.Inside(builds,p.Path) || p.Key!=row.PackageKey)
                throw new IOException("Select an eligible numbered macro and refresh.");
            var current=BuildCatalog.ScanBuilds(builds,true).Where(x=>x.Release.Key==p.Key && ReleaseName.Compare(x.Release,p.Release)>=0).ToArray();
            if(current.Length!=1 || !Names.Equals(Files.Full(p.Path),Files.Full(current[0].Path)))
                throw new IOException("The selected build has changed. Refresh first.");
            using(var plan=MacroPayload.Open(current[0],builds))
            {
                if(plan.Hash!=row.PayloadHash)throw new IOException("The build files changed after review. Refresh before publishing "+row.Name+".");
                using(Publisher.Lock(shared))
                {
                    var next=CategoryPreferences.ReadShared(shared);
                    if(next.Get(row)!=Categories.Macros)throw new IOException("The category changed. Refresh before publishing "+row.Name+".");
                    var old=Catalog.Scan(shared).Where(x=>x.Key==p.Key).ToList();
                    if(old.Any(x=>ReleaseName.Compare(x.Release,p.Release)>0))throw new IOException("A newer version is already shared.");
                    string destination=Files.Child(shared,FolderName(p));
                    if(File.Exists(destination) || (Directory.Exists(destination) && !old.Any(x=>Names.Equals(x.Path,destination))))
                        throw new IOException("An unrelated item occupies the publish path: "+destination);
                    bool currentFolder=Directory.Exists(destination) && MacroPayload.FolderHash(destination)==plan.Hash;
                    if(currentFolder)old.RemoveAll(x=>Names.Equals(x.Path,destination));
                    if(currentFolder && old.Count==0)return;
                    foreach(var item in old)CheckOld(item);
                    next.Set(row,Categories.Macros);
                    Commit(shared,destination,plan,next,old,currentFolder);
                }
            }
        }

        // Both staging and history are on the destination filesystem under a
        // directory the launcher never enumerates. Only a whole verified folder
        // is renamed into view. Keep the recovery journal until the last cleanup.
        static void Commit(string shared,string destination,MacroPayload plan,CategoryPreferences next,List<Package> old,bool currentFolder)
        {
            string control=Files.Child(shared,".se-publisher");
            string id=Guid.NewGuid().ToString("N");
            string txn=Files.Child(control,"transaction-"+id);
            string archive=Files.Child(control,"Archive");
            string history=Files.Child(archive,DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+"-"+id.Substring(0,12));
            string staged=Files.Child(txn,"new"),categoryFile=Files.Child(shared,CategoryPreferences.FileName);
            string previous=Files.Child(txn,"previous-categories.xml");
            bool hadCategories=File.Exists(categoryFile),categoryChanged=false,published=false;
            var moved=new List<KeyValuePair<string,string>>();
            var journal=new XElement("publication",new XAttribute("format","shared-folder"),new XAttribute("destination",destination),
                new XAttribute("publishedHash",plan.Hash),new XAttribute("previousCategories",hadCategories),new XAttribute("existing",currentFolder));
            if(old.Count>0)journal.SetAttributeValue("archive",Path.GetFileName(history));
            Directory.CreateDirectory(txn);
            try
            {
                if(!currentFolder)plan.Stage(staged);
                if(hadCategories)Files.Copy(categoryFile,previous);
                for(int i=0;i<old.Count;i++)
                {
                    var item=old[i];
                    string from=item.Path;
                    string backup=Files.Child(history,Path.GetFileName(from));
                    if(item.Kind=="ZIP")
                    {
                        // Keep the original ZIP private and recoverable until
                        // every archived member has been verified and committed.
                        backup=Files.Child(txn,"legacy-"+i);
                        string expanded=Files.Child(txn,"expanded-"+i);
                        string before=Files.Hash(from);
                        MacroPayload.ArchiveZip(from,expanded,item.Key);
                        journal.Add(new XElement("expanded",new XAttribute("staged",Path.GetFileName(expanded)),
                            new XAttribute("name",Path.GetFileNameWithoutExtension(from)+" (from ZIP)"),
                            new XAttribute("hash",MacroPayload.FolderHash(expanded)),new XAttribute("sourceHash",before)));
                    }
                    journal.Add(new XElement("move",new XAttribute("path",from),new XAttribute("backup",backup)));
                    if(!Names.Equals(from,destination))journal.Add(new XElement("obsolete",new XAttribute("path",from)));
                }
                Publisher.WriteJournal(txn,journal);
                if(old.Count>0)Directory.CreateDirectory(history);
                foreach(var record in journal.Elements("expanded"))
                    Directory.Move(Files.Child(txn,(string)record.Attribute("staged")),Files.Child(history,(string)record.Attribute("name")));
                foreach(var record in journal.Elements("move"))
                {
                    string from=(string)record.Attribute("path"),to=(string)record.Attribute("backup");
                    Move(from,to);
                    moved.Add(new KeyValuePair<string,string>(from,to));
                }
                var expandedRecords=journal.Elements("expanded").ToList();
                int index=0;
                foreach(var pair in moved.Where(x=>Files.Inside(txn,x.Value)))
                    if(Files.Hash(pair.Value)!=(string)expandedRecords[index++].Attribute("sourceHash"))
                        throw new IOException("An older ZIP changed during conversion.");
                next.WriteShared(shared);categoryChanged=true;
                if(!currentFolder){Directory.Move(staged,destination);published=true;}
                if(MacroPayload.FolderHash(destination)!=plan.Hash)throw new IOException("Shared files failed verification: "+destination);
                journal.SetAttributeValue("committed",true);
                Publisher.WriteJournal(txn,journal);
            }
            catch(Exception failure)
            {
                try
                {
                    if(published)Directory.Move(destination,staged);
                    if(categoryChanged)
                    {
                        if(hadCategories)File.Replace(previous,categoryFile,null);
                        else File.Delete(categoryFile);
                    }
                    foreach(var pair in moved.AsEnumerable().Reverse())Move(pair.Value,pair.Key);
                    // Only unpacked ZIP copies remain after successful rollback.
                    // Refuse to delete any other data in the history directory.
                    if(Directory.Exists(history))
                    {
                        foreach(var record in journal.Elements("expanded"))
                        {
                            string copy=Files.Child(history,(string)record.Attribute("name"));
                            if(!Directory.Exists(copy))continue;
                            if(MacroPayload.FolderHash(copy)!=(string)record.Attribute("hash"))
                                throw new IOException("Archive copy changed. Review "+copy);
                            Files.RemoveTree(history,copy);
                        }
                        Directory.Delete(history,false);
                    }
                    Publisher.CleanupTransaction(control,txn);
                }
                catch(Exception error){throw new IOException(failure.Message+" Recovery required at "+txn+". "+error.Message,failure);}
                throw;
            }
            Diagnostics.Info("SHARED MACRO PUBLISHED "+destination+" archived="+old.Count+" history="+history);
            try { Publisher.CleanupTransaction(control,txn); }
            catch(Exception error){throw new IOException("Published successfully. Retry cleanup after closing files in "+txn,error);}
        }

        internal static void VerifyHistory(string control,XElement journal)
        {
            string name=(string)journal.Attribute("archive");
            if(name==null && !journal.Elements("move").Any())return;
            if(String.IsNullOrEmpty(name) || name!=Path.GetFileName(name))throw new IOException("Invalid history path.");
            string history=Files.Child(Files.Child(control,"Archive"),name);
            if(!Directory.Exists(history))throw new IOException("Missing archived release: "+history);
            foreach(var item in journal.Elements("expanded"))
            {
                string folder=Files.Child(history,(string)item.Attribute("name"));
                if(MacroPayload.FolderHash(folder)!=(string)item.Attribute("hash"))throw new IOException("Archived ZIP contents changed: "+folder);
            }
        }
    }
}
