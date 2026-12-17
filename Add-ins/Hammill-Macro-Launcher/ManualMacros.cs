using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Hammill.MacroLauncher
{
    // Discovery reads names and metadata only. It never moves or runs an EXE
    // and never writes manager manifests for manually copied programs.
    internal sealed class ManualMacros
    {
        private readonly string root;
        private readonly HashSet<string> reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> managedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Regex Release = new Regex(@"^(.*?)[\s_.-]*[vV]?(\d+(?:\.\d+){1,3})$");
        private static readonly Regex Utility = new Regex(
            @"^(?:se macro manager(?: admin)?|hammill macro catalog check|setup|installer|install|uninstall|unins\d*|update|updater|register|unregister|helper)$|(?:^|[ ._-])(?:helper|installer|updater|setup|uninstaller)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Exclude","tests","backups","backup","!OLD-OBS","Tooltips","Shared Configuration","Assets","lib","obj","bin"
        };

        internal ManualMacros(string folder) { root = folder; }
        internal void Reserve(string key) { reserved.Add(MacroCatalog.FamilyKey(key)); }
        internal void ReserveFiles(IEnumerable<string> files)
        {
            foreach (string file in files)
            {
                string[] parts = file.Split('\\','/');
                if (parts.Length > 1) managedFolders.Add(parts[0]);
                if (Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase))
                    Reserve(BaseName(Path.GetFileNameWithoutExtension(file)));
            }
        }

        internal static string BaseName(string stem)
        {
            Match m = Release.Match(stem);
            return m.Success ? m.Groups[1].Value.TrimEnd(' ','.','-','_') : stem;
        }

        private sealed class Candidate
        {
            public string Relative, Key;
            public Version Version;
        }

        // Look in the selected folder, direct macro subfolders and their usual
        // Compiled Executables wrappers. Do not recursively crawl a user's drive.
        private void Collect(string relative, List<Candidate> found, MacroCatalog result)
        {
            try
            {
                string folder = relative == "" ? root : MacroCatalog.Child(root,relative);
                // Legacy add-ins can leave Register.cmd in the user's root.
                // Only skip registration directories below that mixed-use root.
                var here = new List<Candidate>();
                foreach (string path in Directory.GetFiles(folder,"*.exe"))
                {
                    string file = Path.GetFileName(path);
                    if (!Path.GetExtension(file).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                        file.StartsWith(".") || (File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) != 0) continue;
                    string stem = Path.GetFileNameWithoutExtension(file), name = BaseName(stem);
                    string key = MacroCatalog.FamilyKey(name);
                    if (key.Length == 0 || reserved.Contains(key) || Utility.IsMatch(name)) continue;
                    Match m = Release.Match(stem);
                    // A copied ZIP can contain an unnumbered main executable
                    // under a numbered wrapper. Prefer a fully stable path.
                    string wrapper = relative.Split('\\')[0];
                    if (!m.Success && MacroCatalog.FamilyKey(BaseName(wrapper)) == key) m = Release.Match(wrapper);
                    Version version = null;
                    if (m.Success && !Version.TryParse(m.Groups[2].Value, out version)) continue;
                    here.Add(new Candidate { Key = key, Relative = Path.Combine(relative,file), Version = version });
                }

                // In a multi-EXE package prefer the family named by its folder.
                // A loose collection at the root can contain many different tools.
                if (relative != "")
                {
                    string key = MacroCatalog.FamilyKey(BaseName(relative.Split('\\')[0]));
                    if (here.Any(x => x.Key == key)) here.RemoveAll(x => x.Key != key);
                }
                found.AddRange(here);
            }
            catch (Exception ex) { result.Notices.Add("Could not scan " + (relative == "" ? root : relative) + ": " + ex.Message); }
        }

        internal void Discover(MacroCatalog result, Dictionary<string,XElement> overrides)
        {
            var found = new List<Candidate>();
            string rootName = Path.GetFileName(root.TrimEnd('\\','/'));
            if (Skip.Contains(rootName) || rootName.StartsWith(".") || Directory.Exists(Path.Combine(root,".se-publisher")) ||
                File.Exists(Path.Combine(root,".se-manager-categories.xml")) ||
                root.TrimEnd('\\','/').Equals(Path.GetPathRoot(root).TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase)) return;
            Collect("",found,result);
            DirectoryInfo[] directories;
            try { directories = new DirectoryInfo(root).GetDirectories(); }
            catch (IOException error) { result.Notices.Add(error.Message); directories = new DirectoryInfo[0]; }
            catch (UnauthorizedAccessException error) { result.Notices.Add(error.Message); directories = new DirectoryInfo[0]; }
            foreach (var dir in directories)
            {
                string name = dir.Name;
                if (name.StartsWith(".") || Skip.Contains(name) || managedFolders.Contains(name) ||
                    (dir.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) != 0) continue;
                if (File.Exists(Path.Combine(dir.FullName,"Register.cmd")) || File.Exists(Path.Combine(dir.FullName,"UNRegister.cmd"))) continue;
                Collect(name,found,result);
                string nested = Path.Combine(name,"Compiled Executables");
                if (Directory.Exists(Path.Combine(root,nested))) Collect(nested,found,result);
            }
            foreach (var family in found.GroupBy(x=>x.Key))
            {
                try
                {
                    XElement option; overrides.TryGetValue(family.Key,out option);
                    if (option != null && option.Attribute("enabled") != null && !Boolean.Parse((string)option.Attribute("enabled"))) continue;
                    string requested = option == null ? null : (string)option.Attribute("path");
                    var choices = family.Where(x=>String.IsNullOrWhiteSpace(requested) || x.Relative.Equals(requested,StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(x=>x.Version == null).ThenByDescending(x=>x.Version).ToList();
                    if (choices.Count == 0 || (choices.Count > 1 && Equals(choices[0].Version, choices[1].Version)))
                    {
                        result.Notices.Add(family.Key + ": choose one manual EXE using its path in HammillMacros.xml.");
                        continue;
                    }
                    Candidate selected = choices[0];
                    string path = MacroCatalog.Child(root, selected.Relative);
                    if (File.Exists(path)) result.AddEntry(family.Key,path,selected.Relative,option,null,
                        selected.Version == null ? "" : selected.Version.ToString());
                }
                catch (Exception ex) { result.Notices.Add(family.Key + ": " + ex.Message); }
            }
        }
    }
}
