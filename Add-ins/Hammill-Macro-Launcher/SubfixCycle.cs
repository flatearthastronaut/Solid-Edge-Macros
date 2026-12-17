using System;
using System.Collections.Generic;
using System.IO;
using Hammill.Automation;
using Hammill.DimensionStyleCycle;

namespace Hammill.MacroLauncher
{
    internal sealed class SubfixSequence
    {
        internal const string FileName = "Hammill.Subfixes.txt";
        private readonly Dictionary<string,string> next = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private SubfixSequence() { }

        internal static SubfixSequence Parse(string text)
        {
            // Blank always starts and ends the cycle. Ignore layout whitespace
            // so an editor's trailing newline cannot add an extra blank step.
            var result = new SubfixSequence();
            string previous = "";
            using (var reader = new StringReader(text))
            {
                string line; int number = 0;
                while ((line = reader.ReadLine()) != null)
                {
                    number++;
                    string value = line.Trim();
                    if (value.Length == 0 || value[0] == '#' || value[0] == ';') continue;
                    if (value.IndexOfAny(new[] { '\0', '\uFFFD' }) >= 0)
                        throw new InvalidDataException("Check the text encoding on line " + number + ". Save as UTF-8.");
                    if (result.next.ContainsKey(value) || String.Equals(value, previous, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Duplicate subfix on line " + number + ": " + value);
                    result.next.Add(previous, value);
                    previous = value;
                }
            }
            if (previous.Length == 0) throw new InvalidDataException("Enter at least one subfix, one per line.");
            result.next.Add(previous, "");
            return result;
        }

        internal string Next(string current)
        {
            string value;
            if (next.TryGetValue((current ?? "").Trim(), out value)) return value;
            throw new InvalidOperationException("The current subfix is outside the shared list. Clear it in Dimension Prefix to start the cycle.");
        }
    }

    internal static class SubfixCycle
    {
        // SolidEdgeFrameworkSupport.SubfixAlignmentConstants.seSubfixAlignCenter
        private const int Center = 1;
        internal const string Description = "Cycle centered subfixes in the shared list, then clear the subfix.";

        internal static void Run(object application, SharedSequenceFile<SubfixSequence> configuration)
        {
            if (application == null || configuration == null) throw new InvalidOperationException("Reconnect Hammill Add-ins before cycling subfixes.");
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
                string next = configuration.Get().Next(original);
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
