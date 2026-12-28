using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    internal static partial class WindowSmoke
    {
        const string Piston = " / PISTON 17733.par:1";
        static readonly string[] PistonRings = { "MID", "LOWER", "UPPER" };

        static string RingPath(int chuck, string position)
        {
            return Chuck+chuck+" / O_PISTON_"+position+" 17733.par:1";
        }

        // Verify both repeated components by occurrence, not just six matches
        // against three ring filenames. A neighboring ring must never qualify.
        static Dictionary<string,Surface> InstalledPistonSeals(List<IntegrityFinding> rows)
        {
            var seats=new Dictionary<string,Surface>();
            var seals=rows.Where(r=>r.Check=="Piston O-ring").ToArray();
            Require(seals.Length==6 && seals.All(r=>r.Status=="Matched" && r.First!=null && r.Against!=null),
                "Expected six installed piston O-rings. "+String.Join(" | ",seals.Select(r=>r.Detail)));
            foreach (int chuck in new[] {1,2})
                foreach (string position in PistonRings)
                {
                    string name=RingPath(chuck,position);
                    var hit=seals.SingleOrDefault(r=>r.Against.Selection==name);
                    Require(hit!=null && hit.First.Selection.StartsWith(Chuck+chuck+" / ") && Advice.TabFor(hit)==1,
                        "Ring missing or matched to the wrong chuck or tab. "+name);
                    if (position=="MID")
                        Require(hit.First.Selection==Chuck+chuck+Piston && hit.First.Id==776,
                            "The middle seal must match the piston groove. "+name);
                    seats.Add(name,hit.First);
                }
            return seats;
        }

        // Use native solids and the assembly-space transforms in the open
        // fixture. Only detached lists are edited. Never suppress a part or
        // change Solid Edge visibility to simulate a missing ring.
        public static void Piston17733()
        {
            using (var scope=new ComScope())
            {
                var app=(F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc=(object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc!=null && String.Equals(doc.Name,"Assembly 17733.asm",StringComparison.OrdinalIgnoreCase),
                    "Activate the original Assembly 17733.asm for the piston seal test.");
                var states=FixtureStates(doc);
                var sets=(F.HighlightSets)scope.Own(doc.HighlightSets);
                var view=(F.View)scope.Own(((F.Window)scope.Own((object)app.ActiveWindow)).View);
                int before=sets.Count;
                var start=new Camera(view);
                var locations=new Dictionary<string,ScanLocation>();
                var parts=new Dictionary<string,List<Surface>>();
                using (var session=new ActivationScope())
                foreach (int chuck in new[] {1,2})
                {
                    string prefix=Chuck+chuck;
                    var components=new[] {prefix+Body,prefix+Piston,prefix+" / CAP 17733.par:1",prefix+" / O_BASE 17733.par:1"};
                    foreach (string name in components.Concat(PistonRings.Select(p=>RingPath(chuck,p))))
                    using (var source=new SolidEdgeSource(name,session,true))
                    {
                        var where=source.Location(name);
                        Require(where.Document==doc.FullName,"The active document changed during the piston test.");
                        var faces=source.Read(()=>false,null);
                        foreach (var face in faces) face.Selection=name;
                        where.Verify(source.Location(name));
                        locations.Add(name,where);
                        parts.Add(name,faces);
                    }
                }
                var baseline=TraceEngine.CheckAssembly(parts,locations,new Inventory(),()=>false,null);
                var installed=InstalledPistonSeals(baseline);

                // During design the piston can be in place before the three
                // rings. Keep intended delivery paths distinct in this mode
                // and leave all seal assertions for the full check.
                var early=parts.Where(p=>!installed.ContainsKey(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
                var earlyPoses=locations.Where(p=>early.ContainsKey(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
                var circuits=TraceEngine.CheckAssembly(early,earlyPoses,null,()=>false,null,includeHardware:false);
                Require(!circuits.Any(r=>r.Check=="Piston O-ring"),"Circuits only checked piston seals.");
                foreach (int chuck in new[] {1,2})
                {
                    string body=Chuck+chuck+Body;
                    var traces=circuits.Where(r=>r.Check=="Trace" && r.Members.Any(f=>f.Selection==body)).ToArray();
                    Require(traces.Any(r=>r.Circuit=="Green" && r.Members.Any(f=>f.Selection==body && f.Id==3205)) &&
                        traces.Any(r=>r.Circuit=="Red" && r.Members.Any(f=>f.Selection==body && f.Id==3343)),
                        "Circuits only lost the intended chamber separation on "+body);
                }
                foreach (int chuck in new[] {1,2})
                foreach (string position in PistonRings)
                {
                    string omitted=RingPath(chuck,position);
                    var remaining=new Dictionary<string,List<Surface>>(parts);
                    var poses=new Dictionary<string,ScanLocation>(locations);
                    remaining.Remove(omitted);
                    poses.Remove(omitted);
                    var report=TraceEngine.CheckAssembly(remaining,poses,new Inventory(),()=>false,null);
                    var seals=report.Where(r=>r.Check=="Piston O-ring").ToArray();
                    var error=seals.SingleOrDefault(r=>r.Status=="Error");
                    Require(seals.Length==6 && error!=null && error.First==installed[omitted] &&
                        Advice.TabFor(error)==1 && seals.Count(r=>r.Status=="Matched")==5,
                        "Expected one missing seal at the correct groove for "+omitted);
                    Require(seals.Where(r=>r!=error).All(r=>r.Against!=null &&
                        installed[r.Against.Selection]==r.First),"A remaining seal changed grooves for "+omitted);
                    string body=Chuck+chuck+Body;
                    bool middle=position=="MID";
                    // Only this occurrence loses its feed exemptions when
                    // its separating seal is omitted. The other chuck uses
                    // the same native face IDs and still has a valid seal.
                    foreach (int instance in new[] {1,2})
                    {
                        string name=Chuck+instance+Body;
                        var row=report.Single(r=>r.Check=="Piston chamber" && r.First.Selection==name);
                        bool expected=instance!=chuck || !middle;
                        Require((row.ChamberOpenings!=null && row.ChamberOpenings.Length>0)==expected,
                            "Wrong chamber contact exclusions on "+name+" after omitting "+omitted);
                    }
                    bool mixed=report.Any(r=>r.Check=="Trace" && r.Status=="Error" &&
                        r.Members.Any(f=>f.Selection==body && f.Id==3205) &&
                        r.Members.Any(f=>f.Selection==body && f.Id==3343));
                    Require(mixed==middle,"Only a missing middle seal should leave the two feeds joined. "+omitted);
                    if (middle)
                    {
                        Require(report.Any(r=>r.Check=="Piston chamber" && r.Status=="Review" &&
                            r.First!=null && r.First.Selection.StartsWith(Chuck+chuck+" / ")),
                            "Missing middle seal left chamber separation unqualified. "+omitted);
                        Require(error.Against!=null && error.Against.Selection==body && error.Against.Id==194,
                            "Expected the housing bore opposite the empty groove. "+omitted);
                        using (var preview=new SolidEdgeSource.Preview(poses,error,null))
                        {
                            Require(sets.Count==before+2 && !start.Matches(new Camera(view)),
                                "Cannot zoom to the simulated missing piston ring.");
                            CheckSet(sets,before+1,1,Color.Cyan);
                            CheckSet(sets,before+2,1,Color.Magenta);
                            preview.Close(true);
                        }
                        Require(sets.Count==before && start.Matches(new Camera(view)),"Piston preview did not reset.");
                    }
                    Console.WriteLine("PASS omitted {0} in memory. {1}",omitted,error.Detail);
                }
                // A manual full check must locate installed hardware even
                // when only the two drilled bodies were explicitly selected.
                var selected=new[] {Chuck+1+Body,Chuck+2+Body};
                var manual=CombinedScan.Read(selected,new Targets(),()=>false,null,false,warning=>{
                    Console.WriteLine("Manual 17733 color warning: {0} {1}",warning.Message,
                        String.Join(", ",warning.Missing.Select(f=>f.Selection+" "+f.Caption)));
                    return true;
                },includeHardware:true);
                Require(manual.HardwareChecked && manual.Locations.Count==2 && selected.All(manual.Locations.ContainsKey),
                    "The manual full check changed the selected circuit parts.");
                InstalledPistonSeals(manual.Integrity);
                var middleSeal=manual.Integrity.Single(r=>r.Check=="Piston O-ring" && r.Against.Selection==RingPath(2,"MID"));
                using (var preview=new SolidEdgeSource.Preview(manual.PreviewLocations,middleSeal,null))
                {
                    Require(sets.Count==before+2 && !start.Matches(new Camera(view)),
                        "Cannot show the unselected piston groove and installed seal.");
                    CheckSet(sets,before+1,1,Color.Cyan);
                    CheckSet(sets,before+2,1,Color.Magenta);
                    preview.Close(true);
                }
                Require(states.SequenceEqual(FixtureStates(doc)) && sets.Count==before && start.Matches(new Camera(view)),
                    "Piston test changed component state, highlights or view.");
                Console.WriteLine("PASS manual 17733. Two selected bodies, six matched piston seals and installed seal preview.");
            }
        }
    }
}
