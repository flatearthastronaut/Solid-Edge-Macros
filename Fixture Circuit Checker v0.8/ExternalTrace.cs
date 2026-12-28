using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        // Keep all original names for filtering. Distinct paint on drilled
        // passages is never folded together. With exactly one internal and
        // one external style, a finish-only difference warrants review.
        static string FinishBase(string name)
        {
            foreach (string suffix in new[] { " (dull)", " plastic" })
                if (name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
                    return name.Substring(0,name.Length-suffix.Length).TrimEnd();
            return name;
        }

        static string FinishNote(List<Path> paths,List<Surface> main)
        {
            var tubes=new HashSet<Surface>(paths.Where(p=>p.Tube).SelectMany(p=>p.Faces));
            var outer=main.Where(tubes.Contains).Select(s=>s.Circuit).Distinct().ToArray();
            var inner=main.Where(f=>!tubes.Contains(f)).Select(s=>s.Circuit).Distinct().ToArray();
            if (outer.Length!=1 || inner.Length!=1 || outer[0]==inner[0] ||
                !String.Equals(FinishBase(outer[0]),FinishBase(inner[0]),StringComparison.OrdinalIgnoreCase)) return null;
            return "Confirm circuit styles. Tube "+outer[0]+" meets passage "+inner[0]+".";
        }

        // A fitting is a connected set of inside walls. Do not flood the
        // outside of an imported part or combine disjoint holes in one file.
        // Split cylindrical faces, annular shoulders and bent passages all
        // occur in the same assembly. Native edge ownership joins each one.
        IEnumerable<Surface> FlowNeighbors(Surface bore)
        {
            foreach (var next in adjacent[bore])
            {
                if (next.Inside && next.Kind==Surface.Cylinder) yield return next;
                if (next.Kind!=Surface.Plane && next.Kind!=8 && next.Kind!=Surface.Cone) continue;
                // A bend may be split down its length into two half-tori.
                // The seam is not a third port. Follow only the inside
                // cylinders directly bounding this patch of the bend.
                var walls=adjacent[next].Where(f=>next.Kind!=8 || f.Kind!=8).ToList();
                if (walls.Any(f=>f.Kind!=Surface.Cylinder || !f.Inside)) continue;
                foreach (var wall in walls)
                    if (wall!=bore && (next.Kind==8 ? wall.Diameter(2*bore.Radius) : bore.Coaxial(wall))) yield return wall;
            }
        }

        // Exact axial limits for a cylindrical wall bounded by circular rims.
        // Work in the part frame before placement, so a rotated socket or
        // split cylindrical face still gives the correct center on its axis.
        static V Rim(Surface wall,bool high)
        {
            int i=Enumerable.Range(0,3).OrderByDescending(j=>Math.Abs(wall.Axis[j])).First();
            double a=wall.Axis[i], margin=wall.Radius*Math.Sqrt(Math.Max(0,1-a*a));
            double q=high ? wall.High[i]-margin : wall.Low[i]+margin;
            return wall.Point+wall.Normal*((q-wall.Origin[i])/a);
        }

        IEnumerable<Path> FittingPaths(List<Mouth> ends)
        {
            var seen=new HashSet<Surface>();
            var bores=adjacent.Keys.Where(s=>s.Kind==Surface.Cylinder && s.Inside);
            foreach (var seed in bores)
            {
                if (!seen.Add(seed)) continue;
                var path=new Path { Body=this, Fitting=true };
                path.Faces.Add(seed);
                for (int i=0;i<path.Faces.Count;++i)
                    foreach (var next in FlowNeighbors(path.Faces[i]))
                        if (seen.Add(next)) path.Faces.Add(next);
                // A single blind or through hole is insufficient evidence
                // for a tube adapter. Preserve the ordinary drilled path.
                if (path.Faces.Count<2 || path.Faces.Any(f=>f.Circuit!="")) continue;
                foreach (var bore in path.Faces)
                {
                    foreach (var rim in adjacent[bore].Where(s=>s.Kind==Surface.Plane || s.Kind==Surface.Cone))
                    {
                        if (rim.Edges.Length<2 || adjacent[rim].All(path.Faces.Contains)) continue;
                        V a=Rim(bore,false), b=Rim(bore,true);
                        V p=Math.Abs((rim.Mid-a).Dot(bore.Normal)) < Math.Abs((rim.Mid-b).Dot(bore.Normal)) ? a : b;
                        V axis=bore.Normal;
                        if ((bore.Mid-p).Dot(axis)<0) axis=axis*(-1);
                        V point=placement.World(p);
                        if (path.Ends.Any(e=>(e.Point-point).Length<.0001)) continue;
                        path.Ends.Add(new Mouth { Path=path,Face=bore,Point=point,Local=p,Inward=placement.Rotate(axis) });
                    }
                }
                if (path.Ends.Count>=2 && path.Ends.Any(s=>ends.Any(e=>Socket(e,s)))) yield return path;
            }
        }

        // Socket diameter may exceed tube OD by up to .010 in in these
        // simplified models. It is an identification limit, not a fit spec.
        static bool Socket(Mouth end,Mouth socket)
        {
            double clearance=socket.Face.Radius-end.TubeRadius;
            return clearance>=-.00005 && clearance<=.00505 &&
                end.Inward.Dot(socket.Inward)<=-Parallel && (end.Point-socket.Point).Length<=Position;
        }

        static void Match(Mouth a,Mouth b)
        {
            a.Nearby.Add(b);
            b.Nearby.Add(a);
        }

        // A unique mate is required in BOTH directions. Neither a matching
        // color nor a second-best geometric candidate may break a tie.
        static void Pair(IEnumerable<Mouth> mouths)
        {
            foreach (var m in mouths.Where(m=>m.Nearby.Count==1))
            {
                var n=m.Nearby[0];
                if (n.Nearby.Count==1) { n.Peer=m; m.Peer=n; }
            }
        }

        static bool Enters(Mouth stem,TraceEngine target,Surface bore)
        {
            if (bore.Kind!=Surface.Cylinder || !bore.Inside || bore.Radius<=stem.Face.Radius) return false;
            V axis=target.placement.Rotate(bore.Normal);
            V delta=stem.Point-target.placement.World(bore.Point);
            if (Math.Abs(axis.Dot(stem.Inward))<Parallel || delta.Radial(axis)>Position) return false;
            // The fitted tip must actually reach into the finite bore, not
            // another opening farther along the same center line.
            double a=(target.placement.World(Rim(bore,false))-stem.Point).Dot(axis);
            double b=(target.placement.World(Rim(bore,true))-stem.Point).Dot(axis);
            return Math.Min(a,b)<=Position && Math.Max(a,b)>=-Position;
        }

        static void ConnectExternal(List<Path> paths,List<TraceEngine> bodies,Dictionary<string,ScanLocation> locations,
            ExternalInventory external,Func<bool> cancel)
        {
            var root=bodies[0];
            foreach (var warning in external.Warnings)
                root.Add("Review","Connection",null,"External line inspection incomplete. "+warning).External=true;
            if (external.Tubes.Count==0)
            {
                root.Add("Review","Connection",null,"No supported visible external tubes found. Check visibility and routed solids.").External=true;
                return;
            }
            var ends=new List<Mouth>();
            foreach (var line in external.Tubes)
            {
                var owner=new TraceEngine(line.Faces,null) { selection=line.Name, placement=new Pose() };
                var path=new Path { Body=owner, Tube=true, Painted=true, Faces=line.Faces };
                foreach (var end in line.Ends)
                    path.Ends.Add(new Mouth { Path=path, Face=end.Face, Local=end.Point, Point=end.Point,
                        Inward=end.Inward, TubeRadius=end.Outside });
                ends.AddRange(path.Ends);
                paths.Add(path);
                bodies.Add(owner);
            }

            var sockets=new List<Mouth>();
            foreach (string name in external.Candidates)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                var part=bodies.FirstOrDefault(b=>b.selection==name);
                bool extra=part==null;
                if (extra)
                {
                    List<Surface> shapes;
                    if (!external.Extra.TryGetValue(name,out shapes)) continue;
                    part=new TraceEngine(shapes,null) { selection=name, placement=locations[name].Placement };
                }
                if (locations[name].Family=="Clamp" || Hardware.IsPlug(locations[name].Family)) continue;
                foreach (var fitting in part.FittingPaths(ends))
                {
                    if (extra) { bodies.Add(part); extra=false; }
                    paths.Add(fitting);
                    sockets.AddRange(fitting.Ends);
                }
            }
            foreach (var end in ends)
                foreach (var socket in sockets.Where(s=>Socket(end,s))) Match(end,socket);
            Pair(ends);

            // A side inlet on a purchased clamp is a delivery in its own
            // right. Never bridge it through the body to the opposite port.
            var sidePorts=new Dictionary<Surface,Mouth>();
            var clamps=bodies.Where(b=>locations[b.selection].Family=="Clamp").ToArray();
            var ports=paths.Where(p=>!p.Fitting && !p.Tube && !p.Cap && !p.ClampPort)
                .SelectMany(p=>p.Ends).Where(m=>m.Flat && m.Peer==null && m.Backing==null &&
                    m.Nearby.Count==0 && SaeLip(m.Face)).ToList();
            var stems=sockets.Where(s=>s.Nearby.Count==0).ToList();
            foreach (var stem in stems)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                foreach (var port in ports)
                {
                    if (port.Path.Body==stem.Path.Body || port.Inward.Dot(stem.Inward)>-Parallel ||
                        (stem.Point-port.Point).Dot(port.Inward)<=0) continue;
                    var size=SizeOfPort(port.Face);
                    if (port.Path.Faces.Any(f=>size.IsTap(f) && f.Coaxial(port.Face) &&
                        Enters(stem,port.Path.Body,f))) Match(stem,port);
                }
                foreach (var clamp in clamps)
                    foreach (var wall in clamp.adjacent.Keys.Where(s=>s.Circuit!="" && Enters(stem,clamp,s)))
                    {
                        Mouth port;
                        if (!sidePorts.TryGetValue(wall,out port))
                        {
                            var path=new Path { Body=clamp, Feed=wall, ClampPort=true, SidePort=true };
                            path.Faces.Add(wall);
                            port=new Mouth { Face=wall, Local=wall.Mid, Point=clamp.placement.World(wall.Mid),
                                Inward=stem.Inward*(-1), Path=path };
                            path.Ends.Add(port);
                            sidePorts.Add(wall,port);
                            paths.Add(path);
                        }
                        Match(stem,port);
                    }
            }
            Pair(stems);
        }

        static void ExternalJoint(Mouth m,HashSet<Mouth> handled,bool hardware)
        {
            if (!handled.Add(m)) return;
            if (m.Peer==null)
            {
                string detail=m.Nearby.Count>0 ? "Multiple possible mates. Check the tube, fitting and port axes." :
                    m.Path.Tube ? "External line end has no matching socket. Check the fitting, diameter and alignment." :
                    "Fitting opening has no confirmed connection. Check the tube or select the mating part.";
                var issue=m.Path.Body.Add("Review","Connection",m.Face,detail);
                issue.External=true;
                issue.Focus=m.Local;
                return;
            }
            handled.Add(m.Peer);
            var socket=m.Path.Fitting ? m : m.Peer;
            var other=socket.Peer;
            string why=other.Path.Tube ? "External tube end aligns with the socket." :
                other.Path.SidePort ? "Fitting reaches a clamp side inlet." : "Fitting reaches the drilled port.";
            var joint=other.Path.Body.Add("Matched","Connection",other.Face,why+" Geometry only.  /  "+socket.Face.Selection);
            joint.Against=socket.Face;
            joint.External=true;
            joint.Focus=other.Local;
            if (hardware && !other.Path.Tube)
            {
                var body=other.Path.Body;
                bool conflict=body.assembly!=null && body.assembly.Parts.Any(h=>h.Pose!=null && Hardware.IsPlug(h.Family) &&
                    (PlugShoulder(h)-other.Point).Radial(other.Inward)<=Position && (PlugShoulder(h)-other.Point).Length<=other.Face.Radius);
                var seat=body.Add(conflict?"Error":"Review","Fitting",other.Face,
                    (conflict ? "Plug and fitting occupy the same port. " : "Aligned fitting. Verify thread, seating and seal. ")+socket.Face.Selection);
                seat.Focus=other.Local;
                seat.External=true;
                seat.Against=socket.Face;
            }
        }
    }
}
