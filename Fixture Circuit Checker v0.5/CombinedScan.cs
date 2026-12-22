using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // This snapshot contains model values, never a COM reference. Both engines
    // receive the same surface objects, including the same topology and IDs.
    internal sealed class CombinedScan
    {
        public ScanLocation Location;
        public List<IntegrityFinding> Integrity;
        public List<Finding> Measurements;
        public Targets Envelope;
        public bool Assembly;
        public int FaceCount;

        public static CombinedScan Read(string selection, Targets limits, Func<bool> cancel, Action<ScanProgress> progress)
        {
            using (var source = new SolidEdgeSource(selection))
            {
                var snapshot = new CombinedScan { Location = source.Location(selection),
                    Envelope = ClearanceResults.Envelope(limits) };
                var plate = source.Read(cancel, progress);
                snapshot.FaceCount = plate.Count;
                var hardware = source.ReadHardware(cancel, progress);
                snapshot.Assembly = hardware != null;
                snapshot.Measurements = Scan.Run(plate, snapshot.Envelope, source.Distance, cancel, progress);
                snapshot.Integrity = TraceEngine.Check(plate, hardware, cancel, progress)
                    .OrderBy(x => x.Status == "Error" ? 0 : x.Status == "Review" ? 1 : 2)
                    .ThenBy(x => x.Circuit).ThenBy(x => x.Check).ToList();
                source.VerifyCurrent();
                snapshot.Location.Verify(source.Location(selection));
                return snapshot;
            }
        }

        // A higher target outside the measured envelope needs another scan.
        // Never silently truncate the results at the last measurement limit.
        public ClearanceResults At(Targets limits)
        {
            return limits.Passages <= Envelope.Passages && limits.Holes <= Envelope.Holes ?
                new ClearanceResults(limits, Measurements) : null;
        }

        public static bool Issue(IntegrityFinding row)
        {
            return row.Status == "Error" || row.Status == "Review";
        }

        public static bool IsPlug(IntegrityFinding row)
        {
            return row.Check.EndsWith(" plug", StringComparison.OrdinalIgnoreCase);
        }

        public static bool Includes(IntegrityFinding row, string color)
        {
            return color == null || row.Circuit == color || row.Circuit.Split('+').Any(s => s.Trim() == color);
        }

        public static bool Includes(Finding row, string color)
        {
            // The green/red pair is one measurement. Either color filter may
            // expose the pair while the overall count must include it only once.
            return color == null || row.Circuit == color || row.Other == color;
        }

        public static IntegrityFinding TraceFor(IEnumerable<IntegrityFinding> rows, IntegrityFinding selected)
        {
            var routes = rows.Where(x => x.Check == "Trace");
            if (selected != null)
            {
                if (selected.Check == "Trace") return selected;
                return routes.FirstOrDefault(x => x.Members.Contains(selected.First));
            }
            var candidates = routes.Take(2).ToArray();
            return candidates.Length == 1 ? candidates[0] : null;
        }
    }
}
