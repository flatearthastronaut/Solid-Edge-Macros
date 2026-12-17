using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace CoopManager
{
    // This is a shared, administrator-editable configuration, not a program release.
    // Seed it from the launcher package once; later publications must not replace
    // the shop's live edits with the default list included in a newer build.
    internal static class SupportingFiles
    {
        internal const string Styles = "Hammill.DimensionStyles.txt";
        internal const string Subfixes = "Hammill.Subfixes.txt";
        static readonly ReleaseName FirstStyles = ReleaseName.Parse("Launcher-v0.6", false);
        static readonly ReleaseName FirstSubfixes = ReleaseName.Parse("Launcher-v0.12", false);

        // Older launcher releases do not ship both lists. Apply the same
        // version gates to publishing, status, installation and the manifest.
        internal static System.Collections.Generic.IEnumerable<string> Required(Package package)
        {
            if (package.Key != "hammillmacrolauncher") yield break;
            if (ReleaseName.Compare(package.Release, FirstStyles) >= 0) yield return Styles;
            if (ReleaseName.Compare(package.Release, FirstSubfixes) >= 0) yield return Subfixes;
        }

        static bool IsSeed(string relative, string name)
        {
            string normalized = relative.Replace('/', '\\');
            string expected = "Shared Configuration\\" + name;
            return !Files.ExcludedRelativeFile(normalized) &&
                (normalized.Equals(expected, StringComparison.OrdinalIgnoreCase) ||
                 normalized.EndsWith("\\" + expected, StringComparison.OrdinalIgnoreCase));
        }

        static void BoundedCopy(Stream input, string destination)
        {
            // Match the launcher's bound. Reject bad packages before any shared mutation.
            using (var output = new MemoryStream())
            {
                var buffer = new byte[4096]; int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + read > 65536) throw new IOException(Path.GetFileName(destination) + " exceeds 64 KB.");
                    output.Write(buffer, 0, read);
                }
                if (output.Length == 0) throw new IOException(Path.GetFileName(destination) + " is empty.");
                File.WriteAllBytes(destination, output.ToArray());
            }
        }

        internal static void StageSeed(string stagedPackage, string name, string destination)
        {
            // Folder builds are already ZIPs at this point. Read the exact
            // staged package so the defaults cannot change during publication.
            using (var archive = ZipFile.OpenRead(stagedPackage))
            {
                var matches = archive.Entries.Where(e => IsSeed(e.FullName,name)).ToList();
                if (matches.Count != 1) throw new IOException("Launcher package must contain exactly one Shared Configuration\\" + name + ". Rebuild the launcher package.");
                using (var input = matches[0].Open()) BoundedCopy(input, destination);
            }
        }

        internal static bool MissingShared(Package package, string shared)
        { return Required(package).Any(name => !File.Exists(Files.Child(shared, name))); }

        internal static void StageLocal(Package package, string shared, string stage)
        {
            foreach (string name in Required(package))
            {
                string source = Files.Child(shared, name);
                if (!File.Exists(source)) throw new IOException("The shared " + name + " is missing. Publish Hammill Macro Launcher with Admin Manager v1.17 or later first.");
                Files.Copy(source, Files.Child(stage, name));
            }
        }

        internal static bool LocalDiffers(Package package, string shared, string local)
        {
            foreach (string name in Required(package))
            {
                string source = Files.Child(shared, name), target = Files.Child(local, name);
                if (!File.Exists(source) || !File.Exists(target) || Files.Hash(source) != Files.Hash(target)) return true;
            }
            return false;
        }
    }
}
