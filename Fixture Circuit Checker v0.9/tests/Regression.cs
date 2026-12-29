using System;
using System.Linq;
using System.Collections.Generic;

namespace FixtureChecker
{
    internal static class Regression
    {
        static void Require(bool ok, string note)
        {
            if (!ok) throw new Exception(note);
        }

        static Surface Face(int id, double d, double low, double high, params int[] edges)
        {
            return new Surface { Id=id, Feature="Bore", Kind=d > 0 ? Surface.Cylinder : Surface.Plane,
                Radius=d/2, Low=new[] {-d/2,-d/2,low}, High=new[] {d/2,d/2,high},
                Origin=new[] {0.0,0.0,low}, Axis=new[] {0.0,0.0,1.0}, Edges=edges };
        }

        static IntegrityFinding One(List<Surface> plate, Inventory hardware, string test)
        {
            return TraceEngine.Check(plate,hardware).Single(x => x.Check == test);
        }

        public static void Run()
        {
            // A common deck is not a common hydraulic path. Even a disconnected
            // group painted the same shade must still appear as a separate trace.
            var deck = Face(1,0,0,0,100,200,300);
            var first = Face(2,.1875,0,1,100,101);
            var second = Face(3,.1875,0,1,200,201);
            first.Color = second.Color = "Red";
            var list = new List<Surface> { deck, first, second };
            var traces = TraceEngine.Check(list,null).Where(x => x.Check == "Trace").ToList();
            Require(traces.Count == 2 && traces.All(x => x.Status == "Review"),"Split same-color bores");
            second.Color = "Green";
            list.Add(Face(4,.1,0,1,101,201));
            Require(One(list,null,"Trace").Status == "Error","Mixed colors through a bare connecting drill");
            bool stopped = false;
            try { TraceEngine.Check(list,null,() => true); }
            catch (OperationCanceledException) { stopped = true; }
            Require(stopped,"Cancellation");
            Plugs(deck);
            O_Rings(deck,first);
            Console.WriteLine("PASS graph splits, cross-feed, cancellation, ports, plugs and gland matching.");
        }

        static void Plugs(Surface deck)
        {
            var seat = Face(2,.682,0,.133,100,101);
            seat.Color = "Red";
            var floor = Face(3,0,.133,.133,101,102);
            var cone = Face(4,0,.133,.193,102,103);
            cone.Kind = Surface.Cone;
            var tap = Face(5,.2674,.193,.8,103);
            tap.Thread = "5/16-24 UNF";
            var bore = new List<Surface> { deck, seat, floor, cone, tap };
            var data = new Inventory();
            string check = "SAE #2 plug";
            Require(One(bore,null,check).Status == "Review","A part cannot prove absence");
            Require(One(bore,data,check).Status == "Error","Absent plug");
            var plug = new Hardware { Name="SAE PLUG-2.par:2", Family="SAE #2",
                Pose=new Pose { Offset=new V(0,0,.133), Z=new V(0,0,-1) } };
            data.Parts.Add(plug);
            Require(One(bore,data,check).Status == "Matched","Variable spotface depth");
            var trace = One(bore,data,"Trace");
            Require(trace.Status=="Error" && trace.DeadEnd && trace.Detail.Contains("plugged"),
                "A good plug in a blind passage must still produce a dead end.");
            Require(!One(bore,null,"Trace").DeadEnd,"Standalone part has no installed hardware evidence.");
            plug.InvalidPlugBody=true;
            Require(One(bore,data,check).Status=="Matched" && One(bore,data,"Component").Status=="Review",
                "Keep placement distinct from an invalid imported solid.");
            plug.InvalidPlugBody=false;
            plug.Family = "SAE #4";
            Require(One(bore,data,check).Status == "Error","Wrong plug size");
            Require(!One(bore,data,"Trace").Detail.Contains("plugged"),"Unverified plug reported as installed.");
            plug.Family = "SAE #2";
            plug.Problem = "missing file link";
            Require(One(bore,data,check).Status == "Error","Unresolved plug");
            plug.Problem = null;
            plug.Pose.Offset = new V(0,0,.14);
            Require(One(bore,data,check).Status == "Error","Offset with no proof of engagement");
            var stem=Face(42,.3125,-.30,0,51,52);
            plug.Bores.Add(stem);
            var depth=One(bore,data,check);
            Require(depth.Status=="Review" && depth.PlugDepthReview && depth.Detail.Contains("inward"),
                "A centered SAE stem still in the tap needs a seating warning.");
            plug.Bores.Clear();
            plug.Pose.Offset = new V(0,0,.133);
            plug.Pose.Z = new V(0,0,1);
            Require(One(bore,data,check).Status == "Error","Reversed plug");
            tap.Thread = "5/16-18 UNC";
            Require(One(bore,data,"Port").Status == "Review","Conflicting thread");

            seat = Face(2,.238,0,.3,100,102);
            seat.Counterdrill=true;
            seat.Color="Blue";
            var cv = new List<Surface> { deck,seat,cone,Face(5,.125,.32,.8,103) };
            plug.Family="Koenig 6 mm";
            plug.Pose.Offset = new V(0,0,.3+.3/25.4);
            plug.Pose.X = new V(0,0,-1);
            Require(One(cv,data,"Koenig 6 mm plug").Status == "Matched","Variable counterdrill depth");
            seat.Counterdrill=false;
            Require(One(cv,data,"Koenig 6 mm plug").Detail.Contains("Native type unavailable"),"Copied seat with matching hardware");
            seat.NativeHole=true;
            Require(One(cv,data,"Open end").Status=="Review","No CV match on an ordinary drill");
        }

        static void O_Rings(Surface deck, Surface first)
        {
            var plate = new List<Surface> {deck,first};
            var data = new Inventory();
            var pose = new Pose { Z=new V(0,0,-1), Y=new V(0,-1,0) };
            var spacer = new Hardware { Family="Transfer",Name="clamp spacer:1",Pose=pose };
            spacer.Bores.Add(Face(17,.375,0,.052));
            spacer.Bores.Add(Face(18,.094,.052,.9));
            data.Parts.Add(spacer);
            Require(One(plate,data,"O-ring").Status=="Error","Missing ring");
            spacer.Bores[0]=Face(17,.380,0,.052);
            Require(One(plate,data,"O-ring").Status=="Error","Rounded 3/8 recess hid a missing seal");
            var ring = new Hardware { Family="P4300",Name="O-RING 375 OD P4300.par:7",
                Pose=new Pose {Offset=new V(0,0,-.052)}, Center=new V(0,0,-.026) };
            data.Parts.Add(ring);
            Require(One(plate,data,"O-ring").Status=="Matched","Rounded 3/8 recess lost its ring family");
            spacer.Bores[0]=Face(17,.375,0,.052);
            Require(One(plate,data,"O-ring").Status=="Matched","Complete ring");
            ring.Problem="missing file link";
            Require(One(plate,data,"O-ring").Status=="Error","Ghost ring");
            ring.Problem=null;
            ring.Center = new V(.02,0,-.026);
            Require(One(plate,data,"O-ring").Status=="Error","Offset ring");
            ring.Center = new V(0,0,-.026);
            ring.Family="Other ring";
            Require(One(plate,data,"O-ring").Status=="Error","Wrong size");
            ring.Family="P4300";
            var duplicate=Face(3,.1875,0,1,200,201);
            duplicate.Color="Green";
            plate.Add(duplicate);
            Require(TraceEngine.Check(plate,data).Count(x => x.Check=="O-ring" && x.Status=="Matched")==1,
                "Cannot reuse one ring for two requirements");
        }
    }
}
