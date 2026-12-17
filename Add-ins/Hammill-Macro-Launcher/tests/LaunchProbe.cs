using System;
using System.IO;

// A harmless stand-in for a macro that reads a companion file by relative path.
internal static class LaunchProbe
{
    private static int Main()
    {
        string location = Path.GetDirectoryName(typeof(LaunchProbe).Assembly.Location);
        if (!String.Equals(location,Environment.CurrentDirectory,StringComparison.OrdinalIgnoreCase)) return 1;
        if (!File.Exists("Probe.txt")) return 2;
        return File.ReadAllText("Probe.txt") == "shared companion" ? 0 : 3;
    }
}
