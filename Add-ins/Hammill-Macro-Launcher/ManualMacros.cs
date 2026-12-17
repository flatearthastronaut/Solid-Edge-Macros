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
            "Exclude","tests","backups","backup","!OLD-OBS","Tooltips","Shared Configuration","Assets","lib","obj","bin",
            "archive","archives","Windows Programs","Solid Edge Add-ins"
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
            public int Preference;
        }

        private readonly HashSet<string> published = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Candidate> archives = new List<Candidate>();
        private const string Categories = ".se-manager-categories.xml";

        private static string Key(string stem) { return MacroCatalog.FamilyKey(BaseName(stem)); }

        // Use the same package identities as Admin Manager. Reject bad metadata
        // instead of accidentally treating a Windows program as a manual macro.
        private void ReadCategories()
        {
            var categories = MacroCatalog.ReadXml(MacroCatalog.Child(root,Categories)).Root;
            if (categories == null || categories.Name != "categories") throw new InvalidDataException("Invalid " + Categories);
            foreach (var item in categories.Elements("package"))
            {
                string key = MacroCatalog.FamilyKey((string)item.Attribute("key") ?? "");
                string category = (string)item.Attribute("category");
                if (key.Length == 0 || published.Contains(key) || blocked.Contains(key) ||
                    (category != "Solid Edge Macros" && category != "Windows Programs" && category != "Solid Edge Add-ins"))
                    throw new InvalidDataException("Invalid or duplicate package in " + Categories + ": " + key);
                if (category == "Solid Edge Macros") published.Add(key);
                else blocked.Add(key);
            }
        }

        private static bool UtilityName(string name)
        {
            string key = Key(name);
            return Utility.IsMatch(BaseName(name)) || key == "semacromanager" || key == "semacromanageradmin" ||
                key == "hammillmacrocatalogcheck" || key == "hammillmacrolauncher";
        }

        // Read each directory once. Never descend into hidden folders, junctions,
        // manager state, registration packages or excluded trees. A denied child
        // is reported without hiding accessible siblings.
        private void Collect(DirectoryInfo folder, string relative, string package, List<Candidate> found, MacroCatalog result)
        {
            FileSystemInfo[] items;
            try { items = folder.GetFileSystemInfos(); }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                result.Notices.Add("Could not scan " + folder.FullName + ": " + ex.Message);
                return;
            }
            bool top = relative.Length == 0;
            var names = new HashSet<string>(items.Select(x => x.Name),StringComparer.OrdinalIgnoreCase);
            if (top && result.Direct && names.Contains(Categories)) ReadCategories();
            if (!top && (names.Contains("Register.cmd") || names.Contains("UNRegister.cmd") ||
                names.Contains(".se-manager") || names.Contains(".se-publisher") || names.Contains(Categories))) return;

            string folderKey = top ? "" : Key(folder.Name);
            // Packaging often places the main EXE plus support tools below
            // <macro>\Compiled Executables. Match the enclosing macro there.
            if (relative.IndexOf('\\') >= 0 && folder.Name.Equals("Compiled Executables",StringComparison.OrdinalIgnoreCase))
                folderKey = Key(folder.Parent.Name);
            if (published.Contains(folderKey)) package = folderKey;
            var here = new List<Candidate>();
            var children = new List<DirectoryInfo>();
            foreach (var item in items)
            {
                if (item.Name.StartsWith(".") || (item.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue;
                var child = item as DirectoryInfo;
                if (child != null)
                {
                    if (Skip.Contains(child.Name) || blocked.Contains(Key(child.Name)) || UtilityName(child.Name) ||
                        (top && managedFolders.Contains(child.Name))) continue;
                    // Preserve the original, narrow local search. Only the
                    // explicitly selected shared tree gets recursive discovery.
                    if (result.Direct || top || (relative.IndexOf('\\') < 0 && child.Name.Equals("Compiled Executables",StringComparison.OrdinalIgnoreCase)))
                        children.Add(child);
                    continue;
                }
                bool zip = result.Direct && item.Extension.Equals(".zip",StringComparison.OrdinalIgnoreCase);
                if (!zip && !item.Extension.Equals(".exe",StringComparison.OrdinalIgnoreCase)) continue;
                string stem = Path.GetFileNameWithoutExtension(item.Name);
                string key = Key(stem);
                if (key.Length == 0 || blocked.Contains(key) || reserved.Contains(key) || UtilityName(stem)) continue;
                if ((zip && !published.Contains(key)) || (package != null && key != package)) continue;

                // Look through intermediate folders such as Compiled Executables
                // for the nearest numbered release of this same macro.
                Match release = Release.Match(stem);
                bool wrapped = false, stable = !release.Success;
                foreach (string part in relative.Split('\\').Reverse())
                {
                    if (Key(part) != key) continue;
                    wrapped = true;
                    if (!release.Success) release = Release.Match(part);
                }
                Version version = null;
                if (release.Success && !Version.TryParse(release.Groups[2].Value,out version)) continue;
                // Prefer the packaged copy with its companions over a loose EXE
                // of the same release. Leave unrelated equal copies ambiguous.
                int preference = result.Direct && wrapped ? (stable ? 2 : 1) : 0;
                (zip ? archives : here).Add(new Candidate { Key=key, Relative=Path.Combine(relative,item.Name), Version=version, Preference=preference });
            }
            if (!top && here.Any(x=>x.Key == folderKey))
            {
                here.RemoveAll(x=>x.Key != folderKey);
                if (result.Direct) package = folderKey;
            }
            found.AddRange(here);
            foreach (var child in children)
                Collect(child,Path.Combine(relative,child.Name),package,found,result);
        }

        internal void Discover(MacroCatalog result, Dictionary<string,XElement> overrides, string requestedKey)
        {
            var found = new List<Candidate>();
            var directory = new DirectoryInfo(root);
            if (Skip.Contains(directory.Name) || directory.Name.StartsWith(".")) return;
            Collect(directory,"",null,found,result);
            if (requestedKey == null)
            {
                var available=found.ToLookup(x=>x.Key);
                foreach (var group in archives.GroupBy(x=>x.Key))
                {
                    var newest=group.OrderByDescending(x=>x.Version).First();
                    if (!available[group.Key].Any(x=>newest.Version == null || newest.Version.CompareTo(x.Version) <= 0))
                        result.Notices.Add("Extract " + newest.Relative + " with its support files into a shared subfolder.");
                }
            }
            foreach (var family in found.GroupBy(x=>x.Key))
            {
                if (requestedKey != null && family.Key != requestedKey) continue;
                try
                {
                    XElement option; overrides.TryGetValue(family.Key,out option);
                    if (option != null && option.Attribute("enabled") != null && !Boolean.Parse((string)option.Attribute("enabled"))) continue;
                    string requested = option == null ? null : (string)option.Attribute("path");
                    var choices = family.Where(x=>String.IsNullOrWhiteSpace(requested) || x.Relative.Equals(requested,StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(x=>!result.Direct && x.Version == null).ThenByDescending(x=>x.Version)
                        .ThenByDescending(x=>x.Preference).ToList();
                    if (choices.Count == 0 || (choices.Count > 1 && Equals(choices[0].Version,choices[1].Version) &&
                        choices[0].Preference == choices[1].Preference))
                    {
                        result.Notices.Add(family.Key + ": choose one macro EXE using its path in HammillMacros.xml.");
                        continue;
                    }
                    Candidate selected = choices[0];
                    string path = MacroCatalog.Child(root,selected.Relative);
                    if (File.Exists(path)) result.AddEntry(family.Key,path,selected.Relative,option,null,
                        selected.Version == null ? "" : selected.Version.ToString(),requestedKey != null);
                }
                catch (Exception ex) { result.Notices.Add(family.Key + ": " + ex.Message); }
            }
        }
    }
}
