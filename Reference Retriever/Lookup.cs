using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Hammill.ReferenceRetriever
{
    internal class Design
    {
        public string number, description, customer, endUser, size, air, detail, evidence, preferred;
        public string component, componentDrawing, requestedDetail, firstRelease;
        public int preferredPage;
        public double? distance;
    }
    internal class BomRow
    {
        public string item, description, number, detail, line, basis, pdf, file;
        public int page;
        public bool sourceSheet, requestedMatch;
        public string[] folders;
    }
    internal class Draft
    {
        public string path, name, folder, match;
        public bool named;
    }
    internal class Result
    {
        public Design[] designs;
        public BomRow[] rows;
        public Draft[] files;
        public string[] issues;
        public string component, scope, target;
        public bool outside, air;
        public int shortlisted;
    }

    internal sealed class DraftBatch
    {
        internal readonly List<string> Notes = new List<string>();
        internal readonly List<string> Sources = new List<string>();
        // Key captions by the resolved path, not the original row index. An
        // earlier design may have been skipped, or reuse the very same draft.
        internal readonly Dictionary<string, string> Captions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Resolve the whole selection before asking for a destination. This
        // also lets us catch two different jobs claiming the same filename
        // before either one wins by being first in the results list.
        internal static async Task<DraftBatch> Prepare(Design[] selection, Action<string> progress,
                                                      CancellationToken cancel)
        {
            var batch = new DraftBatch();
            var sources = new List<string>();
            for (int i = 0; i < selection.Length; i++)
            {
                cancel.ThrowIfCancellationRequested();
                var d = selection[i];
                if (progress != null)
                    progress(String.Format("Checking {0} of {1}   ·   Design {2}", i + 1, selection.Length, d.number));
                if (String.IsNullOrWhiteSpace(d.component))
                {
                    batch.Notes.Add(d.number + " skipped — select a BOM component in the individual review.");
                    continue;
                }
                try
                {
                    var result = await Lookup.Run(new { op = "resolve", d.number, d.component, d.preferred,
                        d.preferredPage, d.requestedDetail, d.componentDrawing }, cancel);
                    if (result.files.Length != 1 || !result.files[0].named)
                        throw new InvalidOperationException("Review the draft filename.");
                    string path = result.files[0].path;
                    sources.Add(path);
                    if (!batch.Captions.ContainsKey(path))
                        batch.Captions[path] = "Assembly " + d.number + "   ·   " + (d.evidence ?? d.description);
                }
                catch (InvalidOperationException ex)
                {
                    batch.Notes.Add(d.number + " skipped — " + ex.Message);
                }
            }
            batch.AddSources(sources);
            return batch;
        }

        internal void AddSources(IEnumerable<string> paths)
        {
            var comparer = StringComparer.OrdinalIgnoreCase;
            foreach (var group in paths.GroupBy(Path.GetFileName, comparer))
            {
                string[] distinct = group.Distinct(comparer).ToArray();
                if (distinct.Length != 1)
                    Notes.Add(group.Key + " skipped — different source folders have the same filename.");
                else
                {
                    Sources.Add(distinct[0]);
                    if (group.Count() > 1) Notes.Add(group.Key + " is shared by several results and is included once.");
                }
            }
        }

        // Apply checkboxes only after the destination is confirmed. Keep
        // exactly the resolved paths in their original order, never UI text.
        internal void KeepChecked(bool[] selected)
        {
            if (selected.Length != Sources.Count || !selected.Any(x => x))
                throw new InvalidOperationException("Select at least one draft to copy.");
            for (int i = selected.Length - 1; i >= 0; --i)
                if (!selected[i]) Sources.RemoveAt(i);
        }

        internal int CopyTo(string folder, CancellationToken cancel)
        {
            int copied = 0;
            foreach (string source in Sources)
            {
                cancel.ThrowIfCancellationRequested();
                try
                {
                    // Use the same no-overwrite and partial-file protection as
                    // manual retrieval. A collision need not stop other files.
                    Lookup.CopyDraft(source, folder, cancel);
                    copied++;
                }
                catch (IOException ex) { Notes.Add(Path.GetFileName(source) + " skipped — " + ex.Message); }
                catch (UnauthorizedAccessException ex) { Notes.Add(Path.GetFileName(source) + " skipped — " + ex.Message); }
            }
            return copied;
        }
    }

    internal static class Lookup
    {
        static string Python()
        {
            string configured = Environment.GetEnvironmentVariable("REFERENCE_RETRIEVER_PYTHON");
            if (!String.IsNullOrWhiteSpace(configured))
            {
                if (File.Exists(configured)) return configured;
                throw new FileNotFoundException("REFERENCE_RETRIEVER_PYTHON points to a missing interpreter.", configured);
            }
            string bundled = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                @".cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe");
            if (File.Exists(bundled)) return bundled;
            foreach (string exe in new[] { "py.exe", "python.exe" })
            {
                foreach (string part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                {
                    string folder = part.Trim().Trim('"');
                    if (folder.Length == 0) continue;
                    string candidate = Path.Combine(folder, exe);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            throw new FileNotFoundException("Install Python 3.10+ or set REFERENCE_RETRIEVER_PYTHON to python.exe.");
        }

        internal static async Task<Result> Run(object request, CancellationToken cancel)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
            string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(json.Serialize(request)));
            string python = Python();
            string args = Path.GetFileName(python).Equals("py.exe", StringComparison.OrdinalIgnoreCase) ? "-3 " : "";
            // Use the embedded, version-matched adapter. User input travels only as
            // JSON data. No temporary script, shell, CAD process or COM session.
            var start = new ProcessStartInfo(python, args + "-I -B -X utf8 - " + payload)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            cancel.ThrowIfCancellationRequested();
            using (var process = Process.Start(start))
            using (cancel.Register(delegate
            {
                try { if (!process.HasExited) process.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }))
            {
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> errors = process.StandardError.ReadToEndAsync();
                using (Stream script = Assembly.GetExecutingAssembly().GetManifestResourceStream("retriever.py"))
                using (var stdin = process.StandardInput.BaseStream)
                    await script.CopyToAsync(stdin).ConfigureAwait(false);
                await Task.WhenAll(output, errors).ConfigureAwait(false);
                process.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                if (process.ExitCode != 0)
                    throw new InvalidOperationException(String.IsNullOrWhiteSpace(errors.Result)
                        ? "Design Search could not start. Verify Python 3.10+ and the skill configuration." : errors.Result.Trim());
                return json.Deserialize<Result>(output.Result);
            }
        }

        internal static string CopyDraft(string source, string destination, CancellationToken cancel)
        {
            if (!Path.GetExtension(source).Equals(".dft", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Select a Solid Edge draft.");
            string target = Path.Combine(destination, Path.GetFileName(source));
            if (File.Exists(target))
                throw new IOException("A draft with that name already exists. Choose another destination folder.");
            string partial = Path.Combine(destination, ".reference-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                // Publish only a complete file. File.Move on .NET Framework also
                // refuses a competing writer that creates the target during copying.
                using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    byte[] block = new byte[128 * 1024];
                    int count;
                    while ((count = input.Read(block, 0, block.Length)) > 0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        output.Write(block, 0, count);
                    }
                    output.Flush(true);
                }
                cancel.ThrowIfCancellationRequested();
                File.Move(partial, target);
                created = false;
                return target;
            }
            finally { if (created) File.Delete(partial); }
        }
    }
}
