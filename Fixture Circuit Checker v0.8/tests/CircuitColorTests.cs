using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FixtureChecker
{
    internal static class CircuitColorTests
    {
        static Surface Face(int id, string color, double diameter, params int[] edges)
        {
            return new Surface { Id=id, Selection="block", Feature="Drill "+id,
                Kind=diameter>0 ? Surface.Cylinder : Surface.Plane, Radius=diameter/2, Color=color,
                Origin=new double[3], Axis=new[]{0.0,0.0,1.0}, Low=new double[3], High=new[]{0.0,0.0,1.0}, Edges=edges };
        }

        static void Verify(List<Surface> block, params int[] missing)
        {
            try
            {
                TraceEngine.CheckAssembly(new Dictionary<string,List<Surface>> {{"block",block}},
                    new Dictionary<string,ScanLocation> {{"block",new ScanLocation()}},null,null,null,null,true);
            }
            catch (CircuitColorException error)
            {
                if (missing.Length==0 || !missing.SequenceEqual(error.Missing.Select(f=>f.Id).DefaultIfEmpty(-1)))
                    throw new Exception("Wrong missing color report: "+String.Join(",",error.Missing.Select(f=>f.Id)));
                return;
            }
            if (missing.Length>0) throw new Exception("A missing circuit color did not stop the scan.");
        }

        static void VerifyThreadStyle()
        {
            // 17732 has a nut whose Thread_1 feature supplies the only style.
            // A cosmetic thread cannot start a circuit or satisfy a drill's
            // color requirement, even if the document has no thread default.
            var wall=Face(1,"Thread",.375,1,2);
            wall.Feature="Thread_1";
            var block=new List<Surface>{wall};
            if (CircuitPalette.PaintStyle("  tHrEaD ")!="" || wall.Circuit!="" || wall.ClearanceCircuit!="")
                throw new Exception("The cosmetic Thread style was accepted as circuit paint.");
            Verify(block,-1);

            // A threaded hole in a plate still limits a real passage nearby.
            // Reserve only the exact style name, never a feature or substring.
            var passage=Face(2,"Thread feed",.25,3,4);
            passage.Origin[0]=.4125;
            block.Add(passage);
            Verify(block);
            var gap=Scan.Run(block,new Targets(),(a,b)=>.10,()=>false,p=>{}).Single();
            if (gap.Circuit!="Thread feed" || gap.Other!="Other" || gap.Second!=wall)
                throw new Exception("A threaded wall must remain a clearance obstacle.");

            wall.Color="Thread feed";
            if (wall.Circuit!=passage.Circuit)
                throw new Exception("Genuine circuit paint on a thread feature was lost.");
        }

        public static void Run()
        {
            VerifyThreadStyle();
            var bore=Face(1,null,.25,1,2);
            var block=new List<Surface>{bore};
            Verify(block,-1);
            var parts = new Dictionary<string,List<Surface>> {{"block",block}};
            var locations = new Dictionary<string,ScanLocation> {{"block",new ScanLocation()}};
            int prompts=0;
            Func<CircuitColorException,bool> accept = error => { ++prompts; return true; };
            var blank=TraceEngine.CheckAssembly(parts,locations,null,null,null,null,true,accept);
            if (prompts!=1 || bore.Circuit!="" || blank.Any(x=>x.Check=="Trace") ||
                !blank.Any(x=>x.Status=="Review" && x.Check=="Component"))
                throw new Exception("An override alone cannot establish a circuit on unpainted stock.");
            Verify(block,-1); // acceptance only applies to the pending call
            const string custom="Air+Return 41";
            CircuitPalette.Register(custom,Color.FromArgb(125,33,15));
            bore.Color=" "+custom+" ";
            if (bore.Circuit!=custom || CircuitPalette.Ink(custom).R!=125 ||
                !CombinedScan.Includes(new IntegrityFinding {Circuit=custom+" + Red"},custom))
                throw new Exception("Custom style, RGB or mixed filter failed.");
            var other=Face(2,custom.ToLowerInvariant(),.25,8,9);
            other.Origin[0]=1;
            block.Add(other);
            if (Scan.Run(block,new Targets(),(a,b)=>.10,()=>false,p=>{}).Count!=0)
                throw new Exception("Case differences split a custom circuit.");
            other.Color=custom+" (dull)";
            CircuitPalette.Register(other.Color,CircuitPalette.Ink(custom));
            if (Scan.Run(block,new Targets(),(a,b)=>.10,()=>false,p=>{}).Single().Other!=other.Circuit)
                throw new Exception("A distinct finish needs clearance even with identical RGB values.");
            other.Color="Coolant amber";
            if (Scan.Run(block,new Targets(),(a,b)=>.10,()=>false,p=>{}).Single().Other!=other.Circuit)
                throw new Exception("New circuit color was treated as a plain hole.");
            other.Color="";
            Verify(block); // ordinary unconnected holes need no paint
            TraceEngine.CheckAssembly(parts,locations,null,null,null,null,true,accept);
            if (prompts!=1) throw new Exception("The override prompt appeared on a fully colored circuit.");

            var floor=Face(3,"",0,2,3);
            var counterbore=Face(4,"",.55,3,4);
            var cone=Face(5,"",0,4,5);
            cone.Kind=Surface.Cone;
            block.AddRange(new[]{floor,counterbore,cone});
            Verify(block); // uncolored annulus, counterbore and countersink
            counterbore.Color=custom;
            bore.Color="";
            bore.InferredCircuit=custom;
            Verify(block,1); // appearance on a recess is insufficient
            bore.Color=custom;
            var branch=Face(6,null,.25,1,6);
            branch.Axis=new[]{1.0,0.0,0.0};
            block.Add(branch);
            Verify(block,6);
            branch.Color="Thread";
            Verify(block,6);
            try
            {
                TraceEngine.CheckAssembly(parts,locations,null,null,null,null,true,error=>false);
                throw new Exception("Declining the override should preserve the missing-color error.");
            }
            catch (CircuitColorException error)
            {
                if (error.Missing.Single()!=branch) throw new Exception("Missing drill changed after refusal.");
            }
            var resumed=TraceEngine.CheckAssembly(parts,locations,null,null,null,null,true,accept);
            if (prompts!=2 || branch.Circuit!="" || !resumed.Any(r=>r.Check=="Trace" && r.Members.Contains(branch)))
                throw new Exception("Continuation lost or recolored the bare connected branch.");
            Verify(block,6);
            branch.Color=custom;
            var fragment=Face(7,null,.25,6,7);
            block.Add(fragment);
            Verify(block); // a split wall of the painted bore

            // An independent blank fluid path is identifiable from a .052
            // face-seal recess, even with no painted seed in that path.
            var seal=Face(8,null,.44,11,12);
            seal.High[2]=.052;
            block.AddRange(new[]{seal,Face(9,null,0,12,13),Face(10,null,.25,13,14)});
            Verify(block,10);
            Console.WriteLine("PASS custom circuit styles, plain entrances, split walls, independent and unpainted branches.");
        }
    }
}
