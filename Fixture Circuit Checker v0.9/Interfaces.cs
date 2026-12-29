using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        // Local topology belongs to one occurrence. Joint candidates are the
        // only objects that cross occurrences, in assembly inches.
        sealed class Path
        {
            public TraceEngine Body;
            public List<Surface> Faces = new List<Surface>();
            public List<Mouth> Ends = new List<Mouth>();
            public HashSet<List<Surface>> Chambers = new HashSet<List<Surface>>();
            public bool Painted, Cap;
            public bool ClampPort;
            public bool Tube, Fitting, SidePort;
            public bool ExternallyPlumbed;
            public Surface Feed;
            public Mouth SensingExit;
            public string SensingColor;
        }

        sealed class Mouth
        {
            public Path Path;
            public Surface Face, Backing;
            public V Local, Point, Inward;
            public string Ring;
            public Mouth Peer;
            public Mouth SealMate;
            public bool ExcludedPort;
            public bool UnverifiedFeed;
            public bool SealMatched;
            public PortRecess AlignedRecess;
            public List<Mouth> Nearby = new List<Mouth>();
            public bool Flat;
            public double TubeRadius;
            public bool OpenJoin { get { return Peer != null && !Path.Cap && !Peer.Path.Cap; } }
        }

        Pose placement;
        string selection;

        // Measure the axial length in part coordinates. A tilted cylinder's
        // range includes a projection of its diameter as well as its length.
        static double AxialLength(Surface f)
        {
            int i = Math.Abs(f.Axis[0])>=Math.Abs(f.Axis[1]) ? 0 : 1;
            if (Math.Abs(f.Axis[2])>Math.Abs(f.Axis[i])) i=2;
            double a = Math.Abs(f.Axis[i]);
            return (f.High[i]-f.Low[i]-2*f.Radius*Math.Sqrt(Math.Max(0,1-a*a)))/a;
        }

        static bool FaceSealDepth(Surface f)
        {
            return Math.Abs(AxialLength(f)-.052)<=.0001;
        }

        string FaceSeal(Surface f)
        {
            if (f.Kind != Surface.Cylinder) return null;
            if (Gland(f)) return "P4300";
            if (!FaceSealDepth(f)) return null;
            // A short quarter-inch bore alone is ambiguous. Require a deck
            // at one rim and a two-edge floor leading to a smaller coaxial
            // bore at the other. An ordinary blind hole has no such feed.
            if (f.Diameter(.250) && HasSealFeed(f) &&
                adjacent[f].Any(p=>p.Kind==Surface.Plane && Boundary(p))) return "P4300 250";
            // Accept exact fractional and common rounded nominal diameters.
            // Do not widen the fit tolerance to every diameter in between.
            if (f.Diameter(.4375) || f.Diameter(.438) || f.Diameter(.440)) return "P4300 438";
            if (f.Diameter(.500)) return "P4300 500";
            if (f.Diameter(.625) || f.Diameter(.630)) return "P4300 625";
            return null;
        }

        // Identify an actual end plane from its shared edge. Cylinder origins
        // may be outside the solid. A through drill can have two open ends.
        static bool EndPlane(Surface plane, Surface wall, out V local, out V inward)
        {
            local = wall.Point;
            inward = wall.Normal;
            if (plane.Kind != Surface.Plane) return false;
            for (int i=0; i<3; ++i)
            {
                if (plane.High[i]-plane.Low[i] > 1e-6 || Math.Abs(wall.Axis[i]) < Parallel) continue;
                local += inward*((plane.Low[i]-wall.Origin[i])/wall.Axis[i]);
                if ((wall.Mid-local).Dot(inward) < 0) inward *= -1;
                return true;
            }
            return false;
        }

        // A purchased clamp is a consumer. Keep each inlet independent and
        // reachable only from the fixture side. Walking the imported solid's
        // edges would connect rod finishes to mounting holes and tapped holes
        // in the next part. A seat without its feed still needs joint review.
        IEnumerable<Path> ClampInlets(Func<bool> cancel)
        {
            var clamp = new Hardware { Pose=placement, Bores=adjacent.Keys.Where(s=>s.Kind==Surface.Cylinder).ToList() };
            foreach (var seat in clamp.Bores.Where(s=>s.Diameter(.438)))
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                foreach (var deck in adjacent[seat].Where(Boundary))
                {
                    V local, axis;
                    if (!EndPlane(deck,seat,out local,out axis)) continue;
                    V point=placement.World(local), inward=placement.Rotate(axis);
                    var feed=ClampFeed(clamp,point,inward);
                    var path=new Path { Body=this, ClampPort=true, Feed=feed };
                    path.Faces.Add(seat);
                    if (feed!=null) path.Faces.Add(feed);
                    path.Ends.Add(new Mouth { Path=path, Face=seat, Local=local, Point=point, Inward=inward, Flat=true });
                    yield return path;
                }
            }
        }

        List<Path> Paths(Func<bool> cancel)
        {
            var seen = new HashSet<Surface>();
            var list = new List<Path>();
            // Consider unpainted continuations, but only report networks
            // reachable from a recognized passage in the selected components.
            foreach (var seed in adjacent.Keys.Where(f => f.Kind == Surface.Cylinder)
                .OrderByDescending(f => f.Circuit != "").ThenBy(f => f.Id))
            {
                if (Boundary(seed) || relief.Contains(seed) || !seen.Add(seed)) continue;
                var path = new Path { Body = this, Painted = seed.Circuit != "" };
                path.Faces.Add(seed);
                for (int i=0; i<path.Faces.Count; ++i)
                {
                    if (cancel != null && cancel()) throw new OperationCanceledException();
                    var f = path.Faces[i];
                    List<Surface> ports;
                    if (chamberPorts.TryGetValue(f,out ports) && path.Chambers.Add(ports))
                        foreach (var port in ports)
                            if (seen.Add(port)) path.Faces.Add(port);
                    foreach (var other in adjacent[f])
                        if (!Boundary(other) && !relief.Contains(other) && seen.Add(other)) path.Faces.Add(other);
                    var planes = adjacent[f].Where(Boundary).ToList();
                    if (planes.Count == 0) continue;
                    if (f.Kind == Surface.Cylinder)
                    {
                        var ends = new List<Mouth>();
                        foreach (var plane in planes)
                        {
                            V p,a;
                            if (!EndPlane(plane,f,out p,out a) || ends.Any(e => (e.Local-p).Length <= Position)) continue;
                            ends.Add(new Mouth { Face=f, Path=path, Local=p, Point=placement.World(p),
                                Inward=placement.Rotate(a), Ring=FaceSeal(f), Flat=true });
                        }
                        if (ends.Count != 0) { path.Ends.AddRange(ends); continue; }
                    }
                    path.Ends.Add(new Mouth { Face=f, Path=path, Local=f.Point, Point=placement.World(f.Point) });
                }
                path.Cap = path.Ends.Count == 1 && path.Ends[0].Ring != null &&
                    path.Faces.Count == 2 && path.Faces.Any(s => s.Kind == Surface.Plane && s.Edges.Length == 1);
                list.Add(path);
            }
            return list;
        }

        // The planar range proves only a possible backing. Its trim may hide
        // a cutout. Never count this as a through connection or a verified cap.
        Surface PossibleBacking(Mouth m, Func<Surface,V,V,bool> hasFace)
        {
            V delta = m.Point-placement.Offset;
            double[] q = { delta.Dot(placement.X),delta.Dot(placement.Y),delta.Dot(placement.Z) };
            double[] a = { m.Inward.Dot(placement.X),m.Inward.Dot(placement.Y),m.Inward.Dot(placement.Z) };
            return adjacent.Keys.FirstOrDefault(f => f.Kind == Surface.Plane && Boundary(f) &&
                Enumerable.Range(0,3).All(i => Math.Abs(a[i]) >= Parallel ?
                    Math.Abs(q[i]-f.Low[i]) <= Position && f.High[i]-f.Low[i] < .00001 :
                    f.Low[i] <= q[i]-m.Face.Radius && f.High[i] >= q[i]+m.Face.Radius) &&
                a.Any(x => Math.Abs(x) >= Parallel) && hasFace != null &&
                hasFace(f,new V(q),new V(a)));
        }

        static void Join(List<Path> all, List<TraceEngine> bodies, Func<bool> cancel, Func<Surface,V,V,bool> hasFace)
        {
            if (bodies.Count == 1) return;
            var mouths = all.SelectMany(p => p.Ends).Where(m => m.Flat).OrderBy(m => m.Point.X).ToArray();
            for (int i=0; i<mouths.Length; ++i)
            {
                if (cancel != null && cancel()) throw new OperationCanceledException();
                var m = mouths[i];
                for (int j=i+1; j<mouths.Length; ++j)
                {
                    var n = mouths[j];
                    var d = n.Point-m.Point;
                    if (d.X > 1.01) break;
                    if (m.Path.Body == n.Path.Body || m.Inward.Dot(n.Inward) > -.98 ||
                        Math.Abs(d.Dot(m.Inward)) > .03 || d.Radial(m.Inward) > Math.Min(1,m.Face.Radius+n.Face.Radius)) continue;
                    m.Nearby.Add(n);
                    n.Nearby.Add(m);
                }
            }
            foreach (var m in mouths)
            {
                if (m.Nearby.Count == 1)
                {
                    var n = m.Nearby[0];
                    if (n.Nearby.Count == 1 && (m.Point-n.Point).Length <= Position &&
                        m.Inward.Dot(n.Inward) <= -Parallel) m.Peer = n;
                }
                if (m.Nearby.Count == 0 && m.Path.Painted && m.Ring != null)
                    m.Backing = bodies.Where(b => b != m.Path.Body).Select(b => b.PossibleBacking(m,hasFace)).FirstOrDefault(f => f != null);
            }
        }

        void Joint(Mouth m, HashSet<Mouth> handled, bool includeHardware, bool alternateInlet=false)
        {
            if (!handled.Add(m)) return;
            var other = m.Peer ?? m.SealMate;
            if (other != null) handled.Add(other);
            bool cap = other == null || m.Path.Cap || other.Path.Cap;
            var face = other == null ? m.Backing : other.Face;
            string target = face.Selection + "  /  " + face.Caption;
            string status = cap ? "Review" : "Matched";
            string reason = other == null ? "Possible dead end at a flat face. Confirm the port should be blocked." :
                cap ? "Dead end at a blind seal pocket. Confirm the port should be blocked." : "Opposing openings aligned.";
            if (m.SealMate!=null && !cap)
            {
                if (m.UnverifiedFeed) status="Review";
                reason=(m.UnverifiedFeed ? "Face-seal recess aligned. Verify the feed and opening sizes." :
                    "Face-seal port and feed aligned.")+(other.ExcludedPort ?
                    " Trace stops at the visible port of this BOM-excluded part." : " Trace stops at this unselected part.");
            }
            bool backedInlet=alternateInlet && other==null && m.Backing!=null && m.Ring!=null;
            // A matching ring proves neither flow nor design intent. Carry
            // the same local stop through both stages, except for the unused
            // inlet of a component with a confirmed external feed.
            bool blockedJoint=cap && !backedInlet;
            if (backedInlet)
            {
                // The installed tube explains the stop. A geometric backing
                // does not prove that the required closure is present.
                reason="Externally plumbed component. Unused inlet faces a solid backing.";
                if (!includeHardware) status="Matched";
            }
            if (!cap && other.Path.ClampPort)
            {
                if (other.Path.Feed==null)
                {
                    status="Review";
                    reason="Clamp opening aligned. Verify the missing or ambiguous internal feed.";
                }
                else reason="Clamp inlet and feed aligned.";
            }
            // Aligned mouths prove a geometric continuation, independent
            // of the seal design. Report actual stops on the circuit tab
            // during early design without asking for rings or seal recesses.
            if (!includeHardware)
            {
                var joint = Add(status,"Connection",m.Face,reason+" Geometry only.  /  "+target);
                joint.BlockedJoint = blockedJoint;
                joint.Focus = m.Local;
                joint.Against = face;
                return;
            }
            var seat = m.Ring != null ? m : other;
            if (other != null && m.Ring != null && other.Ring != null)
            {
                status = "Review";
                reason += " Opposing recesses. Verify the seal design.";
                seat = null;
            }
            else if (seat != null && seat.Ring == null)
            {
                status = "Review";
                reason += other!=null && other.Path.ClampPort ? " Verify the clamp seal separately." :
                    " No recognized seal recess. Verify how this joint seals.";
                seat = null;
            }
            var row = Add(status,cap ? "Block-off" : "Connection",m.Face,reason + "  /  " + target);
            row.BlockedJoint = blockedJoint;
            row.ClampSealReview = !cap && other.Path.ClampPort && other.Path.Feed!=null && seat==null;
            row.Focus = m.Local;
            row.Against = face;
            if (seat != null && assembly != null)
            {
                // The inventory and the selected solid are separate reads.
                // Match this exact occurrence and face so the reverse check
                // does not also report the same connected pocket as unfed.
                foreach (var part in assembly.Parts.Where(h => h.Family=="Transfer" && h.Name==seat.Face.Selection))
                    foreach (var gland in part.Bores.Where(b => b.Id==seat.Face.Id && Gland(b)))
                        inspectedGlands.Add(Tuple.Create(part,gland));
                var ring = Seal(m.Face,seat.Point,seat.Inward,seat.Ring,target);
                seat.SealMatched=ring.Status=="Matched";
                if (backedInlet && ring.Status=="Matched") row.Status="Matched";
                ring.Against = face;
                ring.Focus = m.Local;
            }
        }
    }
}
