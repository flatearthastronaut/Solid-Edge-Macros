using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // Each specimen is one stepped bore and a nearby hole on a common
    // mounting plane. Face IDs and feature names repeat across occurrences.
    internal static class CounterboreTests
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static Surface Face(int id,int kind,double diameter,double z0,double z1,params int[] edges)
        {
            double x=id==5 ? .36 : 0, r=diameter/2;
            return new Surface {Id=id,Kind=kind,Feature="Pattern",Selection="Plate:1",
                Radius=r,Low=new[]{x-r,-r,z0},High=new[]{x+r,r,z1},Origin=new[]{x,0.0,z0},
                Axis=new[]{0.0,0.0,1.0},Edges=edges};
        }

        static List<Surface> Recess(double diameter,double depth=.052)
        {
            // The solver can visit the drill first in either mode. The full
            // solution must still find a closer edge on the shallow step.
            var faces=new List<Surface> {
                Face(1,Surface.Plane,4,0,0,10,20,30),
                Face(4,Surface.Cylinder,.250,depth,1,12,13),
                Face(2,Surface.Cylinder,diameter,0,depth,10,11),
                Face(3,Surface.Plane,diameter,depth,depth,11,12),
                Face(5,Surface.Cylinder,.100,0,1,20)
            };
            faces[2].Color="Red";
            return faces;
        }

        static CombinedScan.LocalPart Measure(List<Surface> faces)
        {
            var part=new CombinedScan.LocalPart {Faces=faces};
            var calls=new HashSet<Tuple<int,int>>();
            int completed=0,total=0;
            part.Measure(new Targets(.5,.5),(a,b)=>{
                int seat=a==5 ? b : a;
                if (!calls.Add(Tuple.Create(Math.Min(a,b),Math.Max(a,b)))) return .001;
                return seat==4 ? .185 : seat==6 ? .140 : .090;
            },()=>false,p=>{
                Require(p.Completed>=completed && (total==0 || p.Total==total),"Progress restarted for the second set.");
                completed=p.Completed;
                total=p.Total;
            });
            Require(total>0 && completed==total,"Incomplete clearance progress.");
            return part;
        }

        static void CheckSeal()
        {
            var faces=Recess(.440);
            var feed=faces[1];
            var part=Measure(faces);
            var drilled=part.Pairs.Single();
            Require(drilled.First==feed && drilled.FirstFaces.Single()==feed && drilled.Gap==.185 &&
                feed.Circuit=="" && feed.ClearanceCircuit=="Red","Painted seat lost its feed or changed the original trace.");
            Require(part.WithCounterbores.Single().Gap==.090 && part.WithCounterbores.Single().First.Id==2,
                "The optional seat was not measured independently, or a native measurement ran twice.");
            var limits=new Targets(.250,.125);
            var scan=new CombinedScan { Measurements=part.Pairs,WithCounterbores=part.WithCounterbores,
                Envelope=ClearanceResults.Envelope(limits) };
            Require(scan.At(limits).Configured().Count==0 && scan.At(limits,false).Configured().Single().Gap==.090 &&
                scan.At(limits,true).Below(250).Single().Gap==.185 && scan.At(limits,false).Below(125).Single().Gap==.090,
                "Typed limits and the temporary slider must select the same set of measurements.");
            Require(!ClearanceResults.Members(scan.At(limits).Below(250)).Any(f=>f.Id==2 || f.Id==3),
                "An excluded wall or shoulder would remain highlighted.");

            var traced=faces.Select(f=>f.ForOccurrence("Plate:2")).ToList();
            var repeated=part.CopyFor("Plate:2",()=>false,traced);
            Require(repeated.Pairs.Single().First==traced[1] && repeated.WithCounterbores.Single().First==traced[2] &&
                ClearanceResults.Members(repeated.WithCounterbores).All(traced.Contains) &&
                repeated.Pairs.Single().Second==traced[4],"A repeated solid points to another occurrence or a detached duplicate.");
        }

        static void CheckSmallSeal()
        {
            var faces=Recess(.250);
            var lip=faces[2];
            var feed=faces[1]=Face(4,Surface.Cylinder,.090,.052,1,12,13);
            lip.Inside=feed.Inside=true;
            // Keep the synthetic gaps above the bounding-box lower bounds
            // of both the smaller recess and its narrower feed.
            faces[4].Origin[0]=.260;
            faces[4].Low[0]=.210;
            faces[4].High[0]=.310;
            var part=Measure(faces);
            Require(part.Pairs.Single().FirstFaces.Single()==feed && part.Pairs.Single().Gap==.185 &&
                part.WithCounterbores.Single().First==lip && part.WithCounterbores.Single().Gap==.090,
                "Keep the drill behind a .250 face seal while excluding the recess and floor.");
            Require(CheckerWindow.GapSurface(feed)=="\u00d8"+.09.ToString("0.000")+" in" &&
                CheckerWindow.GapSurface(lip)!=CheckerWindow.GapSurface(feed) &&
                CheckerWindow.GapSurface(faces[3])=="flat face","Preview must distinguish a drill wall from its seat.");
            lip.Color="";
            faces[4].Color="Blue";
            Require(Measure(faces).Pairs.Single().SecondFaces.Single()==feed,
                "The unpainted quarter-inch recess on the opposing side was still measured.");
            lip.High[2]=.060;
            Require(TraceEngine.ClearanceFaces(faces,null).Contains(lip),"Wrong-depth step was excluded.");
            lip.High[2]=.052;
            feed.Origin[0]=.020;
            Require(TraceEngine.ClearanceFaces(faces,null).Contains(lip),"Offset drill was accepted as a seat.");
            feed.Origin[0]=0;
            feed.Radius=lip.Radius;
            Require(TraceEngine.ClearanceFaces(faces,null).Contains(lip),"Equal diameter steps are not a recess.");
            faces[3].Edges=new[]{11};
            faces.Remove(feed);
            Require(TraceEngine.ClearanceFaces(faces,null).Contains(lip),"A blind .250 drill was excluded.");
        }

        static void CheckOtherSide()
        {
            var faces=Recess(.440);
            faces[2].Color="";
            faces[4].Color="Blue";
            // The unpainted recess and nearby circuit share an edge. There is
            // still a positive clearance between the two deeper drilled walls.
            faces[2].Edges=new[]{10,11,22};
            faces[4].Edges=new[]{20,22};
            var part=Measure(faces);
            var drilled=part.Pairs.Single();
            Require(drilled.First==faces[4] && drilled.Second==faces[1] && drilled.Gap==.185 &&
                part.WithCounterbores.Single().Status=="Contact","Missed the drill behind a contact on the second bore.");
            faces[1].Color="Blue";
            part=Measure(faces);
            Require(part.Pairs.Count==0 && part.WithCounterbores.Count==0,"A same-circuit pair survived the optional filter.");
        }

        static void CheckSae()
        {
            var faces=Recess(.682,.030);
            var tap=faces[1]=Face(4,Surface.Cylinder,.2674,.106,.75,13,14);
            tap.Thread="5/16-24 UNF";
            faces.Add(Face(6,Surface.Cone,.358,.030,.106,12,13));
            var part=Measure(faces);
            Require(part.Pairs.Single().FirstFaces.Single()==tap && part.Pairs.Single().Gap==.185 &&
                part.WithCounterbores.Single().Gap==.090 &&
                part.WithCounterbores.Single().FirstFaces.Contains(faces[2]),"The SAE option must keep the tap and restore the entrance on demand.");
            tap.Thread="1/4-20 UNC";
            Require(TraceEngine.ClearanceFaces(faces,null).Count==faces.Count && !faces[2].ClearanceTapId.HasValue,
                "An uncertain SAE entrance must stay in the comparisons.");

            // An unpainted collar on a shared deck can be interrupted by a
            // third outer face. It still belongs to exactly one port axis.
            tap.Thread="5/16-24 UNF";
            tap.Color="Red";
            faces[2].Color="";
            faces[2].Edges=new[]{10,11,22};
            faces[3].Edges=new[]{11,12,30};
            faces.Add(Face(7,Surface.Plane,3,0,0,22,23,24));
            part=Measure(faces);
            Require(part.Pairs.Single().First==tap && part.WithCounterbores.Single().First==faces[2],
                "A shared SAE collar was lost, duplicated or compared with its own tap.");
        }

        public static void Run()
        {
            CheckSeal();
            CheckSmallSeal();
            CheckOtherSide();
            CheckSae();
            foreach(double d in new[]{.375,.380,.4375,.438,.440,.500,.625,.630})
            {
                var faces=Recess(d);
                Require(TraceEngine.ClearanceFaces(faces,null).Select(f=>f.Id).SequenceEqual(new[]{1,4,5}) &&
                    TraceEngine.ClearanceFaces(faces,null,false).SequenceEqual(faces),"Unexpected face seal classification for "+d);
                var altered=Recess(d,.060);
                Require(TraceEngine.ClearanceFaces(altered,null).SequenceEqual(altered),
                    "A wrong-depth counterbore was excluded at "+d);
            }
            foreach(var ordinary in new[]{Recess(.377),Recess(.390),Recess(.439),Recess(.628),Recess(.250)})
                Require(TraceEngine.ClearanceFaces(ordinary,null).SequenceEqual(ordinary),"An ordinary counterbore was excluded.");
            var cap=Recess(.440);
            cap[3].Edges=new[]{11};
            cap.RemoveAt(1);
            var blind=Measure(cap);
            Require(blind.Pairs.Count==0 && blind.WithCounterbores.Count==1,"A blind block-off needs no drilled clearance or color prompt.");
            Console.WriteLine("PASS optional seal and SAE recesses, both sides, retained drills, contacts, repeated occurrences and cached slider results.");
        }
    }
}
