using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Hammill.Automation;

namespace Hammill.DesignApproval
{
    internal static class ApprovalExport
    {
        // seApplicationGlobalDraftSaveAsPDFSheetOptions and its ActiveSheet value.
        private const int PdfSheetOptions = 172;
        private const int ActiveSheetOnly = 0;

        internal static string Destination(string source, DateTime date)
        {
            if (String.IsNullOrWhiteSpace(source) || !Path.IsPathRooted(source) ||
                String.IsNullOrEmpty(Path.GetDirectoryName(source)) || !File.Exists(source))
                throw new InvalidOperationException("Save the draft or assembly in Solid Edge before exporting.");

            string extension = Path.GetExtension(source);
            bool draft = String.Equals(extension, ".dft", StringComparison.OrdinalIgnoreCase);
            if (!draft && !String.Equals(extension, ".asm", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Open a .dft drawing or .asm assembly in Solid Edge to export an approval file.");
            string name = DrawingNumber(Path.GetFileNameWithoutExtension(source)) + " Approval " +
                          date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            return Path.Combine(Path.GetDirectoryName(source), name + (draft ? ".pdf" : ".stp"));
        }

        private static string DrawingNumber(string stem)
        {
            // Match a complete run of five digits so dates and longer IDs cannot
            // supply a partial match. Keep the matched text to retain leading zeros.
            string number = null;
            foreach (Match match in Regex.Matches(stem, @"(?<!\d)[0-9]{5}(?!\d)"))
            {
                if (number != null && number != match.Value)
                    throw new InvalidOperationException("The filename \"" + stem +
                        "\" contains two different five-digit numbers (" + number + " and " + match.Value +
                        "). The approval export needs one drawing number.");
                number = match.Value;
            }
            if (number == null)
                throw new InvalidOperationException("The filename \"" + stem + "\" needs a five-digit drawing number for approval export.");
            return number;
        }

        internal static string SheetName(dynamic draft)
        {
            using (var scope = new ComScope())
            {
                dynamic sheet = scope.Own(draft.ActiveSheet);
                return (string)sheet.Name;
            }
        }

        internal static void Translate(dynamic app, dynamic document, string path)
        {
            if (Path.GetExtension(path) == ".stp")
            {
                document.SaveCopyAs(path);
                return;
            }

            // SaveCopyAs translates the open document, including in-memory edits.
            // The sheet option is application-wide. Keep the override around the
            // single translator call and restore the exact variant on every exit.
            object previous = null;
            app.GetGlobalParameter(PdfSheetOptions, ref previous);
            try
            {
                app.SetGlobalParameter(PdfSheetOptions, ActiveSheetOnly);
                document.SaveCopyAs(path);
            }
            finally
            {
                app.SetGlobalParameter(PdfSheetOptions, previous);
            }
        }

        internal static void Publish(string destination, bool replace, Action<string> translate)
        {
            // Keep the final filename for STEP header metadata. The private sibling
            // directory keeps incomplete files off the approval path and allows a
            // same-volume move or replacement after the translator has finished.
            string stage = Path.Combine(Path.GetDirectoryName(destination), ".approval-" + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(stage, Path.GetFileName(destination));
            Directory.CreateDirectory(stage);
            try
            {
                translate(file);
                ValidateTranslation(file);
                if (Directory.GetFileSystemEntries(stage).Length != 1)
                    throw new IOException("The translator produced additional files in " + stage + ". Check the settings for single-file output.");
                if (replace && File.Exists(destination))
                    File.Replace(file, destination, null);
                else
                    File.Move(file, destination); // Reject a same-name file created during export.
            }
            finally
            {
                File.Delete(file);
                // Preserve unexpected translator sidecars and identify their location.
                if (Directory.GetFileSystemEntries(stage).Length == 0)
                    Directory.Delete(stage);
            }
        }

        private static void ValidateTranslation(string file)
        {
            // Only read the ends. Large assembly exports can be several gigabytes.
            bool pdf = Path.GetExtension(file) == ".pdf";
            string header = pdf ? "%PDF-" : "ISO-10303-21;";
            string trailer = pdf ? "%%EOF" : "END-ISO-10303-21;";
            using (var stream = File.OpenRead(file))
            {
                int tailLength = (int)Math.Min(1024L, stream.Length);
                using (var reader = new BinaryReader(stream))
                {
                    string start = Encoding.ASCII.GetString(reader.ReadBytes(header.Length));
                    stream.Position = stream.Length - tailLength;
                    string end = Encoding.ASCII.GetString(reader.ReadBytes(tailLength));
                    if (start != header || !end.TrimEnd().EndsWith(trailer, StringComparison.Ordinal))
                        throw new IOException("Solid Edge returned an incomplete " + (pdf ? "PDF" : "STEP file") + ".");
                }
            }
        }
    }
}
