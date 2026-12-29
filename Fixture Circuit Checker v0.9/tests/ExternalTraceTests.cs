using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class ExternalTraceTests
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // All three bodies deliberately reuse face and edge IDs. Only the
        // installed positions and physical openings can join these graphs.
        static Surface Face(string part,int id,double diameter,double low,double high,params int[] edges)
        {
            double r=diameter*.5;
            return new Surface { Selection=part, Feature=part, Id=id, Edges=edges,
                Kind=r>0 ? Surface.Cylinder : Surface.Plane, Inside=r>0, Radius=r,
                Origin=new[]{0.0,0.0,low}, Axis=new[]{0.0,0.0,1.0},
                Low=new[]{-r,-r,low}, High=new[]{r,r,high} };
        }

        static List<Surface> Adapter(string name)
        {
            var skin=Face(name,6,.4375,-.5,.5,80,81);
            skin.Inside=false;
            return new List<Surface> {
                Face(name,1,0,-.5,-.5,10,80),
                Face(name,2,.255,-.5,-.25,10,11),
                Face(name,3,0,-.25,-.25,11,12),
                Face(name,4,.200,-.25,.5,12,13),
                Face(name,5,0,.5,.5,13,81),skin
            };
        }

        public static void Run()
        {
            // A #4 SAE entrance with an unpainted tap, a colored continuation
            // and a stepped fitting. The other end of the line is left open.
            var port=new List<Surface> {
                Face("plate",1,0,0,0,10,20,30),
                Face("plate",2,.838,0,.03,10,11),
                Face("plate",3,0,.03,.03,11,12),
                Face("plate",4,0,.03,.11,12,13),
                Face("plate",5,.3834,.11,.60,13,14),
                Face("plate",6,0,.60,.60,14,15),
                Face("plate",7,.20,.60,1,15,16),
                Face("plate",8,0,1,1,16,21,31)
            };
            port[3].Kind=Surface.Cone;
            port[4].Thread="7/16-20 UNF";
            port[6].Color="Azure";
            var parts=new Dictionary<string,List<Surface>> { {"plate",port} };
            var locations=new[] {"plate","line","adapter","duplicate"}.ToDictionary(name=>name,
                name=>new ScanLocation { Selection=name, Part=name+".par", Placement=new Pose() });
            var wall=Face("line",2,.180,-1.5,-.5,10,11);
            wall.Color="Azure";
            var inlet=new ExternalEnd { Face=wall, Point=new V(0,0,-.5), Inward=new V(0,0,-1), Outside=.125 };
            var line=new ExternalTube { Name="line", Color=wall.Color, Location=locations["line"],
                Faces=new List<Surface>{wall}, Ends=new List<ExternalEnd>{inlet,
                    new ExternalEnd { Face=wall, Point=new V(0,0,-1.5), Inward=new V(0,0,1), Outside=.125 }} };
            var data=new ExternalInventory();
            data.Tubes.Add(line);
            data.Candidates.Add("adapter");
            data.Extra["adapter"]=Adapter("adapter");
            FittingThreadTests.Run(parts,locations,data);
            Func<ExternalInventory,List<IntegrityFinding>> scan=external=>TraceEngine.CheckAssembly(
                parts,locations,null,null,null,requireColors:true,includeHardware:false,external:external);
            var off=scan(null).Single(r=>r.Check=="Trace");
            Require(off.Members.All(f=>f.Selection=="plate"),"External geometry entered an internal-only trace.");
            var rows=scan(data);
            var trace=rows.Single(r=>r.Check=="Trace");
            Require(trace.Members.Contains(wall) && trace.Members.Contains(port[6]) &&
                trace.Members.Contains(data.Extra["adapter"][3]) && trace.Circuit=="Azure" &&
                rows.Count(r=>r.Check=="Connection" && r.Status=="Matched")==2,
                "The socket and inserted stem must join a single colored circuit through an unpainted fitting.");
            Require(rows.Any(r=>r.First==wall && r.Check=="Connection" && r.Status=="Review" &&
                Math.Abs(r.Focus.Z+1.5)<1e-6),"The open end must point to the correct end of a straight tube.");
            foreach (var name in new[]{"Green","Red","Azure"})
            {
                wall.Color=line.Color=name+" (dull)";
                foreach (var passage in new[]{name,name+" plastic"})
                {
                    port[6].Color=passage;
                    trace=scan(data).Single(r=>r.Check=="Trace");
                    Require(trace.Status=="Error" && trace.Detail.Contains("cross-feed") &&
                        CombinedScan.Includes(trace,line.Color) && CombinedScan.Includes(trace,passage) &&
                        Advice.Groups(new[]{trace},new Finding[0]).Single().Key=="cross.fix",
                        "Different finishes on the same path must flag a cross-feed.");
                }
                port[6].Color=line.Color;
                trace=scan(data).Single(r=>r.Check=="Trace");
                Require(trace.Circuit==line.Color && !CombinedScan.Includes(trace,name) &&
                    !trace.Detail.Contains("cross-feed"),"The matching finish must stay a separate circuit.");
            }
            port[6].Color="Azure";
            wall.Color=line.Color="Orange";
            trace=scan(data).Single(r=>r.Check=="Trace");
            Require(trace.Status=="Error" && trace.Circuit.Contains("Azure") && trace.Circuit.Contains("Orange"),
                "A tube of the wrong circuit color must report a possible cross-feed.");
            wall.Color=line.Color="";
            try { scan(data); throw new Exception("An unpainted tube did not require color confirmation."); }
            catch (CircuitColorException e)
            {
                Require(e.Missing.Single()==wall,"Only the unpainted line should require confirmation.");
            }
            wall.Color=line.Color="Azure";
            Action<string> separate=reason=>{
                var result=scan(data);
                Require(result.Count(r=>r.Check=="Trace")==2 && result.Any(r=>r.First==wall &&
                    r.Check=="Connection" && r.Status=="Review" && Math.Abs(r.Focus.Z+.5)<1e-6),reason);
            };
            inlet.Inward=new V(0,0,1);
            separate("A reversed tube end joined a socket.");
            inlet.Inward=new V(0,0,-1);
            inlet.Point=new V(.003,0,-.5);
            separate("An offset tube joined an adapter by color alone.");
            inlet.Point=new V(0,0,-.5);
            inlet.Outside=.137;
            separate("An oversized tube fit inside a smaller socket.");
            inlet.Outside=.125;
            data.Candidates.Add("duplicate");
            data.Extra["duplicate"]=Adapter("duplicate");
            separate("Two equally aligned sockets must not resolve by their enumeration order.");
            Console.WriteLine("PASS external line scope, matched fittings, color, open ends, direction, offset, diameter and ambiguous mates.");
        }
    }
}
