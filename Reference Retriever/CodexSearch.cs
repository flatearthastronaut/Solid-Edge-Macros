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
            string skill = "Use $coop-design-search. For parts, first follow " + ComponentGuide(folder, id)
                + " here. Shortlist the assembly family in Jobs, then verify BOM and views.\n\n";
            string reply = "\n\nDefault to newest original Jobs assembly release first. For shared parts check chuck BOMs."
                + " DMD means diamond. Count distinct verified designs. Stop at the requested count."
                + " Immediately save " + name + " here as complete UTF-8 JSON {\"requestedCount\":null,\"results\":[]}."
                + " Set requestedCount to the requested component count even if fewer qualify, else null."
                + " Rank results (empty if none) with drawing (5 digits), component (BOM), componentDrawing (5 digits),"
                + " detail (suffix), assembly (PDF filename), page (1-based), reason (release date and evidence)."
                + " Use strings except page and requestedCount. Retriever handles lookup, previews and folder picker."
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

            // Stop at the exact number of distinct assemblies. Empty, partial,
            // duplicate and legacy replies remain available for manual review.
            public bool Ready
            {
                get
                {
                    return designs.Length > 0 && requestedCount == designs.Length &&
                           designs.Select(d => d.number).Distinct().Count() == designs.Length;
                }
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
