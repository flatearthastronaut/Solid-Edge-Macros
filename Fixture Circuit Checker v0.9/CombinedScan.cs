using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace FixtureChecker
{
    // This snapshot contains model values, never a COM reference. Both engines
    // receive the same surface objects, including the same topology and IDs.
    internal sealed partial class CombinedScan
    {
        public readonly Dictionary<string,ScanLocation> Locations = new Dictionary<string,ScanLocation>();
        public Dictionary<string,ScanLocation> PreviewLocations;
        public List<IntegrityFinding> Integrity;
        public List<Finding> Measurements;
        public List<Finding> WithCounterbores;
        public Targets Envelope;
        public bool Assembly;
        // A circuit-only run still has assembly poses and joints. Keep the
        // scope of the actual scan independent of the current UI selection.
        public bool HardwareChecked;
        public double MaxSensingDiameter=TraceEngine.DefaultSensingDiameter;
        public bool ExternalChecked;
        public int TubeCount;
        public int FaceCount;
        public int? AllowedUncoloredDrills;
        public List<PartChoice> VisibleChoices;
        public readonly SortedSet<string> Circuits = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Uncolored = new HashSet<string>();
        public readonly HashSet<string> ClampPorts = new HashSet<string>();

        // The cache lives for one run. Identical native solids share local
        // measurements only. Every occurrence keeps a separate world pose,
        // set of surface objects, and references on both sides of each result.
        internal sealed class LocalPart
        {
            public List<Surface> Faces;
            public List<Finding> Pairs = new List<Finding>();
            public List<Finding> WithCounterbores;
            public HashSet<long> ChamberOpenings;
            public HashSet<int> PlungerProfile;

            // Identical body files can have different installed pistons or
            // missing seals. Only reuse clearances for the same openings.
            public bool SameOpenings(HashSet<long> openings,HashSet<int> profile=null)
            {
                return (ChamberOpenings==openings ||
                    (ChamberOpenings!=null && openings!=null && ChamberOpenings.SetEquals(openings))) &&
                    (PlungerProfile==profile ||
                    (PlungerProfile!=null && profile!=null && PlungerProfile.SetEquals(profile)));
            }

            public void Measure(Targets envelope,Func<int,int,double> distance,Func<bool> cancel,Action<ScanProgress> progress,
                IEnumerable<IntegrityFinding> sensing=null)
            {
                List<Surface> complete;
                var drilled=TraceEngine.ClearanceFaces(Faces,cancel,out complete);
                // Both clearance lists share these exact tip faces. Apply the
                // feed color only after the local entrance rules reset them.
                if (sensing!=null)
                    foreach (var tip in sensing) tip.First.InferredCircuit=tip.SensingFeedColor;
                Pairs=Scan.Run(drilled,complete,envelope,distance,cancel,progress,out WithCounterbores,
                    ChamberOpenings,PlungerProfile);
            }

            public LocalPart CopyFor(string name, Func<bool> cancel,List<Surface> existing=null)
            {
                // On the second pass the tracer already has the surfaces for
                // this occurrence. Reuse those exact instances for both sets
                // so a selected gap still resolves to its connected circuit.
                var copy = new LocalPart { Faces = existing ?? new List<Surface>(Faces.Count),
                    ChamberOpenings=ChamberOpenings, PlungerProfile=PlungerProfile };
                var local = new Dictionary<Surface,Surface>();
                for (int i=0;i<Faces.Count;++i)
                {
                    if (cancel()) throw new OperationCanceledException();
                    var face=Faces[i];
                    var instance=existing==null ? face.ForOccurrence(name) : existing[i];
                    if (existing==null) copy.Faces.Add(instance);
                    else
                    {
                        if (instance.Id!=face.Id || instance.Selection!=name)
                            throw new InvalidOperationException("Part faces changed. Reload the assembly.");
                        instance.InferredCircuit=face.InferredCircuit;
                        instance.ClearanceTapId=face.ClearanceTapId;
                    instance.AccessWallId=face.AccessWallId;
                    }
                    local.Add(face,instance);
                }
                copy.Pairs=CopyPairs(Pairs,local,cancel);
                copy.WithCounterbores=WithCounterbores==null || WithCounterbores==Pairs ? copy.Pairs :
                    CopyPairs(WithCounterbores,local,cancel);
                return copy;
            }

            static List<Finding> CopyPairs(List<Finding> source,Dictionary<Surface,Surface> local,Func<bool> cancel)
            {
                var pairs=new List<Finding>(source.Count);
                foreach (var pair in source)
                {
                    if (cancel()) throw new OperationCanceledException();
                    var row = pair.AtTarget(pair.Target);
                    row.First = local[pair.First];
                    row.Second = local[pair.Second];
                    row.FirstFaces = pair.FirstFaces.Select(f => local[f]).ToArray();
                    row.SecondFaces = pair.SecondFaces.Select(f => local[f]).ToArray();
                    pairs.Add(row);
                }
                return pairs;
            }
        }

        public static CombinedScan Read(string[] selections, Targets limits, Func<bool> cancel, Action<ScanProgress> progress,
            bool allVisible=false, Func<CircuitColorException,bool> allowUncolored=null, bool includeHardware=true, bool includeExternal=false,
            double maxSensingDiameter=TraceEngine.DefaultSensingDiameter)
        {
            // Visibility can change while the picker is open. Take a fresh
            // occurrence inventory on this STA before activating any part.
            var choices = allVisible ? SolidEdgeSource.Discover(cancel,progress) : null;
            if (allVisible) selections = choices.Where(p=>p.Visible && p.Available).Select(p=>p.Name).ToArray();
            using (var session = new ActivationScope())
            {
                try
                {
                    var result = Inspect(selections,limits,cancel,progress,session,choices,allowUncolored,includeHardware,includeExternal,maxSensingDiameter);
                    result.VisibleChoices = choices;
                    return result;
                }
                catch (CircuitColorException error)
                {
                    // A visibility change or newly detected style still
                    // belongs in the picker when a missing color stops work.
                    error.VisibleChoices = choices;
                    throw;
                }
            }
        }

        // An inactive component may turn out to be a surface model or an
        // invalid solid only after activation. In All Visible Parts, give it
        // the same disabled picker state as an already active invalid part.
        static SolidEdgeSource OpenForScan(string name, ActivationScope session, Dictionary<string,PartChoice> byName)
        {
            try { return new SolidEdgeSource(name,session,byName!=null); }
            catch (UnsupportedSolidException)
            {
                if (byName==null) throw;
                byName[name].Available=false;
                byName[name].UnsupportedSolid=true;
                byName[name].Reason="No valid single solid";
                return null;
            }
        }

        static CombinedScan Inspect(string[] selections, Targets limits, Func<bool> cancel,
            Action<ScanProgress> progress, ActivationScope session, List<PartChoice> choices,
            Func<CircuitColorException,bool> allowUncolored, bool includeHardware, bool includeExternal,double maxSensingDiameter)
        {
            bool allVisible = choices!=null;
            var byName = allVisible ? choices.Where(p=>p.Visible && p.Available).ToDictionary(p=>p.Name) : null;
            if (selections == null || selections.Length == 0)
                throw new InvalidOperationException(allVisible ? "No eligible visible parts. Show the parts to check and reload." : "Choose at least one part.");
            var snapshot = new CombinedScan { Envelope = ClearanceResults.Envelope(limits), MaxSensingDiameter=maxSensingDiameter,
                Measurements = new List<Finding>(), WithCounterbores=new List<Finding>() };
            var bodies = new Dictionary<string,List<Surface>>();
            var cache = new Dictionary<Tuple<string,int>,LocalPart>();
            Inventory hardware = null;
            ScanLocation first = null;
            int visited=0;
            foreach (string selection in selections.Distinct())
            using (var source = OpenForScan(selection,session,byName))
            {
                if (cancel()) throw new OperationCanceledException();
                ++visited;
                if (source==null) continue;
                string label = String.Format("Part {0} of {1}   /   {2}", visited, selections.Length, selection);
                Action<ScanProgress> update = p => { p.Part = label; if (progress != null) progress(p); };
                var location = source.Location(selection);
                if (first == null) first = location;
                else if (first.Document != location.Document || first.Window != location.Window || location.Placement == null)
                    throw new InvalidOperationException("The active assembly changed. Reload the file.");
                snapshot.Locations.Add(selection,location);
                var key = Tuple.Create(location.Part,location.Generation);
                LocalPart local;
                if (!String.IsNullOrWhiteSpace(location.Part) && cache.TryGetValue(key,out local))
                {
                    update(new ScanProgress(ScanStage.Faces,local.Faces.Count,local.Faces.Count));
                    local = local.CopyFor(selection,cancel);
                }
                else
                {
                    local = new LocalPart { Faces=source.Read(cancel,update) };
                    foreach (var face in local.Faces) face.Selection = selection;
                    // Selecting an O-ring or plug must not remove it from the
                    // assembly inventory used by the plate's seat checks.
                    // Before assembly completion, skip the hardware inventory.
                    // Port alignment is independent of installed O-rings.
                    if (includeHardware && bodies.Count==0 && location.Placement!=null)
                        hardware = source.ReadHardware(cancel,update,new HashSet<string>(selections));
                    if (!String.IsNullOrWhiteSpace(location.Part)) cache.Add(key,local);
                }
                // A purchased clamp contains moving parts and decorative
                // finishes. Its interfaces belong in the assembly trace, but
                // its internal machining never enters either clearance cache.
                bool clamp = location.Family=="Clamp";
                var colors = clamp ? new string[0] : local.Faces.Where(f => f.Kind==Surface.Cylinder && f.Circuit!="").Select(f=>f.Circuit).Distinct().ToArray();
                if (allVisible) byName[selection].Colors=colors.Take(1).ToArray();
                if (clamp) snapshot.ClampPorts.Add(selection);
                else if (colors.Length==0) snapshot.Uncolored.Add(selection);
                snapshot.Circuits.UnionWith(colors);
                bodies.Add(selection,local.Faces);
                snapshot.FaceCount += local.Faces.Count;
                source.VerifyCurrent();
                location.Verify(source.Location(selection));
            }
            if (first==null) throw new InvalidOperationException("No valid visible solids. Check the component files in Solid Edge.");
            snapshot.Assembly = first.Placement != null;
            snapshot.HardwareChecked = includeHardware && hardware != null;
            snapshot.PreviewLocations = snapshot.Locations;
            if (!allVisible && snapshot.HardwareChecked)
            {
                snapshot.ReadPistonSupports(bodies,hardware,session,cancel,progress);
                if (hardware.SupportLocations.Count>0)
                {
                    snapshot.PreviewLocations = new Dictionary<string,ScanLocation>(snapshot.Locations);
                    foreach (var pair in hardware.SupportLocations) snapshot.PreviewLocations.Add(pair.Key,pair.Value);
                }
            }
            var recesses=allVisible && snapshot.Assembly ?
                SolidEdgeSource.ReadPortRecesses(choices,first,session,cancel,progress) : null;
            snapshot.ExternalChecked=includeExternal && snapshot.Assembly;
            var external=snapshot.ExternalChecked ? snapshot.ReadLines(first,bodies,cache,session,cancel,progress) : null;
            Func<string,Tuple<ScanLocation,List<Surface>>> readMate=null;
            if (!allVisible && snapshot.HardwareChecked)
            {
                // Supplemental faces need their own preview poses. They must
                // never enter the selected list, paint checks or gap scan.
                if (snapshot.PreviewLocations==snapshot.Locations)
                    snapshot.PreviewLocations=new Dictionary<string,ScanLocation>(snapshot.Locations);
                readMate=name=>{
                    List<Surface> faces;
                    if (external!=null && external.Extra.TryGetValue(name,out faces))
                        return Tuple.Create(snapshot.PreviewLocations[name],faces);
                    if (hardware.SupportLocations.ContainsKey(name))
                    {
                        faces=hardware.SupportParts.FirstOrDefault(p=>p.Count>0 && p[0].Selection==name);
                        return faces==null ? null : Tuple.Create(hardware.SupportLocations[name],faces);
                    }
                    try
                    {
                        faces=snapshot.ReadSupplement(first,name,"Checking face seals",false,cache,session,cancel,progress);
                        return Tuple.Create(snapshot.PreviewLocations[name],faces);
                    }
                    catch (UnsupportedSolidException ex) { hardware.Warnings.Add(ex.Message+" Face seal not checked."); }
                    catch (COMException ex) { hardware.Warnings.Add(name+"  Cannot read mating port ("+ex.ErrorCode.ToString("X8")+")."); }
                    return null;
                };
            }
            ExcludedPortReader readExcluded=null;
            if (snapshot.Assembly)
                readExcluded=points=>{
                    var mates=SolidEdgeSource.ReadExcludedPorts(points,first,session,cancel,progress);
                    // Only the UI and the final placement verification need
                    // these locations. Never enlarge the user's selection.
                    if (mates.Count!=0 && snapshot.PreviewLocations==snapshot.Locations)
                        snapshot.PreviewLocations=new Dictionary<string,ScanLocation>(snapshot.Locations);
                    foreach (var mate in mates)
                        snapshot.PreviewLocations.Add(mate.Item1.Selection,mate.Item1);
                    return mates;
                };
            snapshot.Integrity = TraceEngine.CheckAssembly(bodies,snapshot.PreviewLocations,hardware,cancel,progress,
                (face,p,d) => {
                    if (cancel()) throw new OperationCanceledException();
                    using (var source = new SolidEdgeSource(face.Selection,session,allVisible))
                    {
                        snapshot.Locations[face.Selection].Verify(source.Location(face.Selection));
                        return source.HitFace(face.Id,p,d);
                    }
                },true,error => {
                    if (allowUncolored==null) return false;
                    // At this point every part reader has closed. Release any
                    // remaining occurrence references before waiting for the
                    // UI. Continue with the same detached faces and joints.
                    session.Restore();
                    if (!allowUncolored(error)) return false;
                    snapshot.AllowedUncoloredDrills=error.Missing.Length;
                    return true;
                },snapshot.HardwareChecked,recesses,external,readMate,maxSensingDiameter,readExcluded)
                .OrderBy(x => x.Status == "Error" ? 0 : x.Status == "Review" ? 1 : 2)
                .ThenBy(x => x.Circuit).ThenBy(x => x.Check).ToList();
            // A side port can be the only place a conflicting style appears.
            // Offer it in the filter without importing unrelated clamp paint.
            if (snapshot.ExternalChecked)
                foreach (var joint in snapshot.Integrity.Where(r=>r.External && r.Check=="Connection" &&
                    r.First!=null && snapshot.ClampPorts.Contains(r.First.Selection) && r.First.Circuit!=""))
                    snapshot.Circuits.Add(joint.First.Circuit);
            if (allVisible) snapshot.Integrity.AddRange(SkippedSolids(choices,snapshot.Integrity,recesses));
            // Do not measure until color validation or explicit confirmation.
            var entrances=snapshot.Integrity.Where(r=>r.ChamberOpenings!=null).GroupBy(r=>r.First.Selection)
                .ToDictionary(g=>g.Key,g=>new HashSet<long>(g.SelectMany(r=>r.ChamberOpenings)));
            var plungers=snapshot.Integrity.Where(r=>r.PlungerProfile!=null).GroupBy(r=>r.First.Selection)
                .ToDictionary(g=>g.Key,g=>new HashSet<int>(g.SelectMany(r=>r.PlungerProfile)));
            // The same stop file can be fed by different circuits or have
            // no mate. Inferred clearance colors belong to this instance only.
            var sensing=snapshot.Integrity.Where(r=>r.SensingFeedColor!=null).ToLookup(r=>r.First.Selection);
            foreach (var group in sensing) snapshot.Uncolored.Remove(group.Key);
            cache.Clear();
            foreach (var pair in bodies.Where(b=>!snapshot.Uncolored.Contains(b.Key) && !snapshot.ClampPorts.Contains(b.Key)))
            {
                var where = snapshot.Locations[pair.Key];
                var key = Tuple.Create(where.Part,where.Generation);
                HashSet<long> openings;
                entrances.TryGetValue(pair.Key,out openings);
                HashSet<int> profile;
                plungers.TryGetValue(pair.Key,out profile);
                LocalPart local;
                bool reusable=!sensing.Contains(pair.Key) && !String.IsNullOrWhiteSpace(where.Part);
                if (reusable && cache.TryGetValue(key,out local) && local.SameOpenings(openings,profile))
                    local = local.CopyFor(pair.Key,cancel,pair.Value);
                else
                using (var source = new SolidEdgeSource(pair.Key,session,allVisible))
                {
                    where.Verify(source.Location(pair.Key));
                    local = new LocalPart { Faces=pair.Value, ChamberOpenings=openings, PlungerProfile=profile };
                    local.Measure(snapshot.Envelope,source.Distance,cancel,p => {
                            p.Part=pair.Key;
                            if (progress!=null) progress(p);
                        },sensing[pair.Key]);
                    source.VerifyCurrent();
                    if (reusable) cache[key]=local;
                }
                snapshot.Measurements.AddRange(local.Pairs);
                snapshot.WithCounterbores.AddRange(local.WithCounterbores);
            }
            snapshot.Measurements = snapshot.Measurements.OrderBy(r => r.Gap ?? -1).ToList();
            snapshot.WithCounterbores = snapshot.WithCounterbores.OrderBy(r=>r.Gap ?? -1).ToList();
            // Recheck early occurrences after the rest have been measured.
            // No face IDs may outlive a move, recompute or document switch.
            if (recesses!=null) SolidEdgeSource.VerifyPortLocations(recesses,session,cancel);
            if (snapshot.PreviewLocations.Count > 1 || snapshot.AllowedUncoloredDrills.HasValue ||
                (recesses!=null && recesses.Count>0))
                foreach (var kv in snapshot.PreviewLocations)
                using (var source = SolidEdgeSource.OpenResult(kv.Value,session,allVisible))
                {
                    if (cancel()) throw new OperationCanceledException();
                    kv.Value.Verify(source.Location(kv.Key));
                }
            return snapshot;
        }

        // Reuse only detached local geometry. Even when two occurrences use
        // the same solid their assembly transforms and highlight IDs differ.
        List<Surface> ReadSupplement(ScanLocation first,string name,string label,bool visibleOnly,
            Dictionary<Tuple<string,int>,LocalPart> cache,ActivationScope session,Func<bool> cancel,Action<ScanProgress> progress)
        {
            using (var source=new SolidEdgeSource(name,session,visibleOnly))
            {
                var where=source.Location(name);
                if (first.Window!=where.Window || first.Document!=where.Document || where.Placement==null)
                    throw new InvalidOperationException("The assembly changed. Run checks again.");
                var key=Tuple.Create(where.Part,where.Generation);
                LocalPart part;
                if (String.IsNullOrWhiteSpace(where.Part) || !cache.TryGetValue(key,out part))
                {
                    part=new LocalPart { Faces=source.Read(cancel,p=>{
                        p.Part=label+"  /  "+name;
                        if (progress!=null) progress(p);
                    }) };
                    if (!String.IsNullOrWhiteSpace(where.Part)) cache.Add(key,part);
                }
                source.VerifyCurrent();
                where.Verify(source.Location(name));
                PreviewLocations.Add(name,where);
                return part.Faces.Select(f=>f.ForOccurrence(name)).ToList();
            }
        }

        // One warning per model, including repeated instances. The hardware
        // checker already reports an invalid plug at its actual port.
        internal static IEnumerable<IntegrityFinding> SkippedSolids(List<PartChoice> choices, List<IntegrityFinding> results,
            List<PortRecess> recesses=null)
        {
            var reported = new HashSet<string>(results.Where(r=>r.InvalidSolidName!=null).Select(r=>r.InvalidSolidName));
            var partialReads = recesses==null ? null : new HashSet<string>(recesses.Select(r=>r.Location.Selection));
            foreach (var group in choices.Where(p=>p.Visible && p.UnsupportedSolid && !reported.Contains(p.Name))
                .GroupBy(p=>p.SourceFile ?? p.Name,StringComparer.OrdinalIgnoreCase))
            {
                string number = group.Count()==1 ? "1 occurrence" : group.Count()+" occurrences";
                string reason=partialReads!=null && group.Any(p=>partialReads.Contains(p.Name)) ?
                    "Invalid solid. Only port alignment could be checked." : "skipped. Solid Edge did not return one valid solid.";
                yield return new IntegrityFinding { Status="Review", Circuit="Assembly", Check="Component",
                    Detail=System.IO.Path.GetFileName(group.Key)+" ("+number+") "+reason+" "+
                        String.Join(" | ",group.Select(p=>p.Name)) };
            }
        }

        // A higher target outside the measured envelope needs another scan.
        // Never silently truncate the results at the last measurement limit.
        public ClearanceResults At(Targets limits,bool excludeCounterbores=true)
        {
            var measurements=excludeCounterbores ? Measurements : WithCounterbores ?? Measurements;
            return limits.Passages <= Envelope.Passages && limits.Holes <= Envelope.Holes ?
                new ClearanceResults(limits, measurements) : null;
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
            return color == null || row.Circuit == color || row.Circuit.Split(new[] {" + "},StringSplitOptions.None).Any(s => s.Trim() == color);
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
