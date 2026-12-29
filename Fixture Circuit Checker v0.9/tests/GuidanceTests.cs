using System;
using System.Globalization;
using System.Linq;

namespace FixtureChecker
{
    // These tests operate only on detached scanner rows. A designer should
    // never have to interrogate Solid Edge again to expand a group.
    internal static class GuidanceTests
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static IntegrityFinding Check(string type,string detail="",string status="Review")
        {
            return new IntegrityFinding { Check=type, Detail=detail, Status=status, Circuit="Custom aqua" };
        }

        static void Gaps()
        {
            var small=new Finding { Status="Review", Gap=.06729371, Target=.25 };
            var large=new Finding { Status="Review", Gap=.194, Target=.25 };
            var touch=new Finding { Status="Contact", Gap=0, Target=.25 };
            var invalid=new Finding { Status="Unmeasured", Target=.25, Reason="Unavailable" };
            var groups=Advice.Groups(new IntegrityFinding[0],new[]{large,invalid,small,touch});
            Require(groups.Count==3 && groups.All(g=>g.Tab==0 && !g.Error) &&
                groups[0].Items.Single()==touch && groups[2].Items.Single()==invalid,
                "Separate contacts, below-target gaps and failed measurements.");
            var gaps=groups[1];
            Require(gaps.Hint.Contains(small.Gap.Value.ToString("0.000")+" in") &&
                !gaps.Hint.Contains(small.Gap.Value.ToString("0.0000")) &&
                gaps.Items.Cast<Finding>().First().Gap==.06729371,"Only the visible gap should round to three places.");
            var edge=new Finding {Status="Review",Gap=.24999,Other="Other"};
            Require(new ClearanceResults(new Targets(),new System.Collections.Generic.List<Finding>{edge}).Configured().Count==1 &&
                edge.Gap.Value.ToString(Advice.GapFormat)==.25.ToString("0.000"),"Rounding changed the clearance comparison.");
            Require(gaps.Items.SequenceEqual(new object[]{small,large}) &&
                gaps.Title.Contains(.25.ToString("0.000",CultureInfo.CurrentCulture)),
                "The selected limit and the smallest gap should guide a group.");
            small.First=new Surface {Id=5,Selection="Plate:1"};
            small.Second=new Surface {Id=8,Selection="Plate:1"};
            var adjusted=small.AtTarget(.12);
            var repeated=small.AtTarget(.12);
            repeated.First=new Surface {Id=5,Selection="Plate:2"};
            repeated.Second=new Surface {Id=8,Selection="Plate:2"};
            Require(CheckerWindow.SameFinding(small,adjusted) && !CheckerWindow.SameFinding(small,repeated),
                "Changing limits must keep the inspected pair on its own part occurrence.");
            var changed=Advice.Groups(new IntegrityFinding[0],new[]{large,adjusted}).Single();
            Require(changed.Items.First()==adjusted && small.Target==.25 &&
                !changed.Title.Contains(.12.ToString("0.000",CultureInfo.CurrentCulture)) &&
                !changed.Title.Contains(.25.ToString("0.000",CultureInfo.CurrentCulture)),
                "Mixed limits must not be labeled with a single target or overwrite prior settings.");
        }

        static void Routing()
        {
            var dead=Check("Trace","Dead end.","Error");
            dead.DeadEnd=true;
            var mate=Check("Transfer","Exposed face-seal port.","Error");
            mate.MissingMate=true;
            var port=dead.First=mate.First=new Surface { Selection="plate:1", Id=42 };
            Require(!CheckerWindow.SameFinding(dead,mate),"Distinct checks sharing a face are different findings.");
            var matched=Check("O-ring","Ring aligned.","Matched");
            matched.First=port;
            var unknown=Check("New check","Unfamiliar geometry.");
            var uncolored=Check("Component","No recognized passage colors in this selection.");
            var joint=Check("Connection","Blind pocket.");
            var backed=Check("Block-off","Flat face.");
            joint.BlockedJoint=backed.BlockedJoint=true;
            var circuits=new[] {dead,unknown,uncolored,joint,backed,Check("Connection"),Check("Color"),Check("Port"),Check("Fitting"),
                Check("Open end"),Check("Hydraulic inlet"),Check("Air inlet"),Check("Breakout")};
            var hardware=new[] {mate,Check("O-ring"),Check("SAE #10 plug"),Check("Koenig 12 mm plug"),
                Check("Block-off"),Check("Unfed recess"),Check("Air outlet"),Check("Banjo feed"),
                Check("Component","Solid Edge reports an invalid plug body.")};
            Require(circuits.All(r=>Advice.TabFor(r)==0) && hardware.All(r=>Advice.TabFor(r)==1),
                "An early circuit or hardware finding appeared under the wrong tab.");
            var all=circuits.Concat(hardware).ToArray();
            var passed=new[]{matched,Check("Trace","","Traced"),Check("Connection","","Matched")};
            var groups=Advice.Groups(all.Concat(passed),new Finding[0]);
            var shown=groups.SelectMany(g=>g.Items).ToList();
            var stops=groups.Single(g=>g.Items.Contains(joint));
            Require(stops.Tab==0 && !stops.Error && stops.Icon=="stop" &&
                stops.Title=="2 possible dead ends at joints" && stops.Items.SequenceEqual(new object[]{joint,backed}),
                "Keep local stops together and distinct from whole-path errors and ordinary joint reviews.");
            Require(shown.Count==all.Length && all.All(r=>shown.Count(x=>x==r)==1),
                "Each issue must survive exactly once. Passed rows must stay out of the findings.");
            Require(groups.All(g=>!String.IsNullOrEmpty(g.Title) && !String.IsNullOrEmpty(g.Icon) &&
                !String.IsNullOrEmpty(g.Action) && !String.IsNullOrEmpty(g.Hint)),
                "An unknown type lost its fallback guidance.");
            var fallback=groups.Single(g=>g.Items.Contains(unknown));
            Require(fallback.Hint.Contains("Expand") && fallback.Action.Contains("Hover") &&
                groups.All(g=>(g.Title+g.Hint+g.Action).IndexOf("Detailed View",StringComparison.OrdinalIgnoreCase)<0),
                "Guide users to the expandable rows and tooltips without sending them to a removed view.");
            Require(groups.First(g=>g.Tab==0).Items.Single()==dead &&
                groups.First(g=>g.Tab==1).Items.Single()==mate &&
                groups.Any(g=>g.Icon=="review" && g.Items.Contains(unknown)),
                "Keep two different problems on the same face distinct and prioritize the fixes.");
            Require(!Advice.Groups(passed,new Finding[0]).Any(),"A clean scan should have no Basic View warnings.");
        }

        static void Reasons()
        {
            var link=Check("O-ring","Missing O-ring file.  Spacer :1","Error");
            var absent=Check("O-ring","Missing O-ring.  Locator :2","Error");
            var misfit=Check("O-ring","Incorrect or unrecognized O-ring.","Error");
            var plug=Check("SAE #8 plug","missing file link.  SAE PLUG-8.par:1","Error");
            var coupler=Check("Air inlet","Coupler has a missing file link.  jna010-w.par:1","Error");
            var review=Check("O-ring","Open the assembly to verify hardware at this opening.");
            var groups=Advice.Groups(new[]{review,link,absent,misfit,plug,coupler},new Finding[0]);
            Require(groups.Count==6 && groups.Select(g=>g.Key).Distinct().Count()==groups.Count &&
                groups.Single(g=>g.Items.Contains(review)).Error==false,
                "Keep broken links, missing or misplaced hardware and advisory messages distinct.");
            foreach (var r in new[]{link,plug,coupler})
                Require(groups.Single(g=>g.Items.Contains(r)).Title.Contains("link"),
                    "A broken file link is not evidence that a physical component is missing.");
            var mixed=Check("Trace","Different passage colors meet.","Error");
            mixed.Circuit="Custom aqua + Slate";
            var color=Check("Color");
            var path=Check("Trace","Verify inconsistent face colors. 2 parts, 3 joints.");
            var colors=Advice.Groups(new[]{path,color,mixed},new Finding[0]);
            Require(colors.Count==2 && colors[0].Icon=="cross" && colors[1].Icon=="color" &&
                colors[1].Items.Length==2,"Keep color warnings separate from a cross-feed error.");
        }

        static void AlignedPorts()
        {
            var red=Check("Connection","Mating port on a purchased component.");
            var green=Check("Connection","Mating port on a second component.");
            red.AlignedPort=green.AlignedPort=true;
            red.First=new Surface {Selection="plate:1",Id=10};
            green.First=new Surface {Selection="plate:1",Id=20};
            red.Circuit="Red";
            green.Circuit="Green";
            var warning=Check("Component","Invalid solid on the mating component.");
            var joint=Check("Connection","Port aligned. Check the joint.");
            var groups=Advice.Groups(new[]{red,green,warning,joint,Check("Open end")},new Finding[0]);
            var ports=groups.Single(g=>g.Key=="alignedPort.review");
            Require(groups.Count==4 && ports.Tab==0 && !ports.Error && ports.Icon=="transfer" &&
                ports.Title.StartsWith("2 ports aligned") && ports.Title.Contains("Flow and sealing unverified") &&
                ports.Items.SequenceEqual(new object[]{red,green}) &&
                groups.Single(g=>g.Key=="component.review").Items.Single()==warning &&
                groups.Single(g=>g.Key=="connection.review").Items.Single()==joint,
                "Keep aligned ports on the circuit tab, separate from invalid solids, other joints and open ends.");
            Require(Advice.Groups(new[]{red},new Finding[0]).Single().Title.StartsWith("1 port aligned"),
                "A single aligned port needs singular wording.");
        }

        static void FittingThreads()
        {
            var mismatch=Check("Thread mismatch","Thread mismatch. Port and fitting pitches differ.","Error");
            var unknown=Check("Fitting","Thread unverified. No thread on fitting.");
            var conflict=Check("Fitting","Plug and fitting occupy the same port.","Error");
            var first=Check("Fitting","Threads match 7/16-20 UNF RH.","Matched");
            var second=Check("Fitting","Threads match M12x1.5 RH.","Matched");
            var joint=Check("Connection","Fitting reaches the drilled port.","Matched");
            var rows=new[] {unknown,first,second,mismatch,conflict,joint};
            foreach (var row in rows) row.External=true;
            // The same assembly can also have an ordinary fitting with a
            // placement error. Keep it on the circuit tab and out of this set.
            var placement=Check("Fitting","Fitting is tilted or reversed.","Error");
            var all=Advice.Groups(rows.Concat(new[]{placement}),new Finding[0]);
            var hardware=all.Where(g=>g.Tab==1).ToList();
            Require(hardware.Count==3 && hardware.Take(2).All(g=>g.Error) &&
                hardware.Skip(2).All(g=>!g.Error) && all.Single(g=>g.Tab==0).Items.Single()==placement,
                "Separate external fitting reviews and fixes from ordinary fitting placement.");
            Require(hardware.Single(g=>g.Icon=="threadMismatch").Items.Single()==mismatch &&
                hardware.Single(g=>g.Icon=="threadUnknown").Items.Single()==unknown &&
                hardware.Single(g=>g.Title.Contains("plug and a fitting")).Items.Single()==conflict,
                "Thread mismatch, uncertain evidence and a competing plug require different actions.");
            Require(!Advice.Groups(new[]{first,second,joint},new Finding[0]).Any(),
                "A scan containing only matched fittings and joints must show no issues.");
        }

        static void PistonSeals()
        {
            var chamber=Check("Piston chamber");
            var absent=Check("Piston O-ring","No seal detected.","Error");
            var uncertain=Check("Piston O-ring");
            var matched=Check("Piston O-ring","","Matched");
            var separated=Check("Piston chamber","","Matched");
            // Both circuit names can appear on a separator. Their presence
            // on a seal finding does not imply a cross-feed trace.
            var rows=new[]{chamber,absent,uncertain,matched,separated};
            foreach (var row in rows) row.Circuit="Green + Red";
            var groups=Advice.Groups(rows,new Finding[0]);
            Require(groups.Count==3 && Advice.TabFor(matched)==1 && Advice.TabFor(separated)==0 &&
                groups[0].Tab==0 && groups[0].Items.Single()==chamber && groups[0].Icon=="pistonReview" &&
                groups[1].Tab==1 && groups[1].Items.Single()==absent && groups[1].Error &&
                groups[1].Title.Contains("missing piston O-ring") && groups[1].Icon=="pistonMissing" &&
                groups[2].Tab==1 && groups[2].Items.Single()==uncertain && !groups[2].Error,
                "Route chamber reviews separately from missing and uncertain seals. Keep matches out of the findings.");
        }

        public static void Run()
        {
            Gaps();
            Routing();
            Reasons();
            AlignedPorts();
            FittingThreads();
            PistonSeals();
            Console.WriteLine("PASS Basic View grouping, tab routing, mixed targets, link guidance and row identity.");
        }
    }
}
