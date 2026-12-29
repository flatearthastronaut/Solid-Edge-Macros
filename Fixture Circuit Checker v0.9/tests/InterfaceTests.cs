using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class InterfaceTests
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new Exception(reason);
        }

        static Surface Wall(string part, int id, double diameter, double bottom, double top, params int[] edges)
        {
            double r = diameter/2;
            return new Surface { Selection=part, Id=id, Color=diameter>0 ? "Cyan" : "",
                Feature="Drilling", Edges=edges, Radius=r, Axis=new[]{0.0,0.0,1.0},
                Origin=new[]{0.0,0.0,bottom}, Kind=r>0 ? Surface.Cylinder : Surface.Plane,
                Low=new[]{-r,-r,bottom}, High=new[]{r,r,top} };
        }

        // Model an imported clamp with a decorative finish on a mounting
        // bore that aligns with an ordinary screw hole through the spacer.
        // The other opening is the supplier's two-piece hydraulic inlet.
        static void ClampEndpoints()
        {
            var port=Wall("support",2,.094,0,1,10,11);
            port.Color="Yellow";
            var screw=Wall("support",3,.260,0,1,20,21);
            screw.Color="";
            var inlet=Wall("actuator",2,.438,0,.105,10,11);
            var feed=Wall("actuator",3,.125,.005,.418,40,41);
            var mount=Wall("actuator",4,.281,0,.75,20,21);
            mount.Color="Chrome";
            foreach (var f in new[]{screw,mount})
            {
                f.Origin[0]+=.45;
                f.Low[0]+=.45;
                f.High[0]+=.45;
            }
            var bodies=new Dictionary<string,List<Surface>> {
                {"actuator",new List<Surface> {Wall("actuator",1,0,0,0,10,20,30),inlet,feed,mount}},
                {"support",new List<Surface> {Wall("support",1,0,0,0,10,20,30),port,screw,
                    Wall("support",4,0,1,1,11,21,31)}}
            };
            var locations=new Dictionary<string,ScanLocation> {
                {"support",new ScanLocation { Selection="support", Placement=new Pose() }},
                {"actuator",new ScanLocation { Selection="actuator", Part="14-6209-01-L.par",
                    Placement=new Pose { Offset=new V(0,0,1) }}}
            };
            Func<List<IntegrityFinding>> scan=()=>TraceEngine.CheckAssembly(bodies,locations,null,null,null,
                requireColors:true,includeHardware:false);
            var rows=scan();
            var trace=rows.Single(r=>r.Check=="Trace");
            Require(trace.Circuit=="Yellow" && !trace.DeadEnd && trace.Detail.Contains("1 joint") &&
                new HashSet<Surface>(trace.Members).SetEquals(new[]{port,inlet,feed}) &&
                rows.Single(r=>r.Check=="Connection").Against==inlet,
                "Trace must stop at the verified clamp inlet and ignore supplier finishes.");
            // The same screw remains an obstacle if a real passage is close.
            var gap=Scan.Run(bodies["support"],new Targets(.3,.3),(x,y)=>.273,()=>false,p=>{}).Single();
            Require(gap.First==port && gap.Second==screw && gap.Other=="Other",
                "A fixture passage still needs clearance to a screw hole.");
            var joint=TraceEngine.CheckAssembly(bodies,locations,new Inventory(),null,null)
                .Single(r=>r.Check=="Connection");
            Require(joint.ClampSealReview && Advice.TabFor(joint)==1 &&
                Advice.Groups(new[]{joint},new Finding[0]).Single().Key=="clampSeal.review",
                "Only the seal needs review at an aligned clamp inlet.");
            feed.Low[2]=.015;
            rows=scan();
            Require(rows.Single(r=>r.Check=="Connection").Status=="Review" &&
                !rows.Single(r=>r.Check=="Trace").Members.Contains(feed),
                "A displaced internal feed must not prove an actuator connection.");
            feed.Low[2]=.005;
            locations["actuator"].Placement.Offset=new V(.01,0,1);
            Require(scan().Single(r=>r.Check=="Connection").Status=="Error",
                "An offset clamp must still flag misalignment.");
        }

        static void UnselectedMate()
        {
            var drill=Wall("base",2,.250,-1,0,10,11);
            drill.Inside=true;
            var plate=new List<Surface>{Wall("base",1,0,0,0,10,20,30),drill};
            var parts=new Dictionary<string,List<Surface>> {{"base",plate}};
            var poses=new Dictionary<string,ScanLocation> {{"base",new ScanLocation {Placement=new Pose()}}};
            var seat=Wall("mate",2,.500,0,.052,10,11);
            var feed=Wall("mate",4,.190,.052,1,12,13);
            seat.Inside=feed.Inside=true;
            seat.Color=feed.Color="";
            var mate=new List<Surface>{Wall("mate",1,0,0,0,10,20,30),seat,
                Wall("mate",3,0,.052,.052,11,12),feed,Wall("mate",5,0,1,1,13,21,31)};
            var where=new ScanLocation {Selection="mate",Placement=new Pose()};
            var hw=new Inventory();
            hw.SupportRanges.Add(new MateRange {Name="mate",Low=new V(-1,-1,0),High=new V(1,1,1)});
            hw.SupportRanges.Add(new MateRange {Name="far",Low=new V(1,1,1),High=new V(2,2,2)});
            Func<List<IntegrityFinding>> run=()=>TraceEngine.CheckAssembly(parts,poses,hw,null,null,
                requireColors:true,readMate:name=>{
                    Require(name!="far","Do not read a remote solid.");
                    return Tuple.Create(where,mate);
                });
            var rows=run();
            Require(rows.Single(r=>r.Check=="Connection" && r.Status=="Matched").Against==seat &&
                rows.Single(r=>r.Check=="O-ring").Detail.Contains("Missing O-ring") &&
                !rows.Single(r=>r.Check=="Trace").Members.Contains(feed),
                "A missing ring must fail without adding the mate to the color check or internal trace.");
            var ring=new Hardware {Name="seal",Family="P4300 500",Pose=new Pose {Offset=new V(0,0,.052)},
                Center=new V(0,0,.026)};
            hw.Parts.Add(ring);
            Require(run().Single(r=>r.Check=="O-ring").Status=="Matched","Mating seal was missed.");
            ring.Family="P4300 438";
            Require(run().Single(r=>r.Check=="O-ring").Status=="Error","Wrong mating seal passed.");
            ring.Family="P4300 500";
            feed.Origin[0]=.01;
            Require(run().Single(r=>r.Check=="Connection").Status=="Review","Offset feed was accepted.");
            feed.Origin[0]=0;
            where.Placement.Offset=new V(.003,0,0);
            Require(run().Single(r=>r.Check=="Connection").Status=="Error","Offset seat was accepted.");
            where.Placement.Offset=new V();
            seat.High[2]=.060;
            Require(run().Any(r=>r.Check=="Open end"),"A loose ring near an ordinary counterbore passed.");
            seat.High[2]=.052;
            hw.SupportRanges.Add(new MateRange {Name="duplicate",Low=new V(-1,-1,0),High=new V(1,1,1)});
            rows=run();
            Require(rows.Single(r=>r.Check=="Connection").Status=="Review" && !rows.Any(r=>r.Check=="O-ring"),
                "Two competing seats must not claim the same passage.");
            Console.WriteLine("PASS unselected face-seal port, feed, missing or wrong ring, offset and competing seats.");
        }

        static void ChamferedOutlet()
        {
            var bore=Wall("nose",1,.080,0,1,10,11);
            bore.Inside=true;
            var face=Wall("nose",2,0,1,1,11,12);
            var taper=Wall("nose",3,0,.85,1,12,13);
            taper.Kind=Surface.Cone;
            var outside=Wall("nose",4,.65,0,.85,13,14);
            outside.Color="";
            var shapes=new List<Surface>{bore,face,taper,outside};
            Func<Surface[]> trace=()=>TraceEngine.Check(shapes,null).Single(r=>r.Check=="Trace").Members;
            Require(trace().SequenceEqual(new[]{bore}),"The trace followed the outer chamfer at an annular outlet.");
            // A step with its taper on the other side leads farther into
            // the part. Do not break a genuine connection at this shoulder.
            taper.Low[2]=1;
            taper.High[2]=1.15;
            outside.Inside=true;
            outside.Low[2]=1.15;
            outside.High[2]=2;
            Require(trace().Contains(outside),"A two-edge internal step interrupted the trace.");
        }

        public static void Run()
        {
            ChamferedOutlet();
            UnselectedMate();
            ClampEndpoints();
            // Identical local IDs on independent, rotated occurrences.
            var origin = new V(3,2,10);
            var a = new Pose { X=new V(0,1,0), Y=new V(0,0,1), Z=new V(1,0,0), Offset=origin };
            var b = new Pose { X=new V(0,1,0), Y=new V(0,0,-1), Z=new V(-1,0,0), Offset=origin };
            var locations = new Dictionary<string,ScanLocation> {
                {"plate",new ScanLocation { Selection="plate",Placement=a }},
                {"manifold",new ScanLocation { Selection="manifold",Placement=b }}
            };
            var port = Wall("manifold",2,.25,0,1,10,11);
            var gland = Wall("plate",2,.440,0,.052,10,11);
            var bodies = new Dictionary<string,List<Surface>> {
                {"plate",new List<Surface> {Wall("plate",1,0,0,0,10,20,30),gland,
                    Wall("plate",3,0,.052,.052,11,12),Wall("plate",4,.25,.052,1,12,13)}},
                {"manifold",new List<Surface>{Wall("manifold",1,0,0,0,10,20,30),port}}
            };
            var hw = new Inventory();
            Func<List<IntegrityFinding>> check = () => TraceEngine.CheckAssembly(bodies,locations,hw,null,null);
            var rows = check();
            Require(rows.Count(x => x.Check=="Connection" && x.Status=="Matched")==1 &&
                rows.Single(x=>x.Check=="Trace").Members.Contains(port), "Opposed ports must join across transforms.");
            Require(rows.Single(x=>x.Check=="O-ring").Status=="Error","Missing joint ring must fail independently.");
            var ring = new Hardware {Family=Hardware.Identify("O-RING 438 OD P4300.par:4"),Name="Seal",
                Pose=new Pose { Z=a.Z, Offset=origin+a.Z*.052 },Center=origin+a.Z*.026 };
            hw.Parts.Add(ring);
            Require(check().Single(x=>x.Check=="O-ring").Status=="Matched","Inward ring axis and datum");
            foreach (double d in new[]{.4375,.438,.440,.625,.630})
            {
                gland.Radius=d/2;
                string family=d<.5 ? "P4300 438" : "P4300 625";
                ring.Family=family;
                Require(check().Single(x=>x.Check=="O-ring").Status=="Matched","Wrong seal family at "+d);
                ring.Family="P4300";
                Require(check().Single(x=>x.Check=="O-ring").Status=="Error","Wrong ring passed at "+d);
            }
            gland.Radius=.440/2;
            ring.Family="P4300 438";
            // A selected library part's unpainted bore must not compete
            // with the actual mate, and its ring must still be checked.
            var accessory = Wall("Seal",2,.25,0,.10,10,11);
            accessory.Color="";
            bodies["Seal"]=new List<Surface>{Wall("Seal",1,0,0,0,10,20,30),accessory};
            locations["Seal"]=new ScanLocation {Selection="Seal",Placement=b};
            port.Color="";
            var unpainted=check();
            try
            {
                TraceEngine.CheckAssembly(bodies,locations,hw,null,null,null,true);
                throw new Exception("An unpainted drill across the assembly interface was missed.");
            }
            catch (CircuitColorException e)
            {
                Require(e.Missing.Length==1 && e.Missing.Single()==port,"Color check mistook hardware for a mating drill.");
            }
            Require(unpainted.Single(x=>x.Check=="O-ring").Status=="Matched" &&
                unpainted.Single(x=>x.Check=="Trace").Members.Contains(port) &&
                !unpainted.Any(x=>x.Check=="Component"),"Unpainted mate or selected hardware confused a joint.");
            bodies.Remove("Seal");
            locations.Remove("Seal");
            port.Color="Cyan";
            ring.Problem="missing file link";
            Require(check().Single(x=>x.Check=="O-ring").Status=="Error","Broken link cannot satisfy a joint");
            ring.Problem=null;
            port.Color="Red";
            Require(check().Single(x=>x.Check=="Trace").Status=="Error","Different wet passage colors meet");
            port.Color="Cyan";
            b.Offset=origin+new V(0,.003,0);
            rows=check();
            Require(rows.Count(x=>x.Check=="Trace")==2 && rows.Any(x=>x.Check=="Connection" && x.Status=="Error"),
                "Offset mouths must stay separate despite identical face IDs and color.");
            b.Offset=origin+new V(0,3,0);
            rows=check();
            Require(rows.Count(x=>x.Check=="Trace")==2,"Remote instances cannot share edges.");
            Require(rows.Single(x=>x.MissingMate).First==gland && rows.Single(x=>x.Check=="O-ring").Status=="Matched" &&
                rows.Single(x=>x.Check=="Trace" && x.Members.Contains(gland)).DeadEnd,
                "A seated ring cannot seal a blind feed without an opposing component.");
            hw.Parts.Clear();
            rows=check();
            Require(rows.Any(x=>x.MissingMate) && rows.Single(x=>x.Check=="O-ring").Status=="Error",
                "An exposed, empty recess needs independent ring and mate errors.");
            hw.Parts.Add(ring);
            // Verify the two legacy models by file and actual dimensions.
            ring.FileName="O-RING 438 OD.par";
            ring.Family=Hardware.Identify(ring.FileName);
            ring.LocalRingSpan=new V(.4375,.4375,.052);
            Require(check().Single(x=>x.Check=="O-ring").Status=="Matched","Legacy ring in rotated pocket");
            ring.LocalRingSpan=new V(.5,.5,.052);
            Require(check().Single(x=>x.Check=="O-ring").Status=="Error","Incorrect OD on named ring");
            ring.FileName="O-RING .500 OD.par";
            ring.Family=Hardware.Identify(ring.FileName);
            Require(check().Single(x=>x.Check=="O-ring").Status=="Error","Wrong family in .440 recess");
            gland.Radius=.25;
            Require(check().Single(x=>x.Check=="O-ring").Status=="Matched","Legacy .500 ring");
            // A 30-degree spin of the .500 ring in 18722 makes its assembly
            // box .683 wide. The native size and placement checks are separate.
            var originalPose=ring.Pose;
            double c=Math.Sqrt(.75);
            ring.Pose=new Pose { X=new V(0,c,.5), Y=new V(0,-.5,c), Z=a.Z, Offset=originalPose.Offset };
            Require(check().Single(x=>x.Check=="O-ring").Status=="Matched","Rotated .500 ring with exact local size");
            ring.LocalRingSpan=null;
            Require(check().Single(x=>x.Check=="O-ring").Status=="Error","Legacy name alone cannot prove size");
            ring.LocalRingSpan=new V(.5,.49,.052);
            Require(check().Single(x=>x.Check=="O-ring").Status=="Error","Both local diameters must match");
            ring.LocalRingSpan=new V(.5,.5,.0625);
            Require(check().Single(x=>x.Check=="O-ring").Status=="Error","Wrong ring thickness");
            ring.LocalRingSpan=new V(.5,.5,.052);
            ring.Pose=new Pose { Offset=originalPose.Offset };
            Require(check().Single(x=>x.Check=="O-ring").Status=="Error","Correct dimensions cannot excuse tilt");
            ring.Pose=originalPose;
            gland.Radius=.22;
            ring.Family="P4300 438";
            ring.FileName=null;
            var cover = new MateRange {Name="cap",Low=origin-new V(1,.5,.5),High=origin+new V(0,.5,.5)};
            hw.Unselected.Add(cover);
            rows=check();
            Require(rows.Any(x=>x.Check=="Transfer" && x.Status=="Review" && x.Detail.Contains("cap")) &&
                !rows.Any(x=>x.MissingMate) && !rows.Single(x=>x.Check=="Trace" && x.Members.Contains(gland)).DeadEnd,
                "A possible unselected mate needs a review, never an error or a seal match.");
            cover.High=cover.High-new V(.01,0,0);
            Require(check().Any(x=>x.MissingMate),"A nearby part across a gap cannot back a ring.");
            cover.Low=origin-new V(0,.5,.5);
            cover.High=origin+new V(1,.5,.5);
            Require(check().Any(x=>x.MissingMate),"Stock on the drill side cannot oppose a seal.");
            hw.Unselected.Clear();
            hw.Warnings.Add("Incomplete inventory");
            Require(!check().Any(x=>x.MissingMate),"Incomplete inventory cannot prove an exposed seal.");
            hw.Warnings.Clear();
            var single=TraceEngine.Check(bodies["plate"],null);
            Require(!single.Any(x=>x.DeadEnd || x.MissingMate),"Stand-alone part cannot prove missing hardware.");
            b.Offset=origin;
            // With the mate selected, the trimmed planar face must actually
            // cover this position. The same rectangular range can hide a cut.
            var flat=Wall("manifold",60,0,0,0,50,51,52,53);
            flat.Low=new[]{-1.0,-1.0,0.0};
            flat.High=new[]{1.0,1.0,0.0};
            var original=bodies["manifold"];
            bodies["manifold"]=new List<Surface> {flat};
            rows=TraceEngine.CheckAssembly(bodies,locations,hw,null,null,(f,p,d)=>f==flat);
            Require(!rows.Any(x=>x.MissingMate) && rows.Any(x=>x.Check=="Block-off" &&
                x.Status=="Review" && x.Against==flat && x.BlockedJoint && Advice.TabFor(x)==0),
                "A flat backing must stay visible on the circuit tab during a full scan.");
            rows=TraceEngine.CheckAssembly(bodies,locations,hw,null,null,(f,p,d)=>false);
            Require(rows.Single(x=>x.MissingMate).First==gland,"Trimmed-away stock cannot back a seal.");
            bodies["manifold"]=original;
            bodies["plate"].RemoveAt(3);
            bodies["plate"][2].Edges=new[]{11};
            rows=check();
            var stop=rows.Single(x=>x.Check=="Block-off");
            Require(stop.Status=="Review" && stop.BlockedJoint && Advice.TabFor(stop)==0 &&
                !rows.Single(x=>x.Check=="Trace").Members.Contains(gland) &&
                rows.Single(x=>x.Check=="O-ring").Status=="Matched","Blind gland merged into a fluid path.");
            Require(ClearanceResults.Members(new[]{new Finding {Gap=0, FirstFaces=new[]{gland,gland},
                SecondFaces=new[]{port}}}).Length==2, "Face deduplication lost a repeated ID.");
            var zoom = SolidEdgeSource.TraceBounds(locations,new[]{gland,port});
            Require(Math.Abs(zoom.Center[0]/.0254-(origin.X+(.052-1)/2)) < .000001,"Assembly-space trace bounds");
            var local=new CombinedScan.LocalPart { Faces=bodies["plate"] };
            var first=local.Faces[0];
            local.Pairs.Add(new Finding {First=first,Second=gland,FirstFaces=new[]{first},SecondFaces=new[]{gland},Gap=.14});
            var copy=local.CopyFor("plate:2",()=>false);
            var pair=copy.Pairs.Single();
            Require(pair.First==copy.Faces[0] && pair.Second==copy.Faces[1] && pair.Gap==.14 &&
                pair.FirstFaces.Single()==pair.First && pair.SecondFaces.Single()==pair.Second &&
                pair.First!=first && pair.Second!=gland && copy.Faces.All(f=>f.Selection=="plate:2") &&
                first.Selection=="plate","Repeated geometry lost its instance-specific face references.");
            Console.WriteLine("PASS rotated joints, same IDs, mixed circuits, stops, seals, offsets and trace bounds.");
        }
    }
}
