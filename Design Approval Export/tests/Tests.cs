using System;
using System.Globalization;
using System.IO;
using System.Threading;
using Hammill.DesignApproval;

internal static class Tests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        checks++;
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { checks++; return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    private static int Main()
    {
        try { Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static void Run()
    {
        string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var date = new DateTime(2026, 1, 2);
            string draft = Path.Combine(root, "00482-06_BODY Rev B.DFT");
            string model = Path.Combine(root, "Assembly 00482.Asm");
            string part = Path.ChangeExtension(draft, ".par");
            foreach (string path in new[] { draft, model, part }) File.WriteAllText(path, "source");
            string pdf = Path.Combine(root, "00482 Approval 20260102.pdf");
            string step = Path.ChangeExtension(pdf, ".stp");
            var culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("th-TH");
                Check(ApprovalExport.Destination(draft, date) == pdf, "Draft filename and Gregorian date");
                Check(ApprovalExport.Destination(model, date) == step, "Assembly filename and local folder");
            }
            finally { Thread.CurrentThread.CurrentCulture = culture; }
            foreach (string stem in new[] { "00482", "DWG00482B", "20261207_00482-02", "00482 copy of 00482" })
            {
                string path = Path.Combine(root, stem + ".dft");
                File.WriteAllText(path, "source");
                Check(ApprovalExport.Destination(path, date) == pdf, "Extract five digits from " + stem);
            }
            // The parent folder has a plausible drawing number. Only the file's
            // own stem is eligible, including when it has no usable number.
            string numberedFolder = Path.Combine(root, "54321");
            Directory.CreateDirectory(numberedFolder);
            foreach (string stem in new[] { "Assembly", "0482", "000482", "20261207", "00482 to 21930" })
            {
                string path = Path.Combine(numberedFolder, stem + ".asm");
                File.WriteAllText(path, "source");
                Throws<InvalidOperationException>(() => ApprovalExport.Destination(path, date));
            }
            Throws<InvalidOperationException>(() => ApprovalExport.Destination(part, date));
            Throws<InvalidOperationException>(() => ApprovalExport.Destination("Draft1", date));
            Throws<InvalidOperationException>(() => ApprovalExport.Destination(Path.ChangeExtension(draft, ".missing"), date));

            var app = new FakeApplication();
            var doc = new FakeDocument(app);
            ApprovalExport.Publish(pdf, false, path => ApprovalExport.Translate(app, doc, path));
            Check((int)app.Option == 3 && doc.ObservedSheetOption == 0, "Active sheet only, then restore exact range mode");
            Check(File.ReadAllText(pdf) == doc.Content, "Created valid PDF");
            Check(Path.GetFileName(doc.LastFile) == Path.GetFileName(pdf), "Translator sees final filename");

            string original = File.ReadAllText(pdf);
            doc.Fail = true;
            Throws<IOException>(() => ApprovalExport.Publish(pdf, true, path => ApprovalExport.Translate(app, doc, path)));
            Check((int)app.Option == 3 && File.ReadAllText(pdf) == original, "Restored preference and previous file after failure");
            Throws<IOException>(() => ApprovalExport.Publish(pdf, true, path => File.WriteAllText(path, "%PDF-1.7 truncated")));
            Throws<IOException>(() => ApprovalExport.Publish(pdf, true, path => File.WriteAllText(path, "invalid %%EOF")));
            Check(File.ReadAllText(pdf) == original, "Truncated and wrong-format output rejected");

            doc.Fail = false;
            doc.Content = "%PDF-1.7\nupdated\n%%EOF";
            ApprovalExport.Publish(pdf, true, path => ApprovalExport.Translate(app, doc, path));
            Check(File.ReadAllText(pdf) == doc.Content, "Confirmed same-day replacement");
            int before = app.Calls;
            doc.Content = "ISO-10303-21;\nEND-ISO-10303-21;\r\n";
            Throws<IOException>(() => ApprovalExport.Publish(step, false, path =>
            {
                File.WriteAllText(step, "other exporter");
                ApprovalExport.Translate(app, doc, path);
            }));
            Check(File.ReadAllText(step) == "other exporter", "Concurrent creation preserved");
            ApprovalExport.Publish(step, true, path => ApprovalExport.Translate(app, doc, path));
            Check(app.Calls == before && File.ReadAllText(step) == doc.Content, "STEP export leaves PDF preferences alone");
            Check(Directory.GetDirectories(root, ".approval-*").Length == 0, "Staging cleaned on success and failure");
            Console.WriteLine("Passed " + checks + " approval export regression checks.");
        }
        finally { Directory.Delete(root, true); }
    }

    internal sealed class FakeApplication
    {
        internal object Option = 3;
        internal int Calls;
        public void GetGlobalParameter(int key, ref object value)
        {
            if (key != 172) throw new ArgumentException("Wrong preference");
            Calls++;
            value = Option;
        }
        public void SetGlobalParameter(int key, object value)
        {
            if (key != 172) throw new ArgumentException("Wrong preference");
            Calls++;
            Option = value;
        }
    }

    internal sealed class FakeDocument
    {
        private readonly FakeApplication app;
        internal bool Fail;
        internal int ObservedSheetOption;
        internal string LastFile;
        internal string Content = "%PDF-1.7\n%%EOF";
        internal FakeDocument(FakeApplication app) { this.app = app; }
        public void SaveCopyAs(string path)
        {
            LastFile = path;
            ObservedSheetOption = (int)app.Option;
            File.WriteAllText(path, Fail ? "partial" : Content);
            if (Fail) throw new IOException("Injected translator failure");
        }
    }
}
