using System;

namespace FixtureChecker
{
    // The compact row shows both component occurrences, even for two holes
    // in one part. Keep the complete paths on the original surfaces for
    // navigation and repeat them in the tooltip and on the clipboard.
    internal struct GapRow
    {
        readonly Finding pair;
        public GapRow(Finding finding) { pair=finding; }

        public string FirstComponent { get { return SolidEdgeSource.LeafName(pair.First.Selection) ?? ""; } }
        public string SecondComponent { get { return SolidEdgeSource.LeafName(pair.Second.Selection) ?? ""; } }
        public string FirstFeature { get { return pair.First.Caption; } }
        public string SecondFeature { get { return pair.Second.Caption; } }
        public string Distance { get { return pair.Gap.HasValue ?
            pair.Gap.Value.ToString(Advice.GapFormat)+" in" : "Unmeasured"; } }
        public string Target { get { return "Target "+pair.Target.ToString("0.000#####")+" in"; } }

        public static string Describe(Finding pair,bool tooltip)
        {
            var row=new GapRow(pair);
            const string divider="   /   ";
            string next=tooltip ? Environment.NewLine : divider;
            return pair.Circuit+divider+pair.First.Selection+divider+row.FirstFeature+next+
                pair.Other+divider+pair.Second.Selection+divider+row.SecondFeature+next+
                "Gap "+row.Distance+divider+row.Target;
        }
    }
}
