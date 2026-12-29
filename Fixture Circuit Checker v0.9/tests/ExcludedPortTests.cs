using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class ExcludedPortTests
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static Surface Face(string name,int id,double dia,double z1,double z2,params int[] edges)
        {
            double r=dia>0 ? dia/2 : 1;
            return new Surface { Selection=name, Feature="Bore", Id=id, Edges=edges, Inside=dia>0,
                Kind=dia>0 ? Surface.Cylinder : Surface.Plane, Radius=dia/2, Axis=new[]{0.0,0,1},
                Origin=new[]{0.0,0,z1}, Low=new[]{-r,-r,z1}, High=new[]{r,r,z2} };
        }

        static Pose Installed(double y)
        {
            return new Pose { Offset=new V(3,y,2), X=new V(0,1,0), Y=new V(0,0,1), Z=new V(1,0,0) };
        }

        public static void Run()
        {
            // Both components are rotated. The vendor's bore has its own
            // unrelated finish and a closed bottom in the supplied model.
            var feed=Face("plate",4,.090,-1,-.052,3,4);
            feed.Color="Violet";
            var seat=Face("plate",2,.250,-.052,0,1,2);
            var plate=new List<Surface>{Face("plate",1,0,0,0,1,20,21),seat,
                Face("plate",3,0,-.052,-.052,2,3),feed};
            var parts=new Dictionary<string,List<Surface>> {{"plate",plate}};
            var locations=new Dictionary<string,ScanLocation> {
                {"plate",new ScanLocation {Selection="plate",Placement=Installed(5)}} };
            const string name="Module:2 / Receiver:1";
            var where=new ScanLocation { Selection=name,Placement=Installed(5),ExcludedMate=true };
            var deck=Face(name,1,0,0,0,10,20,21);
            var port=Face(name,2,.080,0,.3,10,11);
            port.Color="Red";
            var mate=new List<Surface> {deck,port,Face(name,3,0,.3,.3,11)};
            var candidates=new List<Tuple<ScanLocation,List<Surface>>> {Tuple.Create(where,mate)};
            var hw=new Inventory();
            int reads=0;
            Func<bool,List<IntegrityFinding>> run=full=>TraceEngine.CheckAssembly(parts,locations,full?hw:null,
                null,null,requireColors:true,includeHardware:full,readExcluded:points=>{
                    ++reads;
                    Require((points.Single()-where.Placement.Offset).Length<.1,"Expected a world-space seal target.");
                    return candidates;
                });
            var rows=run(false);
            var trace=rows.Single(r=>r.Check=="Trace");
            Require(rows.Single(r=>r.Check=="Connection").Status=="Matched" &&
                !rows.Any(r=>r.Check=="O-ring") && trace.Circuit=="Violet" &&
                trace.Members.All(s=>s.Selection=="plate"),"The mating part leaked into geometry or color checks.");
            var missing=run(true).Single(r=>r.Check=="O-ring");
            Require(missing.Status=="Error" && missing.Against==port && missing.Detail.Contains("Missing O-ring"),
                "An aligned excluded port hid a missing O-ring.");
            hw.Parts.Add(new Hardware {Family="Other ring",Name="seal",FileName="O-RING 250 OD.par",
                Pose=Installed(5),Center=new V(3-.026,5,2),LocalRingSpan=new V(.250,.250,.052)});
            rows=run(true);
            Require(rows.Single(r=>r.Check=="O-ring").Status=="Matched" &&
                rows.Single(r=>r.Check=="Connection").Against==port &&
                !rows.Any(r=>r.MissingMate || r.Check=="Open end"),"An aligned excluded port did not resolve.");

            Action reject=()=>Require(!run(true).Any(r=>r.Check=="Connection" && r.Status=="Matched"),
                "An unsupported, competing or offset opening was accepted.");
            where.Placement=Installed(5.003);
            reject();
            hw.Parts.Clear();
            Require(run(true).Any(r=>r.Check=="O-ring" && r.Status=="Error"),
                "A misaligned port masked a missing ring.");
            where.Placement=Installed(5);
            where.ExcludedMate=false;
            reject();
            where.ExcludedMate=true;
            port.Inside=false;
            reject();
            port.Inside=true;
            deck.Edges[0]=12;
            reject();
            deck.Edges[0]=10;
            port.Low[2]=.02;
            reject();
            port.Low[2]=-.3;
            port.High[2]=0;
            reject();
            port.Low[2]=0;
            port.High[2]=.3;
            mate[1]=Face(name,2,.125,0,.3,10,11);
            Require(run(true).Any(r=>r.Check=="Connection" && r.Status=="Review"),
                "An oversized opening must remain a review.");
            mate[1]=port;
            plate[1]=Face("plate",2,.375,-.052,0,1,2);
            Require(run(false).Any(r=>r.Check=="Connection" && r.Status=="Matched"),
                "The visible port rule should also support other recognized seat sizes.");
            plate[1]=seat;
            candidates.Add(Tuple.Create(new ScanLocation {Placement=Installed(5),Selection="copy",ExcludedMate=true},
                mate.Select(s=>s.ForOccurrence("copy")).ToList()));
            reject();
            candidates.Clear();
            Require(run(true).Any(r=>r.MissingMate),"A ring alone cannot prove a matching port.");
            reads=0;
            seat.Low[2]=-.06;
            run(false);
            Require(reads==0,"Ordinary holes must not trigger a supplemental parts scan.");
            Console.WriteLine("PASS visible excluded port, no internal tracing, missing ring, offset, ambiguous and absent mates.");
        }
    }
}
