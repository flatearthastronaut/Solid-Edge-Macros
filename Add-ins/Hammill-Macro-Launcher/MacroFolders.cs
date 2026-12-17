using System;
using System.IO;
using System.Xml.Linq;

namespace Hammill.MacroLauncher
{
    // The user manager rewrites settings.xml on refresh. Keep the launcher's
    // opt-in beside it, pinned to the share the operator actually reviewed.
    // A publish folder must never become the manager's install destination.
    internal sealed class MacroFolders
    {
        private readonly string settings, documents, approved;
        internal readonly string Local, Shared;
        internal bool Direct { get { return Same(approved,Shared); } }

        internal MacroFolders(string settings, string documents)
        {
            this.settings = settings;
            this.documents = documents;
            Local = MacroCatalog.ManagerFolder(settings,documents);
            Shared = MacroCatalog.ManagerSourceFolder(settings);
            approved = ApprovedShare(settings);
        }

        internal static string ApprovedShare(string settings)
        {
            string file = settings + ".shared-macros.xml";
            if (!File.Exists(file)) return "";
            var root = MacroCatalog.ReadXml(file).Root;
            if (root == null || root.Name != "sharedMacros") throw new InvalidDataException("Invalid shared macro preference.");
            return Normalize(root.Value,"Shared macro");
        }

        private static string Normalize(string path, string label)
        {
            string full = MacroCatalog.FullFolder(path,label);
            return full.Length == Path.GetPathRoot(full).Length ? full : full.TrimEnd('\\');
        }

        internal static bool Same(string a, string b)
        { return String.Equals(a.TrimEnd('\\','/'), b.TrimEnd('\\','/'), StringComparison.OrdinalIgnoreCase); }

        private static void ValidateFolder(string path)
        {
            if (!Directory.Exists(path))
                throw new IOException("Folder is unavailable. Check the path and access rights.\r\n" + path);
            MacroCatalog.Child(path, ".se-manager"); // check ancestors for links, like Macro Manager
        }

        internal void Save(string local, string shared, bool direct = false)
        {
            shared = Normalize(shared,"Shared network");
            local = Normalize(direct ? Local : local,"Local macro");
            // Also accept selecting the same location in both boxes. Retain the
            // original install path, even when a user pasted the share over it.
            if (Same(local,shared))
            {
                direct = true;
                local = Same(Local,shared) ? Path.Combine(documents,"Add-ins") : Local;
            }
            if (Same(local, Path.GetPathRoot(local)) || (direct && Same(shared,Path.GetPathRoot(shared))))
                throw new IOException("Choose a dedicated macro folder inside the drive or share.");
            string left = local.TrimEnd('\\') + "\\", right = shared.TrimEnd('\\') + "\\";
            if (left.StartsWith(right,StringComparison.OrdinalIgnoreCase) || right.StartsWith(left,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Macro Manager's installation and shared folders must be separate. Neither can be inside the other.");
            // An offline share must not prevent changing just the local folder.
            if (direct || !Same(shared,Shared)) ValidateFolder(shared);
            if (!direct)
            {
                if (!Same(local,Local)) ValidateFolder(local);
                if (File.Exists(Path.Combine(local,".se-manager-categories.xml")) || Directory.Exists(Path.Combine(local,".se-publisher")))
                    throw new IOException("Select the publish folder under Shared network folder and enable direct launch.");
            }
            else if (Directory.Exists(Path.Combine(shared,".se-manager")))
                throw new IOException("This is a Macro Manager installation. Choose the shared publish folder for direct launch.");

            var current = new MacroFolders(settings,documents);
            if (!Same(current.Local,Local) || !Same(current.Shared,Shared) || !Same(current.approved,approved))
                throw new IOException("Macro settings changed. Close and reopen Macro folder before saving.");

            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            if (!Same(Local,local) || !Same(Shared,shared) || !File.Exists(settings))
            {
                var xml = File.Exists(settings) ? MacroCatalog.ReadXml(settings) : new XDocument(new XElement("settings"));
                xml.Root.SetElementValue("local",local);
                xml.Root.SetElementValue("source",shared);
                Write(settings,xml);
            }
            string preference = settings + ".shared-macros.xml";
            if (!direct && approved.Length != 0) File.Delete(preference);
            else if (direct && !Same(approved,shared)) Write(preference,new XDocument(new XElement("sharedMacros",shared)));
        }

        private static void Write(string path, XDocument xml)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                xml.Save(temp);
                if (File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
