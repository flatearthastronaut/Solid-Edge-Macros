using System;
using Hammill.Automation;
using Hammill.DimensionStyleCycle;

namespace Hammill.MacroLauncher
{
    internal static class SubfixCycle
    {
        // SolidEdgeFrameworkSupport.SubfixAlignmentConstants.seSubfixAlignCenter
        private const int Center = 1;
        private static readonly string[] Presets = { "TYP(2)", "TYP(3)", "TYP(4)", "B.C.", "INT", "S.C.", "" };
        internal static readonly string Description = "Cycle the centered subfix through " +
            String.Join(", ", Presets, 0, Presets.Length - 1) + ", then blank.";

        private static string Next(string current)
        {
            // Read the actual first subfix on each click. A saved dimension or a
            // dimension selected between clicks resumes at its own position.
            string text = (current ?? "").Trim();
            for (int i = 0; i < Presets.Length; i++)
                if (String.Equals(text, Presets[i], StringComparison.OrdinalIgnoreCase))
                    return Presets[(i + 1) % Presets.Length];
            throw new InvalidOperationException("This dimension has a custom subfix. Clear it in Dimension Prefix if you want to start the cycle.");
        }

        internal static void Run(object application)
        {
            if (application == null) throw new InvalidOperationException("Reconnect Hammill Add-ins before cycling subfixes.");
            using (var scope = new ComScope())
            {
                dynamic document = scope.Own(((dynamic)application).ActiveDocument);
                if (document == null || (int)document.Type != 2)
                    throw new InvalidOperationException("Activate a draft and select one existing dimension.");
                dynamic selection = scope.Own(document.SelectSet);
                if ((int)selection.Count != 1) throw new InvalidOperationException("Select exactly one dimension, then click Cycle Subfix.");
                dynamic dimension = scope.Own(selection.Item(1));
                if ((int)dimension.Type != CycleEngine.DimensionObjectType)
                    throw new InvalidOperationException("Select a dimension, not a callout or another drawing object.");

                string original = (string)dimension.SubfixString ?? "";
                int alignment = (int)dimension.SubfixAlignment;
                string next = Next(original);
                // Keep prefix, suffix, second subfix, dimension type, tolerances,
                // measured value and leader placement intact even on a failed edit.
                var preserved = new DimensionState((object)dimension, "SubfixString", "SubfixAlignment");
                try
                {
                    dimension.SubfixString = next;
                    dimension.SubfixAlignment = Center;
                    preserved.RestoreAndVerify((object)dimension);
                    Verify((object)dimension, next, Center);
                }
                catch (Exception error)
                {
                    try
                    {
                        dimension.SubfixString = original;
                        dimension.SubfixAlignment = alignment;
                        preserved.RestoreAndVerify((object)dimension);
                        Verify((object)dimension, original, alignment);
                    }
                    catch (Exception restore)
                    {
                        throw new InvalidOperationException("Could not cycle the subfix. Check the dimension. " + restore.Message, error);
                    }
                    throw new InvalidOperationException("Original subfix restored. " + error.Message, error);
                }
            }
        }

        private static void Verify(dynamic dimension, string text, int alignment)
        {
            if (((string)dimension.SubfixString ?? "") != text || (int)dimension.SubfixAlignment != alignment)
                throw new InvalidOperationException("Solid Edge did not retain the requested subfix and alignment.");
        }
    }
}
