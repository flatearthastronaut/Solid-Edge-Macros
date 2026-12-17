using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Hammill.ReferenceRetriever
{
    // The desktop protocol opens a composer. The user sends the request in Codex.
    // A distinct reply file binds each search to its own results, even if two
    // Codex chats finish out of order. Never infer the answer from the newest file.
    internal sealed class CodexSearch
    {
        internal readonly string Link, ResultPath;
        internal static string Workspace
        {
            get
            {
                string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (String.IsNullOrEmpty(documents) || documents.StartsWith(@"\\"))
                    documents = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(documents, "Codex", "Reference Retriever Searches");
            }
        }

        internal static string Request(string query, string component, string grip, string outside,
                                       string drawing, string customer, string designer, bool air)
        {
            // Leave the wording, numbers, units and negations for the skill.
            var text = new StringBuilder(query);
            string[] fields = { component, grip, outside, drawing, customer, designer };
            string[] labels = { "BOM component", "Grip near (in.)", "Chuck O.D. near (in.)",
                                "Design drawing #", "Customer or end user", "Designer" };
            for (int i = 0; i < fields.Length; i++)
                if (!String.IsNullOrWhiteSpace(fields[i]))
                    text.AppendLine().Append(labels[i]).Append(": ").Append(fields[i]);
            if (air) text.AppendLine().Append("Air sensing required");
            if (String.IsNullOrWhiteSpace(text.ToString()))
                throw new ArgumentException("Enter a request or a search criterion first.");
            return text.ToString();
        }

        static string DesktopLink(string folder, string prompt)
        {
            return "codex://threads/new?path=" + Uri.EscapeDataString(folder)
                + "&prompt=" + Uri.EscapeDataString(prompt);
        }

        internal static string WithModel(string request, string path)
        {
            if (!String.Equals(Path.GetExtension(path), ".par", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose one Solid Edge part (.par).");
            // Recheck at send time. A job can be renamed, disconnected or
            // open for editing in Solid Edge after the user drops the file.
            // The chat receives only a literal path, never a staged CAD copy.
            path = Path.GetFullPath(path);
            try
            {
                using (var part = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    if (part.Length == 0) throw new InvalidDataException("The selected part is empty.");
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                throw new IOException("Cannot read the selected part. Check the saved file or choose another model. " + ex.Message, ex);
            }
            return "Find detailing references for this Solid Edge part. Inspect its saved geometry read-only."
                + "\nPart model (literal file path): \"" + path + "\"\n\n" + request;
        }

        static string ComponentGuide(string folder, string id)
        {
            // Codex opens in the searches workspace, which may be on another
            // workstation with only the executable installed. Share the same
            // guide used by project chats without inflating the desktop URL.
            var assembly = typeof(CodexSearch).Assembly;
            string name = "ComponentSearch-v" + assembly.GetName().Version.ToString(2) + ".md";
            string guide;
            using (var reader = new StreamReader(assembly.GetManifestResourceStream("ComponentSearch.md"), Encoding.UTF8))
                guide = reader.ReadToEnd();
            string path = Path.Combine(folder, name);
            if (File.Exists(path))
            {
                if (File.ReadAllText(path) == guide) return name;
                // Preserve edits in an existing workspace, but never silently
                // switch a new request to a stale or altered set of rules.
                name = "ComponentSearch-" + id + ".md";
                path = Path.Combine(folder, name);
            }
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file, new UTF8Encoding(true)))
                writer.Write(guide);
            return name;
        }

        internal CodexSearch(string folder, string request)
        {
            folder = Directory.CreateDirectory(folder).FullName;
            string id = Guid.NewGuid().ToString("N");
            string name = "matches-" + id + ".json";
            ResultPath = Path.Combine(folder, name);
            // Keep the schema in the versioned guide to leave the desktop
            // link enough room for normal requests with all filters filled.
            string skill = "Use $coop-design-search. First follow " + ComponentGuide(folder, id)
                + " here. Shortlist the assembly family in Jobs, then verify BOM and views.\n\n";
            string reply = "\n\nReview newest original Jobs assembly release first. For shared parts check chuck BOMs."
                + " For detailing, rank feature shape ahead of size unless I request a size."
                + " Put the primary first and name each supplemental feature in reason."
                + " DMD means diamond. Count distinct verified designs. Stop at the requested count."
                + " Immediately save " + name + " here as UTF-8 JSON with requestedCount and results as specified in the guide."
                + " Retriever handles lookup, previews and folder picker."
                + " Skip the PDF report unless I request one. Summarize matches briefly in chat.";
            Link = DesktopLink(folder, skill + request + reply);
            // Some Windows protocol handlers truncate long URLs. Keep the skill
            // explicit in the composer and preserve the entire request as UTF-8.
            if (Link.Length > 1900)
            {
                string file = "request-" + id + ".txt";
                File.WriteAllText(Path.Combine(folder, file), request, new UTF8Encoding(true));
                Link = DesktopLink(folder, skill + "Read my complete request from " + file + " in this workspace." + reply);
            }
        }

        internal void Open()
        {
            // No command shell, keystrokes, clipboard or automatic submission.
            try { using (Process.Start(new ProcessStartInfo(Link) { UseShellExecute = true })) { } }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new InvalidOperationException("Windows could not open Codex. Check the desktop app and its codex:// link registration. " + ex.Message, ex);
            }
        }

        sealed class Reply { public int? requestedCount; public Match[] results; }
        sealed class Match
        {
            public string drawing, component, componentDrawing, detail, assembly, reason;
            public int? page;
        }

        internal sealed class Results
        {
            public Design[] designs;
            public int? requestedCount;

            bool DistinctDesigns
            {
                get { return designs.Length > 0 && designs.Select(d => d.number).Distinct().Count() == designs.Length; }
            }

            public bool Ready
            {
                get { return requestedCount == designs.Length && DistinctDesigns; }
            }

            // Only a live, open-ended model request can have a variable number
            // of feature references. Keep partial and legacy loads manual.
            public bool ReadyForModel
            {
                get { return !requestedCount.HasValue && DistinctDesigns && designs.All(d =>
                    d.component != "" && d.componentDrawing != "" && d.requestedDetail != "" &&
                    d.preferred != "" && d.preferredPage > 0 && !String.IsNullOrWhiteSpace(d.evidence)); }
            }
        }

        internal static Results Read(string path)
        {
            // Only accept hints. No returned command, CAD folder or absolute PDF
            // path is ever opened. Inspection resolves the source from the index.
            const int limit = 512 * 1024;
            string json;
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new StreamReader(input, Encoding.UTF8))
            {
                if (input.Length > limit) throw new InvalidDataException("The results file exceeds 512 KB.");
                json = reader.ReadToEnd();
            }
            var parser = new JavaScriptSerializer { MaxJsonLength = limit, RecursionLimit = 8 };
            Reply reply = parser.Deserialize<Reply>(json);
            if (reply == null || reply.results == null || reply.results.Length > 500)
                throw new InvalidDataException("Expected a results array with up to 500 matches.");
            var designs = new List<Design>();
            foreach (Match hit in reply.results)
            {
                if (hit == null || !Regex.IsMatch(hit.drawing ?? "", @"\A[0-9]{5}\z"))
                    throw new InvalidDataException("Each match needs a five-digit design drawing number.");
                string number = (hit.componentDrawing ?? "").Trim();
                string detail = (hit.detail ?? "").Trim();
                if (number != "" && !Regex.IsMatch(number, @"\A[0-9]{5}\z"))
                    throw new InvalidDataException("Invalid component drawing number for " + hit.drawing + ".");
                if (detail != "" && !Regex.IsMatch(detail, @"\A[0-9]{1,4}[a-zA-Z]?\z"))
                    throw new InvalidDataException("Expected a separate detail such as 7 or 02A for " + hit.drawing + ".");
                string pdf = Path.GetFileName((hit.assembly ?? "").Trim());
                if (pdf != "" && !pdf.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Expected an assembly PDF filename for " + hit.drawing + ".");
                if ((hit.component ?? "").Length > 500 || pdf.Length > 255 || hit.page < 0)
                    throw new InvalidDataException("Check the BOM description and assembly for " + hit.drawing + ".");
                designs.Add(new Design {
                    number = hit.drawing, component = (hit.component ?? "").Trim(),
                    componentDrawing = number, requestedDetail = detail, preferred = pdf,
                    preferredPage = hit.page ?? 0, evidence = hit.reason ?? ""
                });
            }
            return new Results { designs = designs.ToArray(), requestedCount = reply.requestedCount };
        }
    }
}
