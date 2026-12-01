using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PartDisplay
{
    internal sealed class DisplayRule
    {
        internal string Tag, VisibleStyle, HiddenStyle, Description;
        internal int Column;
        internal bool Show, Derive, Reference, OtherHidden;
        internal bool ShowHidden { get { return HiddenStyle.Length != 0; } }

        internal string KeyText
        {
            get
            {
                if (!String.IsNullOrWhiteSpace(Description)) return Description;
                if (!Show) return "Hide the part.";
                string reference = Derive ? "Use assembly reference setting." :
                    Reference ? "Display as reference." : "Display as a regular part.";
                bool standardVisible = String.Equals(VisibleStyle, "Visible", StringComparison.OrdinalIgnoreCase);
                bool standardHidden = String.Equals(HiddenStyle, "Hidden", StringComparison.OrdinalIgnoreCase);
                if (standardVisible && standardHidden)
                    return reference + " Show visible and hidden edges" + (OtherHidden ? ", including behind other parts." : ".");
                if (standardVisible && !ShowHidden && !OtherHidden) return reference + " Show visible edges only.";
                string visible = VisibleStyle.Length == 0 ? "Keep the visible edge style." : "Use " + VisibleStyle + " for visible edges.";
                string hidden = ShowHidden ? " Use " + HiddenStyle + " for hidden edges." : "";
                return reference + " " + visible + hidden + (OtherHidden ? " Include edges behind other parts." : "");
            }
        }
    }

    internal sealed class WorkbookRules
    {
        private static readonly string[] Labels = { "Show", "Derive \"Display as Reference\" from Assembly",
            "Display as Reference", "Visible edge style", "Hidden edge style", "Show edges hidden by other parts" };
        private readonly Dictionary<string, DisplayRule> rules =
            new Dictionary<string, DisplayRule>(StringComparer.OrdinalIgnoreCase);
        private Regex tokens;
        internal string PathName { get; private set; }
        internal IEnumerable<DisplayRule> InColumnOrder { get { return rules.Values.OrderBy(rule => rule.Column); } }

        internal static WorkbookRules LoadInstalled()
        {
            var folder = new DirectoryInfo(Path.GetDirectoryName(typeof(WorkbookRules).Assembly.Location));
            string path = Path.Combine(folder.FullName, "settings.xlsx");
            // In the repository the editable workbook lives one level above the
            // compiled EXE. A deployed pair uses the workbook beside the EXE.
            if (!File.Exists(path) && folder.Name.Equals("Compiled Executables", StringComparison.OrdinalIgnoreCase))
                path = Path.Combine(folder.Parent.FullName, "settings.xlsx");
            return Load(path);
        }

        internal DisplayRule Match(params string[] fields)
        {
            DisplayRule winner = null;
            foreach (string field in fields)
                foreach (Match hit in tokens.Matches(field ?? ""))
                {
                    DisplayRule found = rules[hit.Value];
                    if (winner == null || found.Column > winner.Column) winner = found;
                }
            return winner;
        }

        internal static WorkbookRules Load(string path)
        {
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var package = Package.Open(file, FileMode.Open, FileAccess.Read))
                {
                    var docRel = package.GetRelationships().Single(r => r.RelationshipType.EndsWith("/officeDocument"));
                    var book = RelatedPart(package, docRel);
                    var sheet = ReadXml(book).Descendants().First(e => e.Name.LocalName == "sheet");
                    string id = sheet.Attributes().Single(a => a.Name.LocalName == "id").Value;
                    var strings = book.GetRelationships().SingleOrDefault(r => r.RelationshipType.EndsWith("/sharedStrings"));
                    var shared = strings == null ? new string[0] :
                        ReadXml(RelatedPart(package, strings)).Elements().Where(e => e.Name.LocalName == "si").Select(RichText).ToArray();
                    return FromSheet(path, ReadXml(RelatedPart(package, book.GetRelationship(id))), shared);
                }
            }
            catch (Exception error)
            {
                throw new InvalidDataException("Cannot load display settings from " + path + ". " + error.Message, error);
            }
        }

        private static PackagePart RelatedPart(Package package, PackageRelationship rel)
        {
            return package.GetPart(PackUriHelper.ResolvePartUri(rel.SourceUri, rel.TargetUri));
        }

        private static XElement ReadXml(PackagePart part)
        {
            using (var stream = part.GetStream(FileMode.Open, FileAccess.Read))
            using (var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                return XElement.Load(reader);
        }

        private static string RichText(XElement element)
        {
            XNamespace ns = element.Name.Namespace;
            return String.Concat(element.Elements().Select(e => e.Name == ns + "t" ? e.Value : (string)e.Element(ns + "t")));
        }

        private static string CellValue(XElement cell, string[] shared)
        {
            XNamespace ns = cell.Name.Namespace;
            string type = (string)cell.Attribute("t");
            string value = (string)cell.Element(ns + "v");
            if (type == "e" || (cell.Element(ns + "f") != null && value == null))
                throw new InvalidDataException("Check the saved formula value at " + (string)cell.Attribute("r") + ".");
            if (type == "s") return shared[Int32.Parse(value, CultureInfo.InvariantCulture)].Trim();
            if (type == "inlineStr") return RichText(cell.Element(ns + "is")).Trim();
            return (value ?? "").Trim();
        }

        private static bool Checked(string value, string address)
        {
            switch (value.ToUpperInvariant())
            {
                case "": case "0": case "FALSE": return false;
                case "X": case "1": case "TRUE": return true;
                default: throw new InvalidDataException("Use X or a blank for the checkbox at " + address + ".");
            }
        }

        private static WorkbookRules FromSheet(string path, XElement sheet, string[] shared)
        {
            XNamespace ns = sheet.Name.Namespace;
            var cells = sheet.Element(ns + "sheetData").Elements(ns + "row").Elements(ns + "c")
                .ToDictionary(c => (string)c.Attribute("r"), StringComparer.OrdinalIgnoreCase);
            var rows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var headers = new List<KeyValuePair<string, string>>();
            foreach (var pair in cells)
            {
                Match address = Regex.Match(pair.Key, @"^([A-Z]+)(\d+)$");
                string column = address.Groups[1].Value, row = address.Groups[2].Value;
                if (column.Length == 1 && column[0] <= 'D')
                {
                    string label = CellValue(pair.Value, shared).TrimEnd(':').Trim();
                    if (Labels.Contains(label, StringComparer.OrdinalIgnoreCase) || String.Equals(label, "Description", StringComparison.OrdinalIgnoreCase))
                        rows.Add(label, row);
                }
                else if (row == "2")
                {
                    string tag = CellValue(pair.Value, shared);
                    if (tag.Length != 0) headers.Add(new KeyValuePair<string,string>(column, tag));
                }
            }
            foreach (string label in Labels)
                if (!rows.ContainsKey(label)) throw new InvalidDataException("Missing setting row: " + label + ".");
            var result = new WorkbookRules { PathName = path };
            foreach (var header in headers)
            {
                string tag = header.Value, column = header.Key;
                if (!Regex.IsMatch(tag, @"^%[^%\s]+$") || result.rules.ContainsKey(tag))
                    throw new InvalidDataException("Invalid or duplicate tag at " + column + "2: " + tag);
                string[] addresses = Labels.Select(label => column + rows[label]).ToArray();
                string[] v = addresses.Select(a => cells.ContainsKey(a) ? CellValue(cells[a], shared) : "").ToArray();
                string descriptionRow;
                XElement description;
                result.rules.Add(tag, new DisplayRule { Tag = tag, Column = column.Aggregate(0, (n,c) => n * 26 + c - 'A' + 1),
                    Description = rows.TryGetValue("Description", out descriptionRow) && cells.TryGetValue(column + descriptionRow, out description)
                        ? CellValue(description, shared) : null,
                    Show = Checked(v[0], addresses[0]), Derive = Checked(v[1], addresses[1]), Reference = Checked(v[2], addresses[2]),
                    VisibleStyle = v[3], HiddenStyle = v[4], OtherHidden = Checked(v[5], addresses[5]) });
            }
            if (result.rules.Count == 0) throw new InvalidDataException("No callout tags in row 2 from column E onward.");
            string alternatives = String.Join("|", result.rules.Keys.OrderByDescending(t => t.Length).Select(Regex.Escape));
            result.tokens = new Regex(@"(?<![%\w])(?:" + alternatives + @")(?![\w-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return result;
        }
    }
}
