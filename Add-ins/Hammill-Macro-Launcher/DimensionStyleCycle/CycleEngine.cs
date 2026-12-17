using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Hammill.Automation;

namespace Hammill.DimensionStyleCycle
{
    internal static class CycleEngine
    {
        // ObjectType.igDimension, verified from the bundled SDK framework interop.
        internal const int DimensionObjectType = 488188096;

        // SDK DimLinearUnitConstants, DimTextOrientationConstants and
        // DimRoundOffTypeConstants. Read the dimension's private style before
        // assigning a name, since doing so can reset local display overrides.
        private sealed class Display
        {
            private const int Inches = 5, Millimeters = 3, Horizontal = 1, Vertical = 2, DecimalMode = 1;
            private readonly bool dual;
            private readonly int primary, secondary, orientation, primaryPrecision, secondaryPrecision;
            internal readonly string Family;

            internal Display(dynamic style)
            {
                dual = (bool)style.DualDisplay;
                primary = (int)style.PrimaryUnits;
                secondary = (int)style.SecondaryUnits;
                orientation = (int)style.TextOrientation;
                if (orientation != Horizontal && orientation != Vertical)
                    throw new InvalidOperationException("Cycle Places supports horizontal and vertical dimension text. The dimension was not changed.");
                if (dual ? !((primary == Millimeters && secondary == Inches) || (primary == Inches && secondary == Millimeters))
                         : primary != Inches)
                    throw new InvalidOperationException("Cycle Places requires inch or dual inch/millimeter units. The dimension was not changed.");
                if (!DecimalInches((object)style))
                    throw new InvalidOperationException("Cycle Places requires decimal inches. The dimension was not changed.");
                Family = (orientation == Vertical ? "Vertical " : "") + (dual ? "Inch-Metric" : "Inch");
                primaryPrecision = (int)style.PrimaryDecimalRoundOff;
                secondaryPrecision = (int)style.SecondaryDecimalRoundOff;
            }

            private bool DecimalInches(dynamic style)
            {
                return (primary == Inches ? (int)style.RoundOffType : (int)style.SecondaryLinearRoundOffType) == DecimalMode;
            }

            internal bool Compatible(dynamic style)
            {
                return (bool)style.DualDisplay == dual && (int)style.PrimaryUnits == primary &&
                    (!dual || (int)style.SecondaryUnits == secondary) && (int)style.TextOrientation == orientation &&
                    DecimalInches((object)style);
            }

            internal bool Equivalent(object definitions, StyleIndex index, string name)
            {
                int precision = primary == Inches ? primaryPrecision : secondaryPrecision;
                using (var scope = new ComScope())
                {
                    dynamic candidate;
                    try { candidate = scope.Own(index.Find(definitions, name)); }
                    catch (MissingStyleException)
                    {
                        // Older drafts may lack the entire standard family. Use
                        // only the exact standard counterpart as an order marker
                        // when absent. Import and verify just the next style.
                        int places = precision - 2; // SDK decimal round-off enum
                        if (places < 2 || places > 4 || (dual && primary != Millimeters)) return false;
                        int group = (orientation == Vertical ? 3 : 1) + (dual ? 1 : 0);
                        string standard = group + " " + places + " place" + (dual ? " m[i]" : "") +
                            (orientation == Vertical ? " (vert)" : "");
                        return String.Equals(name, standard, StringComparison.OrdinalIgnoreCase);
                    }
                    return Compatible((object)candidate) &&
                        (primary == Inches ? (int)candidate.PrimaryDecimalRoundOff : (int)candidate.SecondaryDecimalRoundOff) == precision;
                }
            }

            internal void Restore(dynamic style)
            {
                // Restoring the old name alone loses the very overrides that
                // selected this family. Restore them too if a write failed.
                if ((int)style.PrimaryUnits != primary) style.PrimaryUnits = primary;
                if ((int)style.SecondaryUnits != secondary) style.SecondaryUnits = secondary;
                if ((bool)style.DualDisplay != dual) style.DualDisplay = dual;
                if ((int)style.TextOrientation != orientation) style.TextOrientation = orientation;
                if ((int)style.PrimaryDecimalRoundOff != primaryPrecision) style.PrimaryDecimalRoundOff = primaryPrecision;
                if ((int)style.SecondaryDecimalRoundOff != secondaryPrecision) style.SecondaryDecimalRoundOff = secondaryPrecision;
                if (!Compatible((object)style) || (int)style.PrimaryDecimalRoundOff != primaryPrecision ||
                    (int)style.SecondaryDecimalRoundOff != secondaryPrecision)
                    throw new InvalidOperationException("Original dimension display settings were not retained.");
            }
        }

        public static string Run(object document, StyleSequence sequence, StyleIndex index, Action<string> importMissing = null)
        {
            // The caller owns document. This scope owns only getter/Item results;
            // never FinalReleaseComObject or keep COM references between clicks.
            if (document == null || (int)((dynamic)document).Type != 2)
                throw new InvalidOperationException("Activate a draft and select one existing dimension.");
            using (var scope = new ComScope())
            {
                dynamic selection = scope.Own(((dynamic)document).SelectSet);
                if ((int)selection.Count != 1) throw new InvalidOperationException("Select exactly one existing dimension, then click Cycle Places.");
                dynamic dimension = scope.Own(selection.Item(1));
                if ((int)dimension.Type != DimensionObjectType)
                    throw new InvalidOperationException("The selected object is not a dimension. Select one existing dimension first.");
                int kind = (int)dimension.DimensionType;
                if (kind == 3 || kind == 7 || kind == 11)
                    throw new InvalidOperationException("This command cycles inch-based dimension styles. Angular dimensions are left unchanged.");
                dynamic style = scope.Own(dimension.Style);
                string source = (string)style.Name;
                dynamic definitions = scope.Own(((dynamic)document).DimensionStyles);
                var display = new Display((object)style);
                string target = sequence.Next(display.Family, source,
                    name => display.Equivalent((object)definitions, index, name));
                object found;
                try { found = index.Find((object)definitions, target); }
                catch (MissingStyleException)
                {
                    if (importMissing == null) throw;
                    // Only a genuinely absent name triggers I/O. Ambiguous names
                    // and invalid selections must never open or import a master.
                    // Restore selection even if the source cannot supply a style.
                    try { importMissing(target); }
                    finally { if ((int)selection.Count == 0) selection.Add((object)dimension); }
                    index.Invalidate();
                    found = index.Find((object)definitions, target);
                }
                dynamic targetDefinition = scope.Own(found);
                target = (string)targetDefinition.Name;
                // A misplaced entry in the text file must not silently switch
                // inch/dual units or reverse the primary/secondary unit order.
                if (!display.Compatible((object)targetDefinition))
                    throw new InvalidOperationException("The draft definition of '" + target.Trim() + "' in [" + display.Family +
                        "] has incompatible units, unit order, decimal format or text orientation. The dimension was not changed.");

                var original = new DimensionState((object)dimension);
                try
                {
                    // Name on the dimension's private DimStyle chooses an existing
                    // definition. Setting Name on targetDefinition would rename the
                    // shared style, so that object is strictly read-only here.
                    style.Name = target;
                    original.RestoreAndVerify((object)dimension);
                    if (!String.Equals((string)style.Name, target, StringComparison.OrdinalIgnoreCase) || !display.Compatible((object)style))
                        throw new InvalidOperationException("Solid Edge did not retain the requested style, unit order or text orientation.");
                    // No SelectSet.Clear, new command, or selection tool: the same
                    // native dimension remains selected for the next button press.
                    return target;
                }
                catch (Exception error)
                {
                    string recovery;
                    try
                    {
                        style.Name = source;
                        display.Restore((object)style);
                        original.RestoreAndVerify((object)dimension);
                        if (!String.Equals((string)style.Name, source, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("Original style was not retained.");
                        recovery = " Original style and display restored.";
                    }
                    catch (Exception restoreError) { recovery = " Recovery needs review: " + restoreError.Message; }
                    throw new InvalidOperationException("Could not change the dimension style: " + error.Message + recovery, error);
                }
            }
        }
    }

    internal sealed class DimensionState
    {
        // Named styles can replace local presentation. Preserve the engineering
        // text, explicit tolerance amounts, display mode and manual leader position
        // on the dimension while allowing the new style to supply decimal precision.
        private static readonly string[] Fields = {
            "PrefixString", "SuffixString", "SubfixString", "SuperfixString", "SubfixString2", "SubfixAlignment", "OverrideString",
            "PrimaryUpperTolerance", "PrimaryLowerTolerance", "PrimaryToleranceSymbol",
            "SecondaryUpperTolerance", "SecondaryLowerTolerance", "SecondaryToleranceSymbol",
            "DisplayType", "TrackDistance", "TrackAngle", "BreakPosition", "BreakDistance"
        };
        private readonly Dictionary<string, object> values = new Dictionary<string, object>();
        private readonly double measured;
        internal DimensionState(object dimension, params string[] excluded)
        {
            measured = (double)((dynamic)dimension).Value;
            foreach (string field in Fields)
                if (Array.IndexOf(excluded, field) < 0) values.Add(field, Read(dimension, field));
        }
        private static object Read(object target, string field)
        { return target.GetType().InvokeMember(field, BindingFlags.GetProperty, null, target, null, CultureInfo.InvariantCulture); }
        internal void RestoreAndVerify(object dimension)
        {
            foreach (var field in values)
            {
                if (!Object.Equals(Read(dimension, field.Key), field.Value))
                    dimension.GetType().InvokeMember(field.Key, BindingFlags.SetProperty, null, dimension, new[] { field.Value }, CultureInfo.InvariantCulture);
                if (!Object.Equals(Read(dimension, field.Key), field.Value))
                    throw new InvalidOperationException("Could not preserve " + field.Key + ".");
            }
            // Never assign Value: that could drive model geometry. A style change
            // must preserve the measured value and the original native dimension.
            if ((double)((dynamic)dimension).Value != measured) throw new InvalidOperationException("The measured value changed unexpectedly.");
        }
    }
}
