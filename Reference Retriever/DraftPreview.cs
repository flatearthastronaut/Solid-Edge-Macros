using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using Hammill.Automation;

namespace Hammill.ReferenceRetriever
{
    // The .dft is a compound document. Read only its saved first-sheet image.
    // There is no activation of Solid Edge, traversal of model links or export
    // to the source directory. Release storage before rendering or showing UI.
    internal static class DraftPreview
    {
        // IStorage's first four methods, in COM vtable order. Create methods
        // are unused slots. All opens are STGM_READ (zero) plus sharing flags.
        [ComImport, Guid("0000000B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStorage
        {
            void UnusedCreateStream();
            void OpenStream([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr reserved, int mode,
                            int reserved2, out IStream stream);
            void UnusedCreateStorage();
            void OpenStorage([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr priority, int mode,
                             IntPtr exclude, int reserved, out IStorage storage);
        }

        [DllImport("ole32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
        static extern void StgOpenStorage(string path, IntPtr priority, int mode, IntPtr exclude,
                                          int reserved, out IStorage storage);

        const int DenyWrite = 0x20, ExclusiveChild = 0x10;
        const int MaxPacked = 16 * 1024 * 1024, MaxSheet = 64 * 1024 * 1024;

        static byte[] ReadSheet(string path, CancellationToken token)
        {
            if (!String.Equals(Path.GetExtension(path), ".dft", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected a Solid Edge draft.");
            IStorage root = null, viewer = null;
            IStream sheet = null;
            IntPtr count = Marshal.AllocCoTaskMem(sizeof(int));
            try
            {
                StgOpenStorage(path, IntPtr.Zero, DenyWrite, IntPtr.Zero, 0, out root);
                root.OpenStorage("JDraftViewerInfo", IntPtr.Zero, ExclusiveChild, IntPtr.Zero, 0, out viewer);
                viewer.OpenStream("1", IntPtr.Zero, ExclusiveChild, 0, out sheet);
                System.Runtime.InteropServices.ComTypes.STATSTG info;
                sheet.Stat(out info, 1);
                if (info.cbSize < 6 || info.cbSize > MaxPacked)
                    throw new InvalidDataException("Unsupported saved sheet size.");
                token.ThrowIfCancellationRequested();
                byte[] bytes = new byte[(int)info.cbSize];
                sheet.Read(bytes, bytes.Length, count);
                if (Marshal.ReadInt32(count) != bytes.Length) throw new EndOfStreamException();
                return bytes;
            }
            finally
            {
                ComScope.Release(sheet);
                ComScope.Release(viewer);
                ComScope.Release(root);
                Marshal.FreeCoTaskMem(count);
            }
        }

        static MemoryStream Unpack(byte[] bytes, CancellationToken token)
        {
            // These viewer streams wrap a Windows enhanced metafile in zlib.
            // Framework DeflateStream expects the raw payload without the
            // two-byte zlib header and trailing four-byte Adler checksum.
            if ((bytes[0] & 15) != 8 || (bytes[1] & 32) != 0 || (bytes[0] * 256 + bytes[1]) % 31 != 0)
                throw new InvalidDataException("Unsupported preview compression.");
            using (var packed = new MemoryStream(bytes, 2, bytes.Length - 6, false))
            using (var inflate = new DeflateStream(packed, CompressionMode.Decompress))
            {
                byte[] header = new byte[88];
                int pos = 0;
                while (pos < header.Length)
                {
                    int got = inflate.Read(header, pos, header.Length - pos);
                    if (got == 0) throw new EndOfStreamException();
                    pos += got;
                }
                int size = BitConverter.ToInt32(header, 48);
                if (BitConverter.ToInt32(header, 0) != 1 || BitConverter.ToInt32(header, 40) != 0x464D4520 ||
                    size < header.Length || size > MaxSheet)
                    throw new InvalidDataException("Unsupported saved image.");
                // Use the EMF byte count as a hard ceiling and reject truncation.
                var data = new byte[size];
                Buffer.BlockCopy(header, 0, data, 0, pos);
                while (pos < size)
                {
                    token.ThrowIfCancellationRequested();
                    int got = inflate.Read(data, pos, Math.Min(65536, size - pos));
                    if (got == 0) throw new EndOfStreamException();
                    pos += got;
                }
                if (inflate.ReadByte() != -1) throw new InvalidDataException("Unexpected preview length.");
                return new MemoryStream(data, false);
            }
        }

        internal static Bitmap Render(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            byte[] bytes = ReadSheet(path, token);
            token.ThrowIfCancellationRequested();
            using (var data = Unpack(bytes, token))
            using (var sheet = new Metafile(data))
            {
                // Bound memory independently of paper size and driver DPI.
                // The same bitmap is used to inspect dimensions at full size.
                double scale = 2800.0 / Math.Max(sheet.Width, sheet.Height);
                int w = (int)Math.Round(sheet.Width * scale), h = (int)Math.Round(sheet.Height * scale);
                if (Math.Min(w, h) <= 0) throw new InvalidDataException("Empty drawing.");
                token.ThrowIfCancellationRequested();
                var picture = new Bitmap(w, h, PixelFormat.Format24bppRgb);
                try
                {
                    using (var g = Graphics.FromImage(picture))
                    {
                        g.Clear(Color.White);
                        g.DrawImage(sheet, new Rectangle(0, 0, w, h));
                    }
                    token.ThrowIfCancellationRequested();
                    return picture;
                }
                catch { picture.Dispose(); throw; }
            }
        }
    }
}
