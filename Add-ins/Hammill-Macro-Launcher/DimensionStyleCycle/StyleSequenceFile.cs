using System;
using System.IO;
using System.Text;

namespace Hammill.DimensionStyleCycle
{
    internal sealed class StyleSequenceFile : SharedSequenceFile<StyleSequence>
    {
        public StyleSequenceFile(string path) : this(() => path) { }
        internal StyleSequenceFile(Func<string> path) : base(path, "dimension-style", StyleSequence.Parse) { }
    }

    // All drafting lists use the same bounded, read-only network access and
    // reload policy. Each command owns its own parser and independent cache.
    internal class SharedSequenceFile<T> where T : class
    {
        private readonly Func<string> resolvePath;
        private readonly Func<string,T> parse;
        private readonly string label;
        private T cached;
        private string cachedText;
        public string Path { get { return resolvePath(); } }
        internal SharedSequenceFile(Func<string> path, string label, Func<string,T> parse)
        { resolvePath = path; this.label = label; this.parse = parse; }

        public T Get()
        {
            string path = Path;
            try
            {
                // Compare text even when editors preserve size and timestamp.
                string text = ReadText(path);
                if (cached != null && String.Equals(text, cachedText, StringComparison.Ordinal)) return cached;
                T parsed = parse(text);
                cached = parsed; cachedText = text;
                return parsed;
            }
            catch (InvalidDataException error) { throw new InvalidDataException("Invalid shared " + label + " list:\r\n" + path + "\r\n" + error.Message, error); }
            catch (IOException error)
            {
                throw new IOException("Cannot read the shared " + label + " list:\r\n" + path +
                    "\r\nCheck Macro Manager's Available folder and the shared file, then try again. " + error.Message, error);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new UnauthorizedAccessException("Read access is required for the shared " + label + " list:\r\n" + path, error);
            }
        }

        private static string ReadText(string path)
        {
            // Lock out in-place writers during this bounded read. Share Delete
            // lets editors atomically replace the file; an open handle sees one
            // complete version, never a mixture. Nothing writes to the share.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                const int maximum = 65536;
                if (stream.Length > maximum) throw new InvalidDataException("The list exceeds 64 KB.");
                var bytes = new byte[maximum + 1]; int count = 0, read;
                while (count < bytes.Length && (read = stream.Read(bytes, count, bytes.Length - count)) != 0) count += read;
                if (count > maximum) throw new InvalidDataException("The list exceeds 64 KB.");
                using (var memory = new MemoryStream(bytes, 0, count))
                using (var reader = new StreamReader(memory, Encoding.UTF8, true)) return reader.ReadToEnd();
            }
        }
    }
}
