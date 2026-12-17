using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Hammill.MacroLauncher
{
    // This is deliberately independent of Solid Edge: discovery must never execute a macro.
    internal sealed class MacroEntry
    {
        public string Key, Name, Path, IconPath, VideoPath, Group = "Installed macros", Environments = "part,assembly,draft,sheetmetal";
        public string Version;
        public bool Manual;
        public int CommandId { get; set; }
    }

    internal sealed class MacroCatalog
    {
        public string Folder = "";
        internal bool Direct;
        public readonly List<MacroEntry> Entries = new List<MacroEntry>();
        public readonly List<string> Notices = new List<string>();

        internal static XDocument ReadXml(string path)
        {
            // Configuration is data. Never resolve external entities or allow unbounded documents.
            var options = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4000000 };
            using (var reader = XmlReader.Create(path, options)) return XDocument.Load(reader);
        }

        public static string ManagerFolder(string settingsPath, string documentsFolder)
        {
            string path = System.IO.Path.Combine(documentsFolder, "Add-ins");
            if (File.Exists(settingsPath))
            {
                var root = ReadXml(settingsPath).Root;
                if (root == null || root.Name != "settings") throw new InvalidDataException("Unexpected Macro Manager settings format.");
                string configured = (string)root.Element("local");
                if (!String.IsNullOrWhiteSpace(configured)) path = configured.Trim();
            }
            // Read the USER manager's local field, never the admin publisher's destination/source.
            return FullFolder(path, "Local macro");
        }

        internal static string FamilyKey(string name)
        { return Regex.Replace(name, @"[\s_.-]+", "").ToLowerInvariant(); }

        internal static string ManagerSourceFolder(string settingsPath)
        {
            // Match the USER manager's Available folder and default migration
            // (Macro-Addin-Manager/Diagnostics.cs). The admin source is a builds
            // folder, so never consult its settings for shared configuration.
            string configured = null;
            if (File.Exists(settingsPath))
            {
                var root = ReadXml(settingsPath).Root;
                if (root == null || root.Name != "settings") throw new InvalidDataException("Unexpected Macro Manager settings format.");
                configured = (string)root.Element("source");
            }
            string path = String.IsNullOrWhiteSpace(configured) ? "" : configured.Trim();
            if (path.Length == 0 || path.TrimEnd('\\').Equals(@"H:\solid_edge\Coop\internal\Macros and Add-ins", StringComparison.OrdinalIgnoreCase))
                path = @"H:\Coop\internal\Macros and Add-ins";
            return FullFolder(path, "Shared network");
        }

        internal static string FullFolder(string path, string label)
        {
            path = path.Trim();
            // IsPathRooted alone also accepts C:relative and \relative.
            if (path.StartsWith(@"\\?\") || path.StartsWith(@"\\.\") || !Regex.IsMatch(path, @"^(?:[A-Za-z]:[\\/]|\\\\[^\\/]+[\\/][^\\/]+(?:[\\/]|$))"))
                throw new InvalidDataException(label + " folder must be a full drive or UNC path.");
            return System.IO.Path.GetFullPath(path);
        }

        internal static bool Versioned(string name)
        { return Regex.IsMatch(name, @"^(.*?)[\s_.-]*[vV]?(\d+(?:\.\d+){1,3})$"); }

        internal static string Child(string root, string relative)
        {
            if (String.IsNullOrWhiteSpace(relative) || System.IO.Path.IsPathRooted(relative) || relative.IndexOf(':') >= 0)
                throw new InvalidDataException("Invalid relative macro path: " + relative);
            string parent = System.IO.Path.GetFullPath(root).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
            string result = System.IO.Path.GetFullPath(System.IO.Path.Combine(parent, relative));
            if (!result.StartsWith(parent, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Macro path leaves its install folder: " + relative);
            // Match the manager's no-junction policy; a manifest must not redirect execution elsewhere.
            for (string p = result; p != null; p = System.IO.Path.GetDirectoryName(p))
                if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked paths are not supported: " + p);
            return result;
        }

        internal static bool StableExecutable(string relative)
        {
            if (!System.IO.Path.GetExtension(relative).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            var parts = relative.Split('\\', '/');
            if (parts.Any(p => p.StartsWith(".") || new[] { "exclude", "tests", "backups" }.Contains(p.ToLowerInvariant()))) return false;
            if (Versioned(System.IO.Path.GetFileNameWithoutExtension(relative))) return false;
            return !parts.Take(parts.Length - 1).Any(Versioned);
        }

        internal static string DisplayText(string text)
        {
            if (String.IsNullOrWhiteSpace(text) || text.Any(Char.IsControl) || text.Contains("\\"))
                throw new InvalidDataException("Invalid ribbon label: " + text);
            return text.Trim();
        }

        public static MacroCatalog Scan(string settingsPath, string documentsFolder)
        {
            try
            {
                string approved = MacroFolders.ApprovedShare(settingsPath);
                if (approved.Length == 0) return ScanFolder(ManagerFolder(settingsPath, documentsFolder));
                if (!MacroFolders.Same(approved, ManagerSourceFolder(settingsPath)))
                    throw new IOException("The shared folder changed. Review it in Macro folder and save the launch choice again.");
                return ScanFolder(approved,true);
            }
            catch (Exception error)
            {
                var failed = new MacroCatalog();
                failed.Notices.Add("Macro discovery stopped: " + error.Message);
                return failed;
            }
        }

        internal static MacroCatalog ScanFolder(string folder, bool direct = false, string requestedKey = null)
        {
            var result = new MacroCatalog { Folder = folder, Direct = direct };
            try
            {
                if (MacroFolders.Same(folder,Path.GetPathRoot(folder)))
                    throw new IOException("Choose a dedicated macro folder inside the drive or share.");
                if (!Directory.Exists(folder)) throw new IOException("Macro folder is unavailable: " + folder);
                string control = Child(result.Folder, ".se-manager");
                if (direct && Directory.Exists(control)) throw new IOException("Choose the shared publish folder for direct launch.");
                if (!direct && (Directory.Exists(Path.Combine(folder,".se-publisher")) || File.Exists(Path.Combine(folder,".se-manager-categories.xml"))))
                    throw new IOException("Choose this folder under Shared network folder and enable direct launch.");
                var manual = new ManualMacros(folder);
                var overrides = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
                string configPath = Child(result.Folder, "HammillMacros.xml");
                if (File.Exists(configPath))
                {
                    var config = ReadXml(configPath).Root;
                    if (config == null || config.Name != "macros") throw new InvalidDataException("HammillMacros.xml must have a macros root.");
                    foreach (var item in config.Elements("macro"))
                    {
                        string key = (string)item.Attribute("package");
                        if (String.IsNullOrWhiteSpace(key) || overrides.ContainsKey(key)) throw new InvalidDataException("Missing or duplicate package in HammillMacros.xml.");
                        overrides.Add(key, item);
                    }
                }
                string[] records = !direct && Directory.Exists(control) ? Directory.GetFiles(control, "*.xml") : new string[0];
                foreach (string file in records.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    string key = Path.GetFileNameWithoutExtension(file);
                    manual.Reserve(key);
                    try
                    {
                        Child(control, System.IO.Path.GetFileName(file));
                        var package = ReadXml(file).Root;
                        // stableCopies=1 is emitted only for the Solid Edge Macros category by v1.11+.
                        // Add-ins, Windows programs and transaction records are not launcher entries.
                        if (package == null || package.Name != "package") continue;
                        // Reserve every package's files before filtering by category or
                        // visibility. Manual discovery must not undo those choices.
                        var owned = package.Elements("file").Select(x => (string)x.Attribute("path")).Where(x => !String.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        manual.ReserveFiles(owned);
                        if ((string)package.Attribute("stableCopies") != "1") continue;
                        XElement option; overrides.TryGetValue(key, out option);
                        if (option != null && option.Attribute("enabled") != null && !Boolean.Parse((string)option.Attribute("enabled"))) continue;
                        var candidates = owned.Where(StableExecutable).ToList();
                        string requested = option == null ? null : (string)option.Attribute("path");
                        if (!String.IsNullOrWhiteSpace(requested)) candidates = candidates.Where(x => x.Equals(requested, StringComparison.OrdinalIgnoreCase)).ToList();
                        else candidates = candidates.Where(x => FamilyKey(System.IO.Path.GetFileNameWithoutExtension(x)).Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
                        // A package may include helper EXEs. Only its main family-matching executable,
                        // or an explicitly selected manifest-owned stable executable, gets a button.
                        if (candidates.Count != 1) { result.Notices.Add(key + ": no unique stable main EXE; select its path in HammillMacros.xml or repair it in Macro Manager."); continue; }
                        string path = Child(result.Folder, candidates[0]);
                        if (!File.Exists(path)) { result.Notices.Add(key + ": stable EXE is missing; repair it in Macro Manager."); continue; }
                        result.AddEntry(key,path,candidates[0],option,owned,(string)package.Attribute("version"));
                    }
                    catch (Exception error) { result.Notices.Add(System.IO.Path.GetFileName(file) + ": " + error.Message); }
                }
                manual.Discover(result, overrides, requestedKey);
                result.Entries.Sort((x, y) => StringComparer.OrdinalIgnoreCase.Compare(x.Name, y.Name));
            }
            catch (Exception error) { result.Entries.Clear(); result.Notices.Add("Macro discovery stopped: " + error.Message); }
            return result;
        }

        internal string ResolveExecutable(MacroEntry entry)
        {
            if (Direct)
            {
                // Bind clicks to the startup share and family. A publisher can
                // replace the numbered EXE or revoke its category mid-session.
                var latest = ScanFolder(Folder,true,entry.Key);
                var match = latest.Entries.SingleOrDefault();
                if (match == null || match.Environments != entry.Environments)
                    throw new IOException(entry.Name + " is unavailable. Check Macro folder and refresh the preview.\r\n" +
                        (latest.Notices.FirstOrDefault() ?? Folder));
                entry = match;
            }
            string relative = entry.Path.Substring(Folder.TrimEnd('\\','/').Length + 1);
            string path = Child(Folder,relative);
            if (!File.Exists(path)) throw new FileNotFoundException("This macro file is missing. Check Macro folder and restart Solid Edge.", path);
            return path;
        }

        // Apply the same ribbon labels, environment filters, icons and tooltips
        // regardless of how the macro arrived. Only managed icons require ownership.
        internal void AddEntry(string key, string path, string relative, XElement option, List<string> owned, string version, bool launchOnly = false)
        {
            string label = Path.GetFileNameWithoutExtension(path);
            if (owned == null) label = ManualMacros.BaseName(label);
            var entry = new MacroEntry { Key = key, Path = path, Name = DisplayText(option == null ? label : ((string)option.Attribute("name") ?? label)) };
            if (Direct) entry.Group = "Shared macros";
            if (option != null)
            {
                if (option.Attribute("group") != null) entry.Group = DisplayText((string)option.Attribute("group"));
                if (option.Attribute("environments") != null)
                {
                    var env = ((string)option.Attribute("environments")).ToLowerInvariant().Split(',').Select(x => x.Trim()).Distinct().OrderBy(x => x).ToArray();
                    if (env.Length == 0 || env.Any(x => !new[] { "part", "assembly", "draft", "sheetmetal" }.Contains(x))) throw new InvalidDataException("Unknown macro environment for " + key);
                    entry.Environments = String.Join(",", env);
                }
            }
            entry.Version = version;
            entry.Manual = owned == null;
            // Rechecking a shared button only needs the executable and its
            // eligibility. Avoid artwork and tooltip network I/O on every click.
            if (launchOnly) { Entries.Add(entry); return; }
            string customIcon = option == null ? null : (string)option.Attribute("icon");
            if (!String.IsNullOrWhiteSpace(customIcon))
            {
                entry.IconPath = Child(Folder, customIcon);
                if (!File.Exists(entry.IconPath)) throw new FileNotFoundException("Configured icon is missing.", entry.IconPath);
            }
            else
            {
                // Published EXEs often keep a versioned filename alongside
                // unnumbered artwork (for example Turbo Callouts.png).
                var stems = new List<string> { relative };
                if (Direct) stems.Add(Path.Combine(Path.GetDirectoryName(relative),label + ".exe"));
                foreach (string stem in stems.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    foreach (string extension in new[] { ".png", ".ico", ".bmp" })
                    {
                        string icon = Path.ChangeExtension(stem, extension);
                        if ((owned == null || owned.Contains(icon, StringComparer.OrdinalIgnoreCase)) && File.Exists(Path.Combine(Folder,icon))) { entry.IconPath = Child(Folder, icon); break; }
                    }
                    if (entry.IconPath != null) break;
                }
            }
            try { entry.VideoPath = VideoTooltip.Discover(entry.Path, entry.Name); }
            catch(Exception error) { Notices.Add(entry.Name + ": tooltip unavailable: " + error.Message); }
            Entries.Add(entry);
        }

        internal static string Hash(byte[] bytes)
        { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }

        internal string RibbonSignature()
        {
            // EXE contents/version are intentionally absent: a normal macro update keeps its button.
            // Changing the default button layout must invalidate SE's saved GUI
            // even when the installed macro list and icon files are unchanged.
            // Resource format and DPI sizes are part of the cached presentation.
            // An upgrade must rebuild both SE's GUI and our resource DLL even
            // when the installed macros and their original artwork are unchanged.
            var lines = new List<string> { "hammill-launcher-ribbon-v13-shared-macros", Folder.ToLowerInvariant() };
            foreach (var entry in Entries.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                string icon = "default";
                try { if (entry.IconPath != null) icon = Hash(File.ReadAllBytes(entry.IconPath)); } catch { icon = "unavailable"; }
                string target = Direct ? entry.Key : entry.Path.ToLowerInvariant();
                lines.Add(entry.Key + "|" + target + "|" + entry.Name + "|" + entry.Group + "|" + entry.Environments + "|" + icon + (entry.VideoPath == null ? "" : "|video:" + entry.VideoPath));
            }
            return Hash(Encoding.UTF8.GetBytes(String.Join("\n", lines)));
        }
    }
}
