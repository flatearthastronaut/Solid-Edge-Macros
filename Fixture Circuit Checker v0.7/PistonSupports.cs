using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace FixtureChecker
{
    internal sealed partial class CombinedScan
    {
        // A range only decides whether to open the solid. Exact groove,
        // running surface and ring geometry still decide the result. Use
        // the actual bore axis, since a trimmed face may have an off-axis
        // box center and each chuck can have a different assembly rotation.
        internal static bool NearPistonBore(Surface bore, Pose pose, MateRange box)
        {
            var axis=pose.Rotate(bore.Normal);
            var center=(box.Low+box.High)*.5;
            var delta=center-pose.World(bore.Point);
            if (delta.Radial(axis)>Math.Max(.020,bore.Radius*.25)) return false;
            var span=new V(bore.High)-new V(bore.Low);
            double half=.5*(Math.Abs(span.X*bore.Axis[0])+Math.Abs(span.Y*bore.Axis[1])+Math.Abs(span.Z*bore.Axis[2]));
            // End seals and caps can sit beyond the main cylinder.
            return Math.Abs((center-pose.World(bore.Mid)).Dot(axis))<=half+2*bore.Radius;
        }

        // Manual full scans can select the hydraulic body without selecting
        // the moving parts. Keep supplemental solids out of the passage list,
        // clearance cache and selected count, just like other seal hardware.
        void ReadPistonSupports(Dictionary<string,List<Surface>> bodies, Inventory hardware, ActivationScope session,
            Func<bool> cancel, Action<ScanProgress> progress)
        {
            if (hardware.SupportRanges.Count==0) return;
            var names=new HashSet<string>();
            foreach (var entry in bodies)
            {
                if (cancel()) throw new OperationCanceledException();
                var pose=Locations[entry.Key].Placement;
                if (pose==null) continue;
                foreach (var bore in TraceEngine.PistonTargets(entry.Value,cancel))
                    foreach (var box in hardware.SupportRanges)
                    {
                        if (cancel()) throw new OperationCanceledException();
                        if (!bodies.ContainsKey(box.Name) && NearPistonBore(bore,pose,box)) names.Add(box.Name);
                    }
            }
            var first=Locations.Values.First();
            var cache=new Dictionary<Tuple<string,int>,LocalPart>();
            int index=0;
            foreach (string name in names)
            {
                if (cancel()) throw new OperationCanceledException();
                if (progress!=null) progress(new ScanProgress(ScanStage.Hardware,index++,names.Count) { Part=name });
                try
                {
                    using (var source=new SolidEdgeSource(name,session,false))
                    {
                        var where=source.Location(name);
                        if (first.Document!=where.Document || first.Window!=where.Window || where.Placement==null)
                            throw new InvalidOperationException("The active assembly changed. Reload the file.");
                        var key=Tuple.Create(where.Part,where.Generation);
                        LocalPart part;
                        if (!String.IsNullOrWhiteSpace(where.Part) && cache.TryGetValue(key,out part))
                            part=part.CopyFor(name,cancel);
                        else
                        {
                            part=new LocalPart { Faces=source.Read(cancel,p=>{
                                if (progress!=null) { p.Part=name; progress(p); }
                            }) };
                            foreach (var face in part.Faces) face.Selection=name;
                            if (!String.IsNullOrWhiteSpace(where.Part)) cache.Add(key,part);
                        }
                        source.VerifyCurrent();
                        where.Verify(source.Location(name));
                        hardware.SupportLocations.Add(name,where);
                        hardware.SupportParts.Add(part.Faces);
                    }
                }
                catch (UnsupportedSolidException ex) { hardware.Warnings.Add(ex.Message+" Piston hardware not checked."); }
                catch (COMException ex)
                {
                    hardware.Warnings.Add(name+" could not be read for piston checks ("+ex.ErrorCode.ToString("X8")+").");
                }
            }
            if (progress!=null && names.Count>0) progress(new ScanProgress(ScanStage.Hardware,names.Count,names.Count));
        }
    }
}
