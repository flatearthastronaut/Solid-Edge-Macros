using System;
using System.IO;
using System.Xml.Linq;

namespace Hammill.MacroLauncher
{
    // The launcher and the user edition of Macro Manager share this one file.
    // Never write an admin build/publish preference or modify the chosen folders.
    internal sealed class MacroFolders
    {
        private readonly string settings, documents;
        internal readonly string Local, Shared;

        internal MacroFolders(string settings, string documents)
        {
            this.settings = settings;
            this.documents = documents;
            Local = MacroCatalog.ManagerFolder(settings,documents);
            Shared = MacroCatalog.ManagerSourceFolder(settings);
        }

        private static string Normalize(string path, string label)
        {
            string full = MacroCatalog.FullFolder(path,label);
            return full.Length == Path.GetPathRoot(full).Length ? full : full.TrimEnd('\\');
        }

        private static bool Same(string a, string b)
        { return String.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        private static void ValidateFolder(string path, string original)
        {
            // An offline share must not prevent changing just the local folder.
            if (Same(path, original)) return;
            if (!Directory.Exists(path))
            {
                throw new IOException("Folder is unavailable. Check the path and access rights.\r\n" + path);
            }
            MacroCatalog.Child(path, ".se-manager"); // check ancestors for links, like Macro Manager
        }

        internal void Save(string local, string shared)
        {
            local = Normalize(local,"Local macro");
            shared = Normalize(shared,"Shared network");
            if (Same(local, Path.GetPathRoot(local)))
                throw new IOException("Choose a dedicated macro folder inside the drive.");
            string left = local.TrimEnd('\\') + "\\", right = shared.TrimEnd('\\') + "\\";
            if (left.StartsWith(right,StringComparison.OrdinalIgnoreCase) || right.StartsWith(left,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose separate local and shared folders. Neither can be inside the other.");
            ValidateFolder(local,Local);
            ValidateFolder(shared,Shared);
            if (File.Exists(Path.Combine(local,".se-manager-categories.xml")) || Directory.Exists(Path.Combine(local,".se-publisher")))
                throw new IOException("This looks like a publish folder. Choose a local folder containing your installed macros.");

            // Avoid silently overwriting a concurrent edit from the user manager.
            var current = new MacroFolders(settings,documents);
            if (!Same(current.Local, Local) || !Same(current.Shared, Shared))
                throw new IOException("Macro Manager changed the folders. Close and reopen Macro folder before saving.");
            if (Same(Local,local) && Same(Shared,shared) && File.Exists(settings)) return;

            var xml = File.Exists(settings) ? MacroCatalog.ReadXml(settings) : new XDocument(new XElement("settings"));
            xml.Root.SetElementValue("local",local);
            xml.Root.SetElementValue("source",shared);
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            string temp = settings + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                xml.Save(temp);
                if (File.Exists(settings)) File.Replace(temp,settings,null);
                else File.Move(temp,settings);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
