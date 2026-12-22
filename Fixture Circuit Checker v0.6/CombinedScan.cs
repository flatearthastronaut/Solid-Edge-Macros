using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // This snapshot contains model values, never a COM reference. Both engines
    // receive the same surface objects, including the same topology and IDs.
    internal sealed class CombinedScan
    {
        public readonly Dictionary<string,ScanLocation> Locations = new Dictionary<string,ScanLocation>();
        public List<IntegrityFinding> Integrity;
        public List<Finding> Measurements;
        public Targets Envelope;
        public bool Assembly;
        public int FaceCount;

        public static CombinedScan Read(string[] selections, Targets limits, Func<bool> cancel, Action<ScanProgress> progress)
        {
            if (selections == null || selections.Length == 0)
                throw new InvalidOperationException("Choose at least one part.");
            var snapshot = new CombinedScan { Envelope = ClearanceResults.Envelope(limits), Measurements = new List<Finding>() };
            var bodies = new Dictionary<string,List<Surface>>();
            Inventory hardware = null;
            ScanLocation first = null;
            foreach (string selection in selections.Distinct())
            using (var source = new SolidEdgeSource(selection))
            {
                string label = String.Format("Part {0} of {1}   /   {2}", bodies.Count+1, selections.Length, selection);
                Action<ScanProgress> update = p => { p.Part = label; if (progress != null) progress(p); };
                var location = source.Location(selection);
                if (first == null) first = location;
                else if (first.Document != location.Document || first.Window != location.Window || location.Placement == null)
                    throw new InvalidOperationException("The active assembly changed. Reload the file.");
                snapshot.Locations.Add(selection,location);
                var faces = source.Read(cancel,update);
                foreach (var face in faces) face.Selection = selection;
                bodies.Add(selection,faces);
                snapshot.FaceCount += faces.Count;
                // Read assembly hardware once. A second pass would duplicate
                // nested seals and allow a single plug to satisfy two seats.
                if (bodies.Count == 1) hardware = source.ReadHardware(cancel,update);
                if (faces.Any(f => f.Kind == Surface.Cylinder && f.Circuit != ""))
                    snapshot.Measurements.AddRange(Scan.Run(TraceEngine.ClearanceFaces(faces,cancel),
                        snapshot.Envelope,source.Distance,cancel,update));
                source.VerifyCurrent();
                location.Verify(source.Location(selection));
            }
            snapshot.Assembly = hardware != null;
            if (hardware != null) hardware.Parts.RemoveAll(h => bodies.ContainsKey(h.Name));
            snapshot.Measurements = snapshot.Measurements.OrderBy(r => r.Gap ?? -1).ToList();
            snapshot.Integrity = TraceEngine.CheckAssembly(bodies,snapshot.Locations,hardware,cancel,progress,
                (face,p,d) => {
                    if (cancel()) throw new OperationCanceledException();
                    using (var source = new SolidEdgeSource(face.Selection))
                    {
                        snapshot.Locations[face.Selection].Verify(source.Location(face.Selection));
                        return source.HitFace(face.Id,p,d);
                    }
                })
                .OrderBy(x => x.Status == "Error" ? 0 : x.Status == "Review" ? 1 : 2)
                .ThenBy(x => x.Circuit).ThenBy(x => x.Check).ToList();
            // Recheck early occurrences after the rest have been measured.
            // No face IDs may outlive a move, recompute or document switch.
            if (bodies.Count > 1)
                foreach (var kv in snapshot.Locations)
                using (var source = new SolidEdgeSource(kv.Key))
                {
                    if (cancel()) throw new OperationCanceledException();
                    kv.Value.Verify(source.Location(kv.Key));
                }
            return snapshot;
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
