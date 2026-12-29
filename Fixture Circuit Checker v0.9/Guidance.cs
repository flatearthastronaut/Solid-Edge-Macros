using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FixtureChecker
{
    // Keep the actual scan rows so expanding a group or changing a limit
    // preserves the selected occurrence and face without rereading the model.
    internal sealed class Advice
    {
        // Display only. Filter and sort on the full measured double.
        internal const string GapFormat="0.000";
        public int Tab;
        public string Key, Title, Hint, Action, Icon;
        public bool Error;
        public object[] Items;

        // A stop between selected parts belongs on the circuit tab at both
        // stages. Missing mates and seal failures have separate hardware rows.
        public static int TabFor(IntegrityFinding row)
        {
            if (row.BlockedJoint) return 0;
            if (row.MissingMate || row.ClampSealReview || IsPlug(row) || InvalidPlug(row)) return 1;
            if (row.Check=="Fitting" && row.External) return 1;
            switch (row.Check)
            {
                case "Thread mismatch":
                case "O-ring": case "Piston O-ring": case "Transfer": case "Block-off":
                case "Unfed recess": case "Banjo feed": case "Air outlet":
                    return 1;
                default:
                    return 0;
            }
        }

        // The engine's original rows use one check name for multiple failure
        // reasons. A known leading diagnostic can refine the advice. Never
        // classify a file or feature by a word in its occurrence name.
        static bool Starts(IntegrityFinding row, string prefix)
        {
            return (row.Detail ?? "").StartsWith(prefix,StringComparison.OrdinalIgnoreCase);
        }

        static bool InvalidPlug(IntegrityFinding row)
        {
            return row.Check=="Component" && Starts(row,"Solid Edge reports an invalid plug body");
        }

        static bool IsPlug(IntegrityFinding row)
        {
            return row.Check!=null && CombinedScan.IsPlug(row);
        }

        static string Kind(IntegrityFinding row)
        {
            if (row.BlockedJoint) return "blockedJoint";
            if (row.MissingMate) return "mate";
            if (row.ClampSealReview) return "clampSeal";
            if (InvalidPlug(row)) return "invalidPlug";
            if (IsPlug(row))
            {
                if (row.PlugDepthReview) return "plugDepth";
                if (Starts(row,"missing file link")) return "plugFile";
                if (Starts(row,"No matching plug")) return "missingPlug";
                return "plug";
            }
            switch (row.Check)
            {
                case "Trace":
                    bool mixed=(row.Circuit ?? "").Contains(" + ");
                    if (row.DeadEnd) return mixed ? "deadCross" : "dead";
                    if (mixed) return "cross";
                    return Starts(row,"Verify inconsistent face colors") ? "color" : "trace";
                case "Color": return "color";
                case "Piston chamber": return "pistonChamber";
                case "Piston O-ring": return row.Status=="Error" ? "missingPistonRing" : "pistonRing";
                case "Connection":
                    // A readable mating port establishes alignment only. Keep
                    // its review separate from open ends and invalid bodies.
                    if (row.AlignedPort) return "alignedPort";
                    if (row.External) return "line";
                    if (Starts(row,"Openings do not align")) return "alignment";
                    if (Starts(row,"Multiple openings overlap")) return "overlap";
                    return "connection";
                case "O-ring":
                    if (Starts(row,"Missing O-ring file")) return "ringFile";
                    if (Starts(row,"Missing O-ring.")) return "missingRing";
                    return "ring";
                case "Hydraulic inlet": case "Air inlet":
                    return Starts(row,"Coupler has a missing file link") ? "inletFile" : "inlet";
                case "Thread mismatch": return "threadMismatch";
                case "Fitting":
                    // An ordinary SAE fitting placement and a plug occupying
                    // the same port as a stem need different corrective actions.
                    if (row.External && Starts(row,"Plug and fitting occupy")) return "fittingConflict";
                    if (row.External && row.Status=="Review") return "threadUnknown";
                    return "fitting";
                case "Air outlet": return "airSeal";
                case "Block-off": return "stop";
                case "Transfer": return "transfer";
                case "Unfed recess": return "unfed";
                case "Banjo feed": return "banjo";
                case "Open end": return "open";
                case "Port": return "port";
                case "Breakout": return "breakout";
                case "Component":
                    return Starts(row,"No recognized passage colors") ? "noColors" : "component";
                default: return "other";
            }
        }

        public static List<Advice> Groups(IEnumerable<IntegrityFinding> checks, IEnumerable<Finding> gaps)
        {
            var groups = new List<Advice>();
            // Grouping by severity preserves the distinction between an error
            // and a review even when both use the same category in the engine.
            foreach (var set in checks.Where(CombinedScan.Issue).GroupBy(r =>
                new { Kind=Kind(r), Error=r.Status=="Error", Tab=TabFor(r) }))
            {
                var group = new Advice { Tab=set.Key.Tab, Error=set.Key.Error,
                    Key=set.Key.Kind+(set.Key.Error ? ".fix" : ".review"), Items=set.Cast<object>().ToArray() };
                group.Describe(set.Key.Kind);
                groups.Add(group);
            }

            // The caller supplies the current clearance results. A slider
            // preview and the two configured limits use the same grouping.
            foreach (var set in gaps.Where(g=>g.Status=="Contact" || g.Status=="Review" || g.Status=="Unmeasured")
                .GroupBy(g=>!g.Gap.HasValue || g.Status=="Unmeasured" ? "unmeasured" :
                    g.Status=="Contact" || g.Gap.Value==0 ? "contact" : "gap"))
            {
                // Put the smallest gap first. OrderBy is stable when multiple
                // occurrences are tied.
                var group = new Advice { Tab=0, Error=false, Key=set.Key+".review",
                    Items=set.OrderBy(g=>g.Gap).Cast<object>().ToArray() };
                group.Describe(set.Key);
                groups.Add(group);
            }
            return groups.OrderBy(g=>g.Tab).ThenByDescending(g=>g.Error)
                .ThenBy(g=>g.Icon=="contact" ? 0 : g.Icon=="gap" ? 1 : 2).ToList();
        }

        static string Count(int n, string singular, string plural)
        {
            return n+" "+(n==1 ? singular : plural);
        }

        static string Inches(double x, bool target)
        {
            return x.ToString(target ? "0.000#####" : GapFormat,CultureInfo.CurrentCulture)+" in";
        }

        void Set(string icon,string title,string hint,string action)
        {
            Icon=icon;
            Title=title;
            Hint=hint;
            Action=action;
        }

        void Describe(string kind)
        {
            int n=Items.Length;
            switch (kind)
            {
                case "gap":
                    var first=(Finding)Items[0];
                    bool common=first.Target>0 && Items.Cast<Finding>().All(f=>f.Target==first.Target);
                    Set("gap",Count(n,"gap","gaps")+" below "+
                        (common ? Inches(first.Target,true) : "the selected limits"),
                        (n==1 ? "Measured gap " : "Smallest gap ")+Inches(first.Gap.Value,false)+". Check wall thickness.",
                        "Check whether the drills can move apart or the gap is acceptable.");
                    break;
                case "contact":
                    Set("contact",Count(n,"contact","contacts")+" to check",
                        "Inspect where the passage touches another feature.",
                        "Confirm that this contact is intentional. Check both drill depths and positions.");
                    break;
                case "unmeasured":
                    Set("gap",Count(n,"gap could","gaps could")+" not be measured",
                        "Verify these distances in Solid Edge.",
                        "Measure the closest walls manually and compare the distance with the selected minimum.");
                    break;
                case "blockedJoint":
                    Set("stop",Count(n,"possible dead end at a joint","possible dead ends at joints"),
                        "Confirm each blocked port is intentional, even if it has a seal.",
                        "Click the joint to inspect both faces. Trace the circuit and confirm whether flow should stop here.");
                    break;
                case "dead": case "deadCross":
                    Set("dead",Count(n,"circuit dead end","circuit dead ends")+
                        (kind=="deadCross" ? " with mixed colors" : ""),
                        "Trace each path from its intended supply to its outlet.",
                        "Check the inlet, outlet and any blocked branches against the circuit drawing.");
                    break;
                case "cross":
                    Set("cross",Count(n,"path connects","paths connect")+" different circuit colors",
                        "Check for a possible cross-feed.",
                        "Trace both circuits. Verify the drilling and the intended color of each passage.");
                    break;
                case "line":
                    Set("connection",Count(n,"external connection needs","external connections need")+" review",
                        "Check each tube end and its fitting.",
                        "Show the tubing and fittings. Select the mating parts and check the socket size, position and direction.");
                    break;
                case "color":
                    int paths=Items.Cast<IntegrityFinding>().Count(r=>r.Check=="Trace");
                    Set("color",paths>0 && paths<n ?
                        Count(n-paths,"face color differs","face colors differ")+" on "+Count(paths,"path","paths") :
                        Count(n,"circuit color warning","circuit color warnings"),
                        "Compare the colored faces with the intended circuit.",
                        "Check copied or split faces and confirm the connection before changing a color.");
                    break;
                case "trace":
                    Set("dead",Count(n,"path needs","paths need")+" a flow check",
                        "Verify the intended supply and delivery points.",
                        "Follow the trace and reconcile each opening with the circuit drawing.");
                    break;
                case "alignment":
                    Set("connection",Count(n,"joint is","joints are")+" misaligned",
                        "The opposing openings do not line up.",
                        "Check the component placement, hole centers and drilling axes on both sides of the joint.");
                    break;
                case "overlap":
                    Set("connection",Count(n,"opening has","openings have")+" multiple possible mates",
                        "Confirm which ports should connect.",
                        "Compare the overlapping openings on both parts and check the intended port centers.");
                    break;
                case "alignedPort":
                    Set("transfer",Count(n,"port aligned","ports aligned")+"   /   Flow and sealing unverified",
                        "Solid Edge reports an invalid solid on the mating component.",
                        "Click a row to see the passage. Check the flow path and seal against the supplier drawing.");
                    break;
                case "clampSeal":
                    Set("transfer",Count(n,"clamp seal needs","clamp seals need")+" verification",
                        "The clamp inlet lines up with the passage.",
                        "Check the seal at the clamp inlet against the supplier drawing. The checker cannot verify the internal clamp seal.");
                    break;
                case "pistonChamber":
                    Set("pistonReview",Count(n,"piston chamber needs","piston chambers need")+" review",
                        "Check whether the piston separates the passages.",
                        "Show the piston and body. Check where the passages open relative to the piston groove.");
                    break;
                case "missingPistonRing":
                    Set("pistonMissing",Count(n,"missing piston O-ring","missing piston O-rings"),
                        "The checker found a piston groove without a matching seal.",
                        "Show or install the O-ring in the highlighted groove, then rerun the full check.");
                    break;
                case "pistonRing":
                    Set("pistonReview",Count(n,"piston O-ring needs","piston O-rings need")+" review",
                        "The checker could not confirm the seal between chambers.",
                        "Verify that the O-ring sits in the piston groove and reaches the bore between the ports.");
                    break;
                case "connection":
                    Set("connection",Count(n,"joint needs","joints need")+" verification",
                        "Check how the two parts meet.",
                        "Check the openings on both sides and confirm whether flow should continue or stop here.");
                    break;
                case "open":
                    Set("open",Count(n,"unclassified opening","unclassified openings"),
                        "Identify the intended connection or closure.",
                        "Check the hole type and confirm whether a fitting, plug or mating port belongs here.");
                    break;
                case "threadMismatch":
                    Set("threadMismatch",Count(n,"fitting thread mismatch","fitting thread mismatches"),
                        "The fitting and port call for different threads.",
                        "Compare both thread callouts. Correct the fitting or the tapped port.");
                    break;
                case "threadUnknown":
                    Set("threadUnknown",Count(n,"fitting thread needs","fitting threads need")+" verification",
                        "The checker could not confirm both thread callouts.",
                        "Check the port and fitting specifications. Add missing Thread features and run again.");
                    break;
                case "fittingConflict":
                    Set("inlet",Count(n,"port has","ports have")+" both a plug and a fitting",
                        "Two components occupy the same port.",
                        "Check which component belongs at this opening and correct the assembly.");
                    break;
                case "port": case "fitting":
                    Set("inlet",kind=="port" ? Count(n,"port needs","ports need")+" identification" :
                        Count(n,"fitting needs","fittings need")+" verification",
                        "Check the port geometry and fitting.",
                        "Compare the thread, entrance and spotface with the intended fitting or plug.");
                    break;
                case "inlet": case "inletFile":
                    Set("inlet",kind=="inletFile" ? Count(n,"coupler file link is","coupler file links are")+" broken" :
                        Count(n,"inlet coupler needs","inlet couplers need")+" verification",
                        "Check the coupler at each inlet.",
                        "Verify the file link and the coupler's position and orientation at the inlet.");
                    break;
                case "breakout":
                    Set("breakout",Count(n,"hole breaks","holes break")+" out at an edge",
                        "Check the seat at each outside edge.",
                        "Inspect the opening where it crosses the exterior faces and verify the available seating area.");
                    break;
                case "ringFile": case "missingRing": case "ring":
                    Set("ring",kind=="ringFile" ? Count(n,"unresolved O-ring file link","unresolved O-ring file links") :
                        kind=="missingRing" ? Count(n,"recess has","recesses have")+" no detected O-ring" :
                        Count(n,"O-ring needs","O-rings need")+" verification",
                        kind=="ringFile" ? "Resolve the file links and verify the rings at their seats." :
                        "Check each ring against its recess.",
                        kind=="ringFile" ? "Restore the file link and verify that the ring is present at this recess." :
                        "Show the required ring and verify its size, center, seating depth and orientation.");
                    break;
                case "mate":
                    Set("mate",Count(n,"face seal has","face seals have")+" no mating surface",
                        "Verify the part that should seal against the O-ring.",
                        "Check that the mating part is present and visible and that its face covers the seal.");
                    break;
                case "stop":
                    Set("stop",Count(n,"possible block-off","possible block-offs"),
                        "Confirm where the circuit should stop.",
                        "Verify that the blocked end is intentional and inspect the sealing surface.");
                    break;
                case "transfer": case "unfed":
                    Set("transfer",kind=="unfed" ? Count(n,"seal recess has","seal recesses have")+" no traced feed" :
                        Count(n,"transfer port needs","transfer ports need")+" verification",
                        "Check the feed and the opposing surface.",
                        "Select both mating parts and check that the feed aligns with the recess and the next port.");
                    break;
                case "banjo": case "airSeal":
                    Set(kind=="banjo" ? "banjo" : "ring",kind=="banjo" ?
                        Count(n,"banjo connection","banjo connections")+" to verify" :
                        Count(n,"air outlet seal","air outlet seals")+" to verify",
                        "Inspect the seals at the outlet.",
                        kind=="banjo" ? "Verify the tube, banjo screw and downstream seals." :
                        "Open the assembly and check the air plunger seal at this outlet.");
                    break;
                case "plugDepth":
                    Set("plug",Count(n,"plug needs","plugs need")+" a seating adjustment",
                        "The plug is in the hole. Check the depth shown for each plug.",
                        "Correct the plug's seating depth in the assembly and rerun the check.");
                    break;
                case "plugFile": case "missingPlug": case "plug":
                    Set("plug",kind=="plugFile" ? Count(n,"unresolved plug file link","unresolved plug file links") :
                        kind=="missingPlug" ? Count(n,"seat has","seats have")+" no matching plug" :
                        Count(n,"plug needs","plugs need")+" verification",
                        "Check the required closure at each opening.",
                        kind=="plugFile" ? "Resolve the file link and verify the installed plug." :
                        "Check for hidden hardware and verify plug size, axis and seating depth.");
                    break;
                case "invalidPlug":
                    Set("component",Count(n,"plug has","plugs have")+" an invalid solid",
                        "Check the imported plug geometry in Solid Edge.",
                        "Open the plug file and inspect the solid even if its placement matches.");
                    break;
                case "noColors":
                    Set("color","No recognized circuit colors","No colored passages could be traced.",
                        "Apply a consistent color to each circuit's drilled walls and run the checks again.");
                    break;
                case "component":
                    Set("component",Count(n,"component warning","component warnings"),
                        "Some component geometry could not be checked.",
                        "Check the component files, visibility and solid bodies, then rerun the affected checks.");
                    break;
                default:
                    Set("review",Count(n,"additional finding","additional findings"),
                        "Expand this group to identify the affected feature.",
                        "Hover over a row to read the full finding. Compare the feature with the circuit drawing.");
                    break;
            }
        }
    }
}
