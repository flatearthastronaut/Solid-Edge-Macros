using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        // These links are local to the current trace. Never edit the native
        // adjacency graph used for coloring, port recognition or clearance.
        readonly Dictionary<Surface, List<Surface>> chamberPorts=new Dictionary<Surface,List<Surface>>();

        static void IdentifyChambers(List<TraceEngine> selected, Inventory inventory, bool seals, Func<bool> cancel)
        {
            var candidates=selected.Where(b=>b.adjacent.Keys.Any(s=>s.Circuit!=""))
                .SelectMany(b=>b.Chambers(cancel).Select(c=>new { Body=b, Chamber=c })).ToList();
            var equipment=new List<TraceEngine>(selected);
            if (seals)
                foreach (var part in inventory.SupportParts.Where(p=>p.Count>0))
                {
                    string name=part[0].Selection;
                    equipment.Add(new TraceEngine(part,null) {
                        selection=name, placement=inventory.SupportLocations[name].Placement });
                }
            foreach (var body in selected.Where(b=>b.adjacent.Keys.Any(f=>f.Circuit!="")))
                body.IdentifyPlungers(equipment,cancel);
            if (candidates.Count==0) return;
            var grooves=new List<Groove>();
            var rings=new List<PistonRing>();
            foreach (var b in equipment)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                grooves.AddRange(b.Grooves());
                var ring=b.RingGeometry();
                if (ring!=null) rings.Add(ring);
            }

            // A stepped drilling may also be an ordinary counterbore. Only
            // consider this extension if the running diameter actually
            // contains a groove on a separate piston in this occurrence.
            candidates.RemoveAll(e=>e.Chamber.Stepped && !grooves.Any(g=>e.Body.Encloses(g,e.Chamber.Wall)));
            var used=new HashSet<Groove>();
            foreach (var entry in candidates)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                var body=entry.Body;
                var chamber=entry.Chamber;
                var wall=chamber.Wall;
                var matches=grooves.Where(g=>body.Encloses(g,wall)).ToList();
                if (matches.Count==0)
                {
                    // Large opposing feeds alone cannot prove a piston was
                    // intended. A plain cross-drill still gets its normal
                    // cross-feed error. Never divide an empty bore by color.
                    if (chamber.Skin.Count>1 && chamber.Ports.All(f=>f.Radius<wall.Radius/3) &&
                        ColorLabel(chamber.Ports).Contains(" + "))
                        body.ChamberRow(chamber,null,false,"No matching piston found. Verify the piston and select its assembly before treating these feeds as separate.");
                    continue;
                }
                if (matches.Count!=1 || candidates.Any(e=>e!=entry && e.Body==body &&
                    e.Chamber.Ports.Intersect(chamber.Ports).Any()))
                {
                    body.ChamberRow(chamber,null,false,"Ambiguous piston or overlapping chamber openings. Check the bore and groove positions.");
                    continue;
                }
                var middle=matches[0];
                var piston=middle.Owner;
                var axis=body.placement.Rotate(wall.Normal);
                var sides=new[] { new List<Surface>(), new List<Surface>() };
                foreach (var port in chamber.Ports)
                {
                    // Use the entire axial extent, not just the center. An
                    // angled feed crossing the ring band is never split.
                    double offset=(body.placement.World(port.Mid)-middle.Center).Dot(axis);
                    if (Math.Abs(offset)<=.5*(middle.Width+SpanAlong(port,wall.Normal))+Position) continue;
                    sides[offset>0 ? 1 : 0].Add(port);
                }
                bool isolated=!seals || body.CheckPistonSeal(middle,wall,rings,"Separating", "Assembly");
                used.Add(middle);

                // A smaller coaxial OD groove on the same piston can run
                // against a separate end cap. Verify each end independently.
                if (seals)
                    foreach (var end in grooves.Where(g=>g.Owner==piston && g!=middle && g.Land<middle.Land &&
                        g.Floor.Coaxial(middle.Floor) && !used.Contains(g)))
                    {
                        var bores=equipment.SelectMany(b=>b.adjacent.Keys.Where(f=>b.Encloses(end,f))).ToList();
                        int side=(end.Center-middle.Center).Dot(axis)>0 ? 1 : 0;
                        string color=ColorLabel(sides[side]);
                        if (bores.Count==1)
                            body.CheckPistonSeal(end,bores[0],rings,"End",color);
                        else
                            body.SealRow(end,null,"Review","End",color,
                                "Check the mating body or end cap. A unique enclosing bore could not be confirmed.");
                        used.Add(end);
                    }

                if (body.UnknownBreakout(chamber))
                {
                    body.ChamberRow(chamber,middle,false,"An additional opening reaches the chamber. Check the drilled path before treating the circuits as separate.");
                    continue;
                }
                if (sides[0].Count+sides[1].Count!=chamber.Ports.Count)
                {
                    body.ChamberRow(chamber,middle,false,"A feed reaches the seal band. Check the piston position and port edges.");
                    continue;
                }
                // Stop at the chamber instead of traversing the whole turned
                // profile into the dry shaft, cap and puller. Preserve any
                // alternate drilled bypasses. An unconfirmed seal deliberately
                // leaves both groups connected in a full check.
                body.relief.UnionWith(chamber.Skin);
                if (!isolated) body.LinkChamber(chamber.Ports);
                else foreach (var side in sides) body.LinkChamber(side);
                bool opposed=sides.All(group=>group.Count>0);
                body.ChamberRow(chamber,middle,isolated && opposed,
                    !isolated ? "Separation unverified. Check the piston O-ring before accepting these circuits." :
                    !opposed ? "The feeds enter the same chamber. Check the port locations." :
                    seals ? "Feeds enter opposite sides of the modeled piston seal. Check the full stroke separately." :
                    "Feeds enter opposite sides of the piston groove. Intended paths only. Seals not checked.");
            }
        }

        void LinkChamber(List<Surface> group)
        {
            foreach (var port in group) chamberPorts.Add(port,group);
        }

        void ChamberRow(Chamber c,Groove seat,bool matched,string detail)
        {
            var row=Add(matched ? "Matched" : "Review","Piston chamber",c.Wall,detail);
            row.Circuit="Assembly";
            row.Against=seat==null ? c.Ports[0] : seat.Floor;
            row.Focus=c.Wall.Mid;
            if (!matched) return;

            // Exempt only direct edges from colored feeds to this turned
            // profile, including a taper or corner radius at the entrance.
            // An unclassified breakout or a drill-to-drill bypass is still
            // a candidate even when it touches the same physical bore.
            row.ChamberOpenings=c.Ports.Where(p=>p.Circuit!="")
                .SelectMany(p=>adjacent[p].Where(c.Skin.Contains)
                    .Select(w=>Scan.FacePair(p.Id,w.Id))).ToArray();
        }

        bool CheckPistonSeal(Groove seat,Surface wall,List<PistonRing> rings,string role,string color)
        {
            var near=rings.Where(r=>r.Near(seat,wall)).ToList();
            if (near.Count==0)
            {
                SealRow(seat,wall,"Error",role,color,"Missing piston O-ring. Check for a hidden or omitted seal at this groove.");
                return false;
            }
            if (near.Count!=1 || !near[0].Fits(seat,wall))
            {
                SealRow(seat,wall,"Review",role,color,
                    "Confirm one ring fits between the groove shoulders and matches the groove diameter and bore.");
                return false;
            }
            var match=SealRow(seat,near[0].Face,"Matched",role,color,"Ring profile and position match the groove and bore.");
            // Keep the enclosing part filter useful even when the two
            // highlighted faces belong to the piston and the ring itself.
            match.Members=new[] { seat.Floor, wall };
            return true;
        }

        IntegrityFinding SealRow(Groove seat,Surface other,string status,string role,string color,string detail)
        {
            var row=Add(status,"Piston O-ring",seat.Floor,String.Format(
                "{0} seal at {1:0.000} in groove diameter. {2}",role,2*seat.Floor.Radius,detail));
            row.Against=other;
            row.Focus=seat.Floor.Mid;
            row.Circuit=String.IsNullOrEmpty(color) ? "Assembly" : color;
            return row;
        }
    }
}
