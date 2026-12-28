using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    // Opt-in only. Exercise the same selection, form, worker and CAD view
    // used by the operator on the two installed chucks in Assembly 17733.
    internal static partial class WindowSmoke
    {
        const string Chuck = "SUB ASSY, CHUCK 17733.asm:";
        const string Body = " / BODY 17733.par:1";
        const string Plate = "mounting plate 17733.par:1";

        static void AddStates(A.SubOccurrences children, string parent, List<string> states)
        {
            int count=children.Count;
            for (int i=1;i<=count;++i)
            using (var scope=new ComScope())
            {
                var child=(A.SubOccurrence)scope.Own(children.Item(i));
                var local=(A.Occurrence)scope.Own(child.ThisAsOccurrence);
                string path=parent+" / "+child.Name;
                states.Add(path+"/"+child.Visible+"/"+local.Activate);
                if (child.Subassembly && child.Visible && local.Activate)
                    AddStates((A.SubOccurrences)scope.Own(child.SubOccurrences),path,states);
            }
        }

        static string[] FixtureStates(A.AssemblyDocument document)
        {
            var states=ComponentStates(document).ToList();
            using (var scope=new ComScope())
            {
                var parts=(A.Occurrences)scope.Own(document.Occurrences);
                for (int i=1;i<=2;++i)
                {
                    var chuck=(A.Occurrence)scope.Own(parts.Item(Chuck+i));
                    Require(chuck.Visible && chuck.Activate,"Both original 17733 chucks must be visible and active.");
                    AddStates((A.SubOccurrences)scope.Own(chuck.SubOccurrences),chuck.Name,states);
                }
            }
            return states.ToArray();
        }

        static void Check17733Gaps(CombinedScan scan)
        {
            // The same two intentional drill breakouts occur in each body.
            // Check the whole slider cache in both counterbore modes without
            // ruling out unrelated contact rows in the expanded mode.
            foreach (bool exclude in new[] {true,false})
            {
                var results=scan.At(new Targets(),exclude);
                var contacts=results.Below(ClearanceResults.Maximum)
                    .Where(r=>r.Status=="Contact" || r.Gap==0).ToArray();
                foreach (int i in new[] {1,2})
                {
                    string body=Chuck+i+Body;
                    foreach (var hit in contacts.Where(r=>r.First.Selection==body))
                    {
                        int a=Math.Min(hit.First.Id,hit.Second.Id), b=Math.Max(hit.First.Id,hit.Second.Id);
                        Require(!(a==194 && b==2886 || a==4686 && b==4725),
                            "Intended chamber contact on "+body+" faces "+a+" and "+b+", exclude counterbores="+exclude);
                    }
                }
                if (exclude)
                {
                    var gaps=results.Configured();
                    Require(gaps.Count==19 && gaps.All(r=>r.Status=="Review" && r.Gap>0 && r.Gap<Targets.DefaultInches),
                        "Expected the 19 nonzero gaps below .250 in. Found "+gaps.Count+" rows and "+contacts.Length+" contacts.");
                }
            }
        }

        public static void Network17733()
        {
            using (var scope=new ComScope())
            {
                var app=(F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc=(object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc!=null && String.Equals(doc.Name,"Assembly 17733.asm",StringComparison.OrdinalIgnoreCase),
                    "Open Assembly 17733.asm before running this test.");
                var states=FixtureStates(doc);
                var sets=(F.HighlightSets)scope.Own(doc.HighlightSets);
                var window=(F.Window)scope.Own((object)app.ActiveWindow);
                var view=(F.View)scope.Own(window.View);
                int before=sets.Count;
                var start=new Camera(view);
                var elapsed=Stopwatch.StartNew();
                var scan=CheckAssemblyWindow("17733",missing=>{
                    throw new InvalidOperationException("Unexpected uncolored drill prompt on the sealed fixture.");
                },(form,result)=>{
                    Require(result.Assembly && result.HardwareChecked && result.Locations.Count==125,
                        "Expected 37 direct parts and 44 valid visible parts per chuck.");
                    Require(result.VisibleChoices.Count(p=>p.Visible && p.UnsupportedSolid)==10 &&
                        result.Integrity.Count(r=>r.Check=="Component" && r.Detail.Contains("skipped."))==2,
                        "Expected one review each for the set screw and part stop models.");
                    InstalledPistonSeals(result.Integrity);
                    Check17733Gaps(result);
                    Require(!result.AllowedUncoloredDrills.HasValue &&
                        result.Integrity.Count(r=>r.Check=="Piston chamber" && r.Status=="Matched")==2 &&
                        !result.Integrity.Any(r=>r.Check=="Open end" && r.First.Selection.EndsWith(Body)),
                        "Unexpected unresolved chamber, open end or uncolored face in the installed assembly.");
                    Require(states.SequenceEqual(FixtureStates(doc)),"Scan changed visibility or activation.");
                    var locations=result.Locations;
                    Require(locations.Keys.All(name=>!name.Contains("change over ") || name.Contains("change over E ")),
                        "A hidden changeover entered the scan.");
                    var grid=Find<DataGridView>(form,"IntegrityGrid");
                    Find<CheckBox>(form,"IssuesOnly").Checked=false;
                    var filter=Find<ComboBox>(form,"PartFilter");
                    var type=Find<ComboBox>(form,"CheckType");
                    type.SelectedIndex=type.FindStringExact("Connections");
                    foreach (int i in new[] {1,2})
                    {
                        string prefix=Chuck+i+" / ", body=Chuck+i+Body;
                        Require(locations.Keys.Count(p=>p.StartsWith(prefix))==44 &&
                            locations.Keys.Count(p=>p.StartsWith(prefix+"subassy, change over E "))==17,
                            "Missing first- or second-level parts from "+prefix);
                        var where=locations[body];
                        var orientation=i==1 ? 1 : -1;
                        Require(!String.IsNullOrEmpty(where.Branch) &&
                            (where.Placement.Offset-new V(2.6,-2.3*orientation,0)).Length<1e-5 &&
                            Math.Abs(where.Placement.X.X-orientation)<1e-6,
                            "Incorrect world pose for "+body);

                        filter.SelectedIndex=filter.FindStringExact(body);
                        Require(filter.SelectedIndex>0,"Missing chuck body in the part filter.");
                        var joints=Findings<IntegrityFinding>(grid).Where(r=>r.Check=="Connection" && r.Status=="Matched" &&
                            r.First!=null && r.Against!=null && (r.First.Selection==body && r.Against.Selection==Plate ||
                            r.Against.Selection==body && r.First.Selection==Plate)).ToArray();
                        Require(joints.Length==2,"Expected two matched plate connections on "+body);
                        Require(result.Integrity.Count(r=>CombinedScan.IsPlug(r) && r.Status=="Matched" &&
                            r.First.Selection==body && r.Detail.Contains(prefix+"SAE PLUG-4.par:"))==2,
                            "A chuck plug did not match its own occurrence.");
                        foreach (var joint in joints)
                        {
                            Require(result.Integrity.Any(r=>r.Check=="O-ring" && r.Status=="Matched" &&
                                r.First==joint.First && r.Against==joint.Against),"Missing joint ring on "+body);
                            Click(grid,grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==joint));
                            Require(sets.Count==before+2 && !start.Matches(new Camera(view)),
                                "Failed to show "+body+". "+Status(form));
                            CheckSet(sets,before+1,1,Color.Cyan);
                            CheckSet(sets,before+2,1,Color.Magenta);
                            Press(form,"RestoreView");
                            Require(sets.Count==before && start.Matches(new Camera(view)),"Reset view left a preview.");
                        }
                        Capture(form,"17733-chuck-"+i);
                    }
                    filter.SelectedIndex=0;
                    type.SelectedIndex=type.FindStringExact("Trace");
                    var routes=Findings<IntegrityFinding>(grid).Where(r=>r.Check=="Trace" &&
                        r.Members.Any(m=>m.Selection==Plate)).ToArray();
                    // The two copies have identical local face IDs. Require a
                    // separate feed from each occurrence on each colored path.
                    Require(routes.Length==2 && routes.Count(r=>r.Circuit=="Green")==1 &&
                        routes.Count(r=>r.Circuit=="Red")==1,"Expected separate green and red plate traces.");
                    foreach (var route in routes)
                    {
                        int feed=route.Circuit=="Green" ? 3205 : 3343;
                        int other=feed==3205 ? 3343 : 3205;
                        foreach (int i in new[] {1,2})
                        {
                            var onChuck=route.Members.Where(f=>f.Selection==Chuck+i+Body).ToArray();
                            Require(onChuck.Any(f=>f.Id==feed) && !onChuck.Any(f=>f.Id==other),
                                route.Circuit+" reached the wrong side of chuck "+i+".");
                        }
                        Require(!route.DeadEnd,"A recognized piston chamber was treated as a dead end.");
                        Click(grid,grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==route));
                        Require(sets.Count==before+1,"Cannot highlight "+route.Circuit+" through both chucks. "+Status(form));
                        CheckSet(sets,before+1,FaceCount(route.Members),Color.Yellow);
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)),
                            "Reset view left a "+route.Circuit+" trace.");
                    }
                    type.SelectedIndex=0;
                    type.SelectedIndex=type.FindStringExact("O-rings");
                    Require(type.SelectedIndex>0 && Findings<IntegrityFinding>(grid).Count(r=>r.Check=="Piston O-ring")==6,
                        "The O-rings filter lost a piston seal.");
                    Capture(form,"17733-seals");
                });
                Require(states.SequenceEqual(FixtureStates(doc)) && sets.Count==before && start.Matches(new Camera(view)),
                    "A preview left an activation, visibility, highlight or zoom change.");
                Console.WriteLine("PASS 17733 in {0:0.0}s. {1} solids, {2} uncolored, 19 nonzero gaps, no piston feed contacts in either mode, 4 paired joints, 4 joint seals, 6 piston seals, 4 nested plugs, separate green and red traces and reset.",
                    elapsed.Elapsed.TotalSeconds,scan.Locations.Count,scan.AllowedUncoloredDrills ?? 0);
            }
        }
    }
}
