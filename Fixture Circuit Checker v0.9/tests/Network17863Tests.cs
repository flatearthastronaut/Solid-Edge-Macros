using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    // Opt-in test against the original 17863 fixture. No document edits,
    // hiding, suppressed hardware or changes to the user's highlights.
    internal static class Network17863Tests
    {
        const string Plate="tombstone 17863.par:1";
        const string Riser="plunger riser, mirrored 17863.par:1";
        const string Ring="O-lock piston OD 17863.par:2";
        const string Piston="plunger piston 17863.par:2";

        static void Require(bool condition,string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static void CheckInstalled(List<IntegrityFinding> rows,string[] prefixes)
        {
            foreach (string prefix in prefixes)
            {
                string body=prefix+Riser;
                var chamber=rows.SingleOrDefault(r=>r.Check=="Piston chamber" && r.First.Selection==body);
                Require(chamber!=null && chamber.Status=="Matched",body+" "+(chamber==null ?
                    "No chamber found." : chamber.Detail));
                var seal=rows.SingleOrDefault(r=>r.Check=="Piston O-ring" && r.First.Selection==prefix+Piston);
                Require(seal!=null && seal.Status=="Matched" && seal.First.Id==213 &&
                    seal.Against.Selection==prefix+Ring,"Check the OD seal at "+prefix+(seal==null ? "" : seal.Detail));
                var traces=rows.Where(r=>r.Check=="Trace").ToList();
                Require(traces.Any(r=>r.Circuit=="Red" && r.Members.Any(f=>f.Selection==body && f.Id==1100)) &&
                    traces.Any(r=>r.Circuit=="Violet" && r.Members.Any(f=>f.Selection==body && f.Id==953)),
                    "The separated ports did not retain their individual circuits on "+body);
            }
        }

        static void OmitEachRing(string[] prefixes)
        {
            var parts=new Dictionary<string,List<Surface>>();
            var locations=new Dictionary<string,ScanLocation>();
            using (var session=new ActivationScope())
            foreach (string prefix in prefixes)
            foreach (string item in new[]{Riser,Piston,Ring})
            {
                string name=prefix+item;
                using (var source=new SolidEdgeSource(name,session,true))
                {
                    var location=source.Location(name);
                    var faces=source.Read(()=>false,null);
                    location.Verify(source.Location(name));
                    foreach (var face in faces) face.Selection=name;
                    parts.Add(name,faces);
                    locations.Add(name,location);
                }
            }
            CheckInstalled(TraceEngine.CheckAssembly(parts,locations,new Inventory(),()=>false,null),prefixes);
            // Remove one occurrence at a time from detached dictionaries.
            // The three neighboring rings must still match their own grooves.
            foreach (string prefix in prefixes)
            {
                string skip=prefix+Ring;
                var subset=parts.Where(p=>p.Key!=skip).ToDictionary(p=>p.Key,p=>p.Value);
                var poses=locations.Where(p=>p.Key!=skip).ToDictionary(p=>p.Key,p=>p.Value);
                var rows=TraceEngine.CheckAssembly(subset,poses,new Inventory(),()=>false,null);
                var seals=rows.Where(r=>r.Check=="Piston O-ring").ToList();
                var error=seals.SingleOrDefault(r=>r.Status=="Error");
                Require(seals.Count==4 && error!=null && error.First.Selection==prefix+Piston &&
                    error.First.Id==213 && error.Detail.Contains("Missing piston O-ring") &&
                    Advice.TabFor(error)==1,"Expected one missing piston O-ring at "+prefix);
                CheckInstalled(rows,prefixes.Where(p=>p!=prefix).ToArray());
                Require(rows.Any(r=>r.Check=="Trace" && r.Circuit.Contains("+") &&
                    r.Members.Any(f=>f.Selection==prefix+Riser)),"Omitted seal still separated "+prefix);
                Console.WriteLine("PASS simulated omission of "+skip);
            }
        }

        internal static List<PartChoice> FixtureChoices()
        {
            string file="";
            var choices=SolidEdgeSource.Discover(()=>false,null,name=>file=name);
            Require(String.Equals(System.IO.Path.GetFileName(file),"Assembly 17863.asm",StringComparison.OrdinalIgnoreCase),
                "Open Assembly 17863.asm for this regression.");
            return choices;
        }

        internal static PartChoice[] MirroredRisers(List<PartChoice> choices)
        {
            var risers=choices.Where(p=>p.Available && p.Visible && p.Name.EndsWith(Riser)).ToArray();
            Require(risers.Length==4 && !String.IsNullOrWhiteSpace(risers[0].SourceFile) &&
                risers.All(r=>r.SourceFile==risers[0].SourceFile),"Expected four instances of the same mirrored riser.");
            return risers;
        }

        // Scan just the original tombstone. The four side drills have no
        // direct face or feature style. The intersecting vertical bore has
        // a different inherited style. All five walls display Violet.
        public static void Tombstone()
        {
            const string part="tombstone 17863.par";
            var limits=new Targets();
            var expectedPlain=new[]{29626,52396,52622,52848,53074,53300,53526,53752,53978};
            var scan=CombinedScan.Read(new[]{part},limits,()=>false,null,allowUncolored:error=>{
                Require(error.Missing.Select(f=>f.Id).OrderBy(id=>id).SequenceEqual(expectedPlain),
                    "Unexpected uncolored drills: "+String.Join(", ",error.Missing.Select(f=>f.Id)));
                return true;
            },includeHardware:false);
            Require(!scan.Assembly && scan.AllowedUncoloredDrills==expectedPlain.Length,
                "Activate the original 17863 tombstone part with its nine unpainted drills.");
            CheckVioletWalls(scan.Integrity,part);
            int[] first={46257,46833,46641,43965,44406,46449,44259,44112,50721,49614,50401,50809,50898};
            int[] second={26760,26946,26884,21161,21356,26822,21291,21226,29696,29696,29696,29696,29696};
            var gaps=scan.At(limits,true).Configured();
            Require(gaps.Count==first.Length && gaps.All(g=>g.Gap>0),
                "Expected thirteen positive gaps and no contacts in the default view.");
            for (int i=0;i<first.Length;i++)
            {
                var gap=gaps.Single(g=>g.First.Id==first[i] && g.Second.Id==second[i]);
                double baseline=i<8 ? .2270038 : .2335630;
                Require(Math.Abs(gap.Gap.Value-baseline)<.0000001,"Changed gap at "+first[i]);
            }
            Console.WriteLine("PASS 17863 tombstone: five Violet walls, zero contacts, thirteen unchanged gaps and nine unpainted drills.");
        }

        static void CheckVioletWalls(List<IntegrityFinding> rows,string part)
        {
            var trace=rows.Single(r=>r.Check=="Trace" && r.Members.Any(f=>f.Selection==part && f.Id==45906));
            foreach (int id in new[]{45906,41458,41562,41666,41770})
                Require(trace.Circuit=="Violet" && trace.Members.Any(f=>f.Selection==part && f.Id==id &&
                    f.Color=="Violet"),"Missing per-face Violet paint at "+id);
        }

        // Each occurrence has the same face IDs. Check both cached views by
        // occurrence so measuring the same part eight times cannot pass.
        public static void TeeterBlocks()
        {
            var names=FixtureChoices().Where(p=>p.Available && p.Visible &&
                p.Name.EndsWith("teeter block 17863.par:1",StringComparison.OrdinalIgnoreCase))
                .Select(p=>p.Name).Distinct().ToArray();
            Require(names.Length==8,"Expected eight visible teeter blocks on Assembly 17863.asm.");
            var limits=new Targets();
            var scan=CombinedScan.Read(names,limits,()=>false,null,
                allowUncolored:e=>e.Missing.Length>0,includeHardware:false);
            var full=scan.At(limits,false).Configured();
            var drilled=scan.At(limits,true);
            var normal=drilled.Configured();
            var raised=drilled.Below(301);
            foreach (string name in names)
            {
                Func<Finding,bool> pair=r=>r.First.Selection==name && r.Second.Selection==name &&
                    ((r.First.Feature=="Hole_21" && r.Second.Feature=="Hole_31") ||
                     (r.First.Feature=="Hole_31" && r.Second.Feature=="Hole_21"));
                var lip=full.Single(pair);
                Require(Math.Abs(lip.Gap.Value-.1125)<1e-6 && !normal.Any(pair),
                    "Check counterbore exclusion on "+name);
                var feed=raised.Single(pair);
                Require(Math.Abs(feed.Gap.Value-.300)<1e-6 &&
                    Scan.FacePair(feed.First.Id,feed.Second.Id)==Scan.FacePair(4550,5806) &&
                    !feed.FirstFaces.Concat(feed.SecondFaces).Any(f=>new[]{4529,4542,5785,5798}.Contains(f.Id)),
                    "Check drilled gap and highlighted walls on "+name);
                foreach (double gap in new[]{.0976,.16885})
                    Require(normal.Any(r=>r.First.Selection==name && r.Gap.HasValue &&
                        Math.Abs(r.Gap.Value-gap)<1e-6),"Missing unrelated gap on "+name);
            }
            Console.WriteLine("PASS eight 17863 teeter blocks: .1125 recesses, .300 drills, both adjacent gaps retained.");
        }

        public static void Run()
        {
            var risers=MirroredRisers(FixtureChoices());
            var prefixes=risers.Select(r=>r.Name.Substring(0,r.Name.Length-Riser.Length)).ToArray();
            OmitEachRing(prefixes);
            Console.WriteLine("Checking all visible 17863 parts, external lines and seals...");
            var limits=new Targets();
            var scan=CombinedScan.Read(null,limits,()=>false,null,true,e=>{
                Console.WriteLine("Uncolored drills allowed for this test: "+e.Missing.Length);
                return e.Missing.Length>0;
            },true,true);
            var rows=scan.Integrity;
            Console.WriteLine("17863 scanned occurrences: "+scan.Locations.Count);
            foreach (var group in Advice.Groups(rows,scan.At(limits).Configured()))
                Console.WriteLine("17863 "+group.Key+" "+group.Items.Length);
            foreach (var trace in rows.Where(r=>r.Check=="Trace" && r.Circuit.Contains("+")))
                Console.WriteLine("Mixed "+trace.Circuit+" "+trace.First.Selection+" "+trace.Detail);
            CheckInstalled(rows,prefixes);
            CheckVioletWalls(rows,Plate);
            foreach (var pair in new[]{new{Id=45709,Drill=49413,Color="Green"},new{Id=45906,Drill=49222,Color="Violet"}})
            {
                var trace=rows.Single(r=>r.Check=="Trace" && r.Members.Any(f=>f.Selection==Plate && f.Id==pair.Id));
                Require(trace.Circuit==pair.Color && new[]{pair.Id,pair.Drill}.All(id=>
                    trace.Members.Any(f=>f.Selection==Plate && f.Id==id && f.Color==pair.Color)),
                    "Lost displayed paint or connection on "+pair.Id);
            }
            Require(!rows.Any(r=>r.Check=="Trace" && r.Circuit.Contains("+")),"Unexpected mixed trace on 17863.");
            Console.WriteLine("PASS 17863 displayed colors, four matched piston chambers and no mixed traces.");
        }
    }

    internal static partial class WindowSmoke
    {
        public static void Parts17863()
        {
            var choices=Network17863Tests.FixtureChoices();
            var risers=Network17863Tests.MirroredRisers(choices);
            using (var host=new Form { ShowInTaskbar=false })
            {
                var picker=new PartPicker();
                host.Controls.Add(picker);
                picker.LoadChoices(choices);
                var before=picker.SelectedNames;
                host.Show();
                WithChecklist(host,dialog=>{
                    var grid=Find<DataGridView>(dialog,"PartChoices");
                    Func<DataGridViewRow> header=()=>grid.Rows.Cast<DataGridViewRow>()
                        .Single(r=>r.Tag is PartChoice[] && ((PartChoice[])r.Tag).Contains(risers[0]));
                    int collapsed=grid.RowCount;
                    int expander=grid.Columns["ExpandPart"].Index;
                    Click(grid,header(),expander);
                    grid.FirstDisplayedScrollingRowIndex=Math.Max(0,header().Index-2);
                    var children=grid.Rows.Cast<DataGridViewRow>()
                        .Where(r=>risers.Contains(r.Tag as PartChoice)).ToArray();
                    Require(children.Length==4 && children.All(r=>(bool)r.Cells[0].Value),"Missing nested instances.");
                    Require(children.Select(r=>r.Cells[1].FormattedValue.ToString()).Distinct().Count()==4 &&
                        children.All(r=>r.Cells[1].ToolTipText.Contains(((PartChoice)r.Tag).Name)),
                        "Nested riser labels must be distinct and retain full paths in tooltips.");
                    Click(grid,header());
                    Require(children.All(r=>!(bool)r.Cells[0].Value),"Clearing the group missed an instance.");
                    Click(grid,header());
                    Require(children.All(r=>(bool)r.Cells[0].Value),"Selecting the group missed an instance.");
                    Click(grid,children.Single(r=>r.Tag==risers[0]));
                    Require((CheckState)header().Cells[0].Value==CheckState.Indeterminate,"Missing partial check.");
                    Capture(dialog,"17863-choose-parts");
                    Click(grid,header(),expander);
                    Require(grid.RowCount==collapsed,"Collapse changed the list.");
                    Press(dialog,"ConfirmParts");
                    Console.WriteLine("17863 picker: {0} occurrences in {1} collapsed rows.",choices.Count,collapsed);
                });
                Require(!picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(before.Where(n=>n!=risers[0].Name)),
                    "Group toggle changed unrelated parts or lost the individual selection.");
                Console.WriteLine("PASS 17863 four mirrored risers toggled together, then one deselected.");
            }
        }
    }
}
