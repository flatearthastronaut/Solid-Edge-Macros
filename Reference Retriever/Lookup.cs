using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
