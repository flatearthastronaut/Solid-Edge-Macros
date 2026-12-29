using System;
using System.Linq;

namespace FixtureChecker
{
    // Opt-in regression for the original 17729 assembly. Face IDs are fixture
    // assertions only. The checker must infer these paths from the model.
    internal static class Network17729Tests
    {
        const string Plate = "mounting plate 17729.par:1";
        const string Spacer = "clamp spacer [64-0414-01] 17729.par:";
        const string Locator = "block, Y locator17729.par:1";
        static readonly string[] Supports = { Spacer+"1", Spacer+"2", Locator };
        // Each clamp is paired with the support at the same index. The two
        // instances of the same spacer have identical local face IDs.
        static readonly string[] Clamps = {
            "14-6209-01-R.par:1", "14-6209-01-L.par:3", "14-6209-01-R (60deg swing).par:1"
        };

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static bool MountingHole(Surface face)
        {
            if (face == null) return false;
            if (face.Selection == Plate)
                return face.Feature=="thrds, SW CL" || face.Feature=="thrds, mtng block";
            if (face.Selection == Locator) return face.Feature=="Hole_3" || face.Feature=="Hole_8";
            if (Supports.Contains(face.Selection)) return face.Feature=="drilled holes";
            return Clamps.Contains(face.Selection) && new[] {560,784,947,2103,2325,2399}.Contains(face.Id);
        }

        static bool At(Surface face, string name, int id)
        {
            return face!=null && face.Selection==name && face.Id==id;
        }

        static bool Joins(IntegrityFinding row, string a, int x, string b, int y)
        {
            return (At(row.First,a,x) && At(row.Against,b,y)) || (At(row.Against,a,x) && At(row.First,b,y));
        }

        static void CheckFeed(CombinedScan scan, int i, string color, int plateId, int gland, int drill,
            int lip, int inlet)
        {
            string support=Supports[i], clamp=Clamps[i], label=color+" through "+support;
            var rows=scan.Integrity.Where(r=>r.Circuit==color).ToList();
            Require(rows.Count(r=>r.Check=="Connection" && r.Status=="Matched" &&
                Joins(r,Plate,plateId,support,gland))==1,"Expected one plate feed for "+label);
            Require(rows.Count(r=>r.Check=="Connection" && (r.Status=="Matched" ||
                (scan.HardwareChecked && r.Status=="Review")) && Joins(r,support,drill,clamp,lip))==1,
                "Expected one clamp connection for "+label);
            // Two local matches are insufficient if they belong to disconnected
            // traces. Follow the same circuit all the way into the clamp port.
            Require(rows.Count(r=>r.Check=="Trace" && r.Members.Any(f=>At(f,Plate,plateId)) &&
                r.Members.Any(f=>At(f,support,gland)) && r.Members.Any(f=>At(f,support,drill)) &&
                r.Members.Any(f=>At(f,clamp,lip)) && r.Members.Any(f=>At(f,clamp,inlet)))==1,
                "Incomplete trace for "+label);
            if (scan.HardwareChecked)
                Require(rows.Count(r=>r.Check=="O-ring" && Joins(r,Plate,plateId,support,gland))==1,
                    "Expected one seal check for "+label);
        }

        static void CheckResults(CombinedScan scan)
        {
            var rows=scan.Integrity;
            Require(scan.ClampPorts.SetEquals(Clamps) && scan.Circuits.SetEquals(new[] {"Blue","Green","Red","Violet"}),
                "Clamp finishes must not introduce additional circuit colors.");
            Require(rows.Count(r=>r.Check=="Connection")==12,"Expected six feeds and six clamp joints.");
            Require(!rows.Any(r=>r.Check=="Unfed recess" && r.Mate!=null && Supports.Contains(r.Mate.Name)),
                "A connected spacer or locator gland was reported as unfed.");
            Require(!rows.Any(r=>MountingHole(r.First) || MountingHole(r.Against) ||
                (r.Members!=null && r.Members.Any(MountingHole))),"An SHCS hole entered a circuit or warning.");
            CheckFeed(scan,0,"Green",5740,1611,1553,2177,4013);
            CheckFeed(scan,1,"Green",5797,1611,1553,2177,4013);
            CheckFeed(scan,2,"Green",5854,1868,1881,2177,4013);
            CheckFeed(scan,0,"Red",5911,1724,1666,2251,4087);
            CheckFeed(scan,1,"Red",5968,1724,1666,2251,4087);
            CheckFeed(scan,2,"Red",6025,1958,1971,2251,4087);

            // The default results on these supports are real feed-to-center
            // clearances. Removing all spacer or locator checks hides them.
            var defaults=scan.At(new Targets()).Configured();
            foreach (string part in Supports)
            {
                var local=defaults.Where(g=>g.First.Selection==part).ToArray();
                int center=part==Locator ? 1810 : 1021;
                double gap=part==Locator ? .163492 : .240492;
                Require(local.Length==2 && local.All(g=>g.Second.Id==center && g.Gap.HasValue &&
                    Math.Abs(g.Gap.Value-gap)<.00001),"Unexpected support gaps on "+part);
            }
            Console.WriteLine("17729 at .250 in: {0} gap rows, {1} traces, {2} uncolored drills, {3} O-ring errors.",
                defaults.Count,rows.Count(r=>r.Check=="Trace"),scan.AllowedUncoloredDrills ?? 0,
                rows.Count(r=>r.Check=="O-ring" && r.Status=="Error"));

            // Exercise both cached policies through the entire slider range.
            // A real passage may still run too close to an ordinary screw hole.
            foreach (bool exclude in new[] {true,false})
            {
                var gaps=scan.At(new Targets(),exclude).Below(500);
                Require(gaps.Any(g=>g.First.Selection==Plate),"No mounting plate clearances were measured.");
                Require(!gaps.Any(g=>Clamps.Contains(g.First.Selection) || Clamps.Contains(g.Second.Selection)),
                    "Purchased clamp geometry entered the clearance scan.");
                Require(!gaps.Any(g=>g.FirstFaces.Any(MountingHole) ||
                    (g.Other!="Other" && g.SecondFaces.Any(MountingHole))),"An SHCS hole became a passage.");
            }
        }

        public static void Run()
        {
            var selected=SolidEdgeSource.Discover(()=>false,null)
                .Where(p=>p.Available && p.Visible && (p.ClampPorts || p.Colors.Length>0)).ToArray();
            var names=selected.Select(p=>p.Name).ToArray();
            Require(names.Length==7 && names.Contains(Plate) && Supports.All(s=>names.Contains(s)) &&
                Clamps.All(c=>names.Contains(c)),"Activate 17729 with the plate, two spacers, Y locator and three clamps visible.");
            Require(selected.Where(p=>Clamps.Contains(p.Name)).All(p=>p.ClampPorts && p.Colors.Length==0),
                "Purchased clamps should contribute ports only.");
            foreach (bool hardware in new[] {false,true})
            {
                var scan=CombinedScan.Read(names,new Targets(),()=>false,null,false,error=>{
                    // The plate has its own unpainted Hole_65 drills. Permit
                    // these without masking a new warning in the clamp stack.
                    Require(error.Missing.Length==2 && error.Missing.All(f=>f.Selection==Plate && f.Feature=="Hole_65"),
                        "Unexpected uncolored passages: "+String.Join(", ",error.Missing.Select(f=>f.Selection+" "+f.Caption)));
                    return true;
                },hardware);
                Require(scan.Assembly && scan.HardwareChecked==hardware,"Unexpected 17729 scan scope.");
                CheckResults(scan);
                Console.WriteLine("PASS 17729 {0} with six plate feeds, six clamp joints and no SHCS passages.",
                    hardware ? "full check" : "circuits only");
            }
        }
    }
}
