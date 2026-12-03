using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Basic Detail Assist Start Tool for Round Parts launcher")]
[assembly: AssemblyProduct("Basic Detail Assist Start Tool for Round Parts")]
[assembly: AssemblyVersion("0.9.2.0")]
[assembly: AssemblyFileVersion("0.9.2.0")]

internal static class PreviousStarter
{
    [STAThread]
    private static int Main(string[] args)
    {
        const string name = "Basic Detail Assist Start Tool for Round Parts";
        try
        {
            string directory = Path.GetFullPath(Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "..", name));
            string executable = Path.Combine(directory, name + ".exe");
            if (!File.Exists(executable))
                throw new FileNotFoundException("Open the round-part starter from its installation folder.", executable);

            // Keep the original argument quoting exactly as supplied by Windows.
            string command = Environment.CommandLine.TrimStart();
            int end = command.StartsWith("\"", StringComparison.Ordinal)
                ? command.IndexOf('"', 1) + 1
                : command.IndexOfAny(new[] { ' ', '\t' });
            string arguments = end <= 0 ? "" : command.Substring(end).TrimStart();
            var start = new ProcessStartInfo(executable, arguments);
            start.UseShellExecute = false;
            start.WorkingDirectory = Environment.CurrentDirectory;
            using (Process app = Process.Start(start))
            {
                if (args.Length == 0) return 0;
                app.WaitForExit();
                return app.ExitCode;
            }
        }
        catch (Exception e)
        {
            if (args.Length == 0) MessageBox.Show(e.Message, name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}
