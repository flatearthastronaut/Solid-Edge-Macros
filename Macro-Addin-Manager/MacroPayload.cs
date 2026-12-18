using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CoopManager
{
    // A local distribution ZIP is a source of individual files. No archive is
    // built on the share, and neither discovery nor publication runs a macro.
    internal sealed class MacroPayload : IDisposable
    {
        static readonly StringComparer Names=StringComparer.OrdinalIgnoreCase;
        static readonly Regex Readme=new Regex(@"^read[ _-]?me(?:\.(?:md|txt|rtf|pdf|html?))?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly string[] Sidecars={".exe.config",".exe.manifest",".runtimeconfig.json",".deps.json"};
        // These files are read by name, relative to the EXE. A missing input
        // must stop the release rather than silently replace a working macro.
        static readonly Dictionary<string,string[]> Inputs=new Dictionary<string,string[]>(Names) {
            {"oringfinder",new[]{"Oring_table.txt"}},
            {"boltcircleholes",new[]{"C'bore Chart.xls"}},
            {"partdisplay",new[]{"settings.xlsx","REF example.png","UC example.png","HID example.png","NORM example.png"}},
            {"sketchtomodels",new[]{"template.txt","oring-template.txt"}},
            {"updatedimensionstyles",new[]{"normal (new design).dft"}},
            {"basicdetailassist",new[]{@"Template\normal (new design).dft"}}
        };

        readonly Dictionary<string,Func<Stream>> selected=new Dictionary<string,Func<Stream>>(Names);
        readonly Dictionary<string,string> hashes=new Dictionary<string,string>(Names);
        ZipArchive zip;
        internal string Hash { get; private set; }
        internal string[] Paths { get { return selected.Keys.OrderBy(x=>x,Names).ToArray(); } }
        public void Dispose() { if(zip!=null)zip.Dispose(); }

        static string SafeName(string value)
        {
            string path=value.Replace('/','\\');
            // Windows folds case, trailing spaces and device aliases. Check the
            // original segments before GetFullPath can collapse a traversal.
            if(path.Split('\\').Any(x=>x.Length==0 || x.EndsWith(".") || x.EndsWith(" ") ||
                x.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                Regex.IsMatch(x,@"^(?:con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)))
                throw new IOException("Unsafe package path: "+value);
            return path;
        }

        static Dictionary<string,Func<Stream>> ZipFiles(ZipArchive archive,bool history)
        {
            var result=new Dictionary<string,Func<Stream>>(Names);
            long total=0;
            foreach(var item in archive.Entries)
            {
                bool directory=item.FullName.EndsWith("/") || item.FullName.EndsWith("\\");
                string name=SafeName(directory?item.FullName.Substring(0,item.FullName.Length-1):item.FullName);
                if(Files.ExcludedRelativeFile(name) || (directory && Files.ExcludedFolder(name)))
                {
                    if(history)throw new IOException("An older ZIP contains Exclude. Move the ZIP aside before converting this macro.");
                    continue;
                }
                if(directory)continue;
                if(item.Length>4294967296L-total || result.Count>=10000)throw new IOException("Package exceeds the file count or 4 GB limit.");
                total+=item.Length;
                if(result.ContainsKey(name))throw new IOException("Duplicate ZIP path: "+name);
                if(history && Names.Equals(Path.GetExtension(name),".zip"))throw new IOException("Nested ZIP in an old release. Move the release aside before publishing.");
                result.Add(name,item.Open);
            }
            return result;
        }

        static Func<Stream> Disk(string path)
        {
            return delegate { Files.NoLinks(path); return File.OpenRead(path); };
        }

        static string Digest(Func<Stream> open)
        {
            using(var sha=SHA256.Create())
            using(var input=open())return BitConverter.ToString(sha.ComputeHash(input));
        }

        static string Fingerprint(Dictionary<string,string> files)
        {
            string lines=String.Join("\n",files.OrderBy(x=>x.Key,Names).Select(x=>x.Key.ToUpperInvariant()+"|"+x.Value));
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(lines)));
        }

        static IEnumerable<string> PublishedFiles(string path)
        {
            Files.NoLinks(path);
            foreach(string item in Directory.GetFileSystemEntries(path))
            {
                Files.NoLinks(item);
                if(!Directory.Exists(item))yield return item;
                else
                {
                    if(Files.ExcludedFolder(item))throw new IOException("A release contains Exclude. Move it aside before publishing: "+item);
                    foreach(string file in PublishedFiles(item))yield return file;
                }
            }
        }

        internal static string FolderHash(string path)
        {
            return Fingerprint(PublishedFiles(path).ToDictionary(f=>Files.Relative(path,f),Files.Hash,Names));
        }

        internal static MacroPayload Open(Package p,string builds)
        {
            var result=new MacroPayload();
            try
            {
                result.Select(p,builds);
                foreach(var file in result.selected)result.hashes.Add(file.Key,Digest(file.Value));
                result.Hash=Fingerprint(result.hashes);
                return result;
            }
            catch { result.Dispose();throw; }
        }

        void Select(Package p,string builds)
        {
            if(p.Bundle || p.Release.Parts==null || String.IsNullOrWhiteSpace(p.Release.Name))
                throw new IOException("Use a numbered macro build, for example Tool v1.0.exe.");
            Files.NoLinks(p.Path);
            string name=SafeName(p.Release.Name);
            string output=Directory.Exists(p.Path)?p.Path:Path.GetDirectoryName(p.Path);
            bool loose=File.Exists(p.Path) && Names.Equals(Path.GetExtension(p.Path),".exe");
            var files=new Dictionary<string,Func<Stream>>(Names);
            if(p.Kind=="ZIP")
            {
                zip=ZipFile.OpenRead(p.Path);
                files=ZipFiles(zip,false);
            }
            else if(loose)
            {
                // A flat distribution can contain unrelated applications. Do
                // not sweep their DLLs, settings, or old executables into this one.
                foreach(string file in Directory.GetFiles(output))files.Add(Path.GetFileName(file),Disk(file));
            }
            else foreach(string file in Files.SourceTree(output))
                files.Add(Files.Relative(output,file),Disk(file));

            if(!loose && files.Keys.Any(f=>Names.Equals(Path.GetFileName(f),"Register.cmd") || Names.Equals(Path.GetFileName(f),"UNRegister.cmd")))
                throw new IOException("A registration package is an add-in. Use v1.17 to deploy it.");
            var mains=files.Keys.Where(f=>Names.Equals(Path.GetExtension(f),".exe") &&
                !f.Split('\\').Any(n=>n.StartsWith(".") || DirectPublisher.Archived(n)) &&
                ReleaseName.Parse(Path.GetFileName(f),true).Key==p.Key).ToArray();
            var numbered=mains.Where(f=>ReleaseName.Parse(Path.GetFileName(f),true).Parts!=null).ToArray();
            var choices=numbered.Length==0 ? mains : numbered.Where(f=>ReleaseName.Compare(ReleaseName.Parse(Path.GetFileName(f),true),p.Release)==0).ToArray();
            if(choices.Length!=1)throw new IOException("Expected one matching main executable for "+DirectPublisher.FolderName(p)+".");
            string main=choices[0],baseDir=Path.GetDirectoryName(main);
            string stem=Path.GetFileNameWithoutExtension(main);
            selected.Add(name+".exe",files[main]);

            // Flatten only the wrapper around the main executable. Keep the
            // paths it uses to load libraries and data relative to that EXE.
            var beside=new Dictionary<string,Func<Stream>>(Names);
            string prefix=String.IsNullOrEmpty(baseDir)?"":baseDir+"\\";
            foreach(var file in files)
                if(file.Key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
                    beside.Add(file.Key.Substring(prefix.Length),file.Value);

            foreach(string suffix in Sidecars)
            {
                Func<Stream> open;
                if(beside.TryGetValue(stem+suffix,out open) || beside.TryGetValue(name+suffix,out open))
                    selected.Add(name+suffix,open);
            }
            bool dedicated=!loose || (Names.Equals(Path.GetFileName(output),"Compiled Executables") &&
                files.Keys.Where(f=>Names.Equals(Path.GetExtension(f),".exe")).All(f=>ReleaseName.Parse(f,true).Key==p.Key));
            foreach(var pair in beside)
            {
                if(pair.Key.Split('\\').Any(x=>x.StartsWith(".") || DirectPublisher.Archived(x) || Names.Equals(x,"tests")))continue;
                if(Names.Equals(Path.GetExtension(pair.Key),".dll") && (dedicated || Names.Equals(pair.Key,name+".dll")))
                    selected.Add(pair.Key,pair.Value);
                else if(dedicated && Names.Equals(Path.GetDirectoryName(pair.Key),"Tooltips") &&
                    new[]{".mp4",".wmv"}.Contains(Path.GetExtension(pair.Key),Names))selected.Add(pair.Key,pair.Value);
            }

            string[] required;
            if(Inputs.TryGetValue(p.Key,out required))
                foreach(string relative in required)
                {
                    Func<Stream> open;
                    if(!beside.TryGetValue(relative,out open))
                    {
                        string file=Files.Child(output,relative);
                        if(!loose || !File.Exists(file))throw new IOException("Required file missing for "+name+": "+relative);
                        open=Disk(file);
                    }
                    selected.Add(relative,open);
                }
            // A macro with additional custom data can declare the exact relative
            // paths in <macro>.runtime.txt. The list itself stays with the build.
            Func<Stream> list;
            if(beside.TryGetValue(name+".runtime.txt",out list))
            {
                using(var reader=new StreamReader(list()))
                {
                    string line;
                    while((line=reader.ReadLine())!=null)
                    {
                        line=line.Trim();
                        if(line=="" || line.StartsWith("#"))continue;
                        string file=SafeName(line);
                        if(Files.ExcludedRelativeFile(file) || file.Split('\\').Any(x=>x.StartsWith(".")) ||
                            new[]{".zip",".exe",".cmd",".bat",".ps1",".msi",".lnk"}.Contains(Path.GetExtension(file),Names))
                            throw new IOException("Invalid runtime data file: "+file);
                        Func<Stream> open;
                        if(!beside.TryGetValue(file,out open))
                        {
                            string path=Files.Child(output,file);
                            if(!loose || !File.Exists(path))throw new IOException("Missing runtime data: "+file);
                            open=Disk(path);
                        }
                        selected[file]=open;
                    }
                }
            }
            // Prefer documentation shipped with this exact release. Some
            // builds keep the README in the project above Compiled Executables.
            foreach(var file in beside.Concat(files))
                if(Readme.IsMatch(file.Key) && !selected.ContainsKey(file.Key))selected.Add(file.Key,file.Value);
            if(!selected.Keys.Any(x=>Readme.IsMatch(x)))
            {
                string project=Names.Equals(Path.GetFileName(output),"Compiled Executables")?Path.GetDirectoryName(output):output;
                if(Files.Inside(builds,project) || Names.Equals(Files.Full(builds),Files.Full(project)))
                    foreach(string file in Directory.GetFiles(project))
                        if(Readme.IsMatch(Path.GetFileName(file)))selected.Add(Path.GetFileName(file),Disk(file));
            }
        }

        static void WriteFile(string path,Func<Stream> open,string expected)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var input=open())
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                input.CopyTo(output);
            if(Files.Hash(path)!=expected)throw new IOException("File changed during publication: "+path);
        }

        internal void Stage(string folder)
        {
            foreach(var item in selected)WriteFile(Files.Child(folder,item.Key),item.Value,hashes[item.Key]);
        }

        // When converting v1 distributions retain all original file contents
        // in the private history, with no ZIP left in the published tree.
        internal static void ArchiveZip(string source,string folder,string key)
        {
            using(var archive=ZipFile.OpenRead(source))
            {
                var files=ZipFiles(archive,true);
                if(!files.Keys.Any(f=>Names.Equals(Path.GetExtension(f),".exe") && ReleaseName.Parse(Path.GetFileName(f),true).Key==key))
                    throw new IOException("Old ZIP has no matching macro. Move it aside first: "+source);
                foreach(var item in files)WriteFile(Files.Child(folder,item.Key),item.Value,Digest(item.Value));
            }
        }
    }
}
