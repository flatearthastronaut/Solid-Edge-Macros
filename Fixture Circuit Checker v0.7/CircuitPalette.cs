using System;
using System.Collections.Generic;
using System.Drawing;

namespace FixtureChecker
{
    // The native face style identifies a circuit. Its RGB values are only
    // for the swatch. Two independently named styles can look very similar.
    internal static class CircuitPalette
    {
        static readonly Dictionary<string,Color> colors = new Dictionary<string,Color>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string,string> labels = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

        // Solid Edge can return the cosmetic "Thread" style on a feature
        // even when the part has no threaded-cylinder base style. Treat it
        // as absent paint, leaving the actual bore and thread data intact.
        public static string PaintStyle(string style)
        {
            string name = (style ?? "").Trim();
            return String.Equals(name,"Thread",StringComparison.OrdinalIgnoreCase) ? "" : name;
        }

        public static string Name(string style)
        {
            string name = PaintStyle(style);
            if (name.Length == 0) return "";
            lock (colors)
            {
                string label;
                if (!labels.TryGetValue(name,out label))
                {
                    Color known = Color.FromName(name);
                    label = known.IsKnownColor ? known.Name : name;
                    labels.Add(name,label);
                }
                return label;
            }
        }

        public static void Register(string name, Color ink)
        {
            lock (colors) colors[name] = ink;
        }

        public static Color Ink(string name)
        {
            Color ink;
            lock (colors) if (colors.TryGetValue(name,out ink)) return ink;
            ink = Color.FromName(name);
            return ink.IsKnownColor ? ink : Color.SlateGray;
        }
    }
}
