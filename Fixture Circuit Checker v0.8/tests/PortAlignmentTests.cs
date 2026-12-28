using System;
using System.Linq;
using System.Collections.Generic;

namespace FixtureChecker
{
    internal static class PortAlignmentTests
    {
        static void Require(bool ok,string text)
        {
            if (!ok) throw new Exception(text);
        }

        static Surface Face(int kind,int id,double radius,double low,double high,params int[] edges)
        {
            return new Surface { Kind=kind, Id=id, Feature="Imported", Edges=edges, Inside=true,
                Axis=new double[] {0,0,1}, Origin=new double[] {0,0,2}, Radius=radius,
                Low=new[] {-radius,-radius,low}, High=new[] {radius,radius,high} };
        }

        // Deliberately unrelated names and sizes. The supplier stores the
        // ring in the body, tangent to the recess without a shared edge.
        static List<Surface> Profile()
        {
            var ring=Face(8,90,.275,-.012,.078,101,102);
            ring.RingInsideRadius=.185;
            ring.Origin[2]=.033;
            return new List<Surface> { Face(Surface.Plane,12,1,0,0,1,2,3,4),
                Face(Surface.Cylinder,23,.275,0,.078,1,5),ring };
        }

        static List<PortRecess> Read(List<Surface> faces,double shift=0,string name="Catalog part:1")
        {
            var location=new ScanLocation { Selection=name,Placement=new Pose { Offset=new V(4,2+shift,1),
                X=new V(0,1,0), Y=new V(0,0,1), Z=new V(1,0,0) }};
            return TraceEngine.PortRecesses(faces,location).ToList();
        }

        static List<IntegrityFinding> Trace(List<PortRecess> candidates,bool full=true,bool validPeer=false)
        {
            var deck=Face(Surface.Plane,12,1,0,0,10,11,12);
            var feed=Face(Surface.Cylinder,23,.073,-.4,0,10,14);
            feed.Color="Pink";
            deck.Selection=feed.Selection="Fixture";
            var parts=new Dictionary<string,List<Surface>> {{"Fixture",new List<Surface> {deck,feed}}};
            var pose=new Pose {Offset=new V(4,2,1), X=new V(0,1,0), Y=new V(0,0,1), Z=new V(1,0,0)};
            var locations=new Dictionary<string,ScanLocation> {
                {"Fixture",new ScanLocation {Selection="Fixture",Placement=pose}} };
            if (validPeer)
            {
                var inlet=Face(Surface.Cylinder,21,.085,0,.6,10,15);
                inlet.Selection="Valid mate";
                parts.Add(inlet.Selection,new List<Surface> { deck.ForOccurrence(inlet.Selection),inlet });
                locations.Add(inlet.Selection,new ScanLocation {Selection=inlet.Selection,Placement=pose});
            }
            return TraceEngine.CheckAssembly(parts,locations,full?new Inventory():null,null,null,
                includeHardware:full,recesses:candidates);
        }

        static void Unresolved(List<PortRecess> candidates)
        {
            var rows=Trace(candidates);
            Require(!rows.Any(r=>r.AlignedPort) && rows.Any(r=>r.Check=="Open end"),
                "Unverified, ambiguous or offset recess was accepted.");
        }

        public static void Run()
        {
            var ports=Read(Profile());
            Require(ports.Count==1 && (ports[0].Point-new V(4,2,1)).Length<1e-9,"Incorrect installed port center.");
            foreach(bool full in new[] {true,false})
            {
                var rows=Trace(ports,full);
                var item=rows.Single(r=>r.AlignedPort);
                var path=rows.Single(r=>r.Check=="Trace");
                Require(item.Check=="Connection" && item.Status=="Review" && item.First.Selection=="Fixture" &&
                    item.Against==null && item.Focus.Length<1e-9 && item.Detail.Contains("Catalog part:1") &&
                    !rows.Any(r=>r.Check=="Open end" || r.Check=="O-ring" || r.Status=="Matched"),
                    "Port alignment must remain a plate-only review.");
                Require(!path.DeadEnd && path.Status=="Review" && path.Members.All(s=>s.Selection=="Fixture") &&
                    path.Detail.Contains("0 joints") && path.Detail.Contains("0 "+(full?"external ports":"possible flow openings")),
                    "A provisional port became a confirmed joint or delivery.");
            }
            Require(Trace(ports,true,true).Any(r=>r.Check=="Connection" && !r.AlignedPort && r.Against!=null),
                "Fallback must yield to valid opposing geometry.");
            Require(Trace(Read(Profile(),.0019)).Any(r=>r.AlignedPort),"Lost the standard joint tolerance.");
            Unresolved(Read(Profile(),.0021));
            Unresolved(ports.Concat(Read(Profile(),0,"Catalog part:2")).ToList());
            var reverse=Read(Profile());
            reverse[0].Inward*= -1;
            Unresolved(reverse);
            foreach (Action<List<Surface>> change in new Action<List<Surface>>[] {
                s=>s.RemoveAt(2), s=>s[1].Inside=false, s=>s[1].Edges=new[] {6,7},
                s=>s[2].Origin[0]=.01, s=>s[2].RingInsideRadius=.065, s=>s[2].Low[2]=.01,
                s=>s[2].Axis=new double[]{0,1,0}, s=>s[2].High[0]=.15, s=>s.Add(s[2]) })
            {
                var profile=Profile();
                change(profile);
                Unresolved(Read(profile));
            }
            Console.WriteLine("PASS rotated port reviews, geometric rejects, competing mates, alignment tolerance and valid joint priority.");
        }
    }
}
