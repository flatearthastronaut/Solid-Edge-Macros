using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class SaePlugTests
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // Reduced test assembly geometry. Local +Y points into the plate.
        // Keep the occurrence transforms independent of the checker and
        // omit the library filename from the occurrence's display name.
        static Hardware Installed(string file, double y, int orientation)
        {
            var pose = new Pose { Offset=new V(2,y,1) };
            if (orientation == 0)
            {
                pose.X = new V(-1,0,0);
                pose.Y = new V(0,-1,0);
            }
            else
            {
                pose.Y = new V(0,0,-orientation);
                pose.Z = new V(0,orientation,0);
            }
            return new Hardware { Name="Closure:1", Family=Hardware.Identify(file), Pose=pose };
        }

        static Surface Face(int id, int kind, double diameter, double y0, double y1, params int[] edges)
        {
            double r=diameter/2;
            return new Surface { Id=id, Kind=kind, Feature="Port", Edges=edges,
                Origin=new[] {2.0,y0,1.0}, Axis=new[] {0.0,1.0,0.0}, Radius=r,
                Low=new[] {2-r,y0,1-r}, High=new[] {2+r,y1,1+r} };
        }

        static List<Surface> Port(double spot, double land, double tap, string thread,
            double depth, bool shared=false)
        {
            bool legacy = land == 0;
            var faces = new List<Surface> {
                Face(1,Surface.Plane,0,0,0,10,20,30),
                Face(2,Surface.Cylinder,spot,0,depth,10,11),
                Face(3,Surface.Plane,0,depth,depth,shared ? new[] {11,12,31} : new[] {11,12}),
                Face(4,Surface.Cone,0,depth,depth+.070,12,13)
            };
            if (!legacy)
            {
                faces.Add(Face(5,Surface.Cylinder,land,depth+.070,depth+.071,13,14));
                faces.Add(Face(6,Surface.Cone,0,depth+.071,depth+.10,14,15));
            }
            faces.Add(Face(7,Surface.Cylinder,tap,depth+(legacy ? .070 : .10),.60,legacy ? 13 : 15,16));
            faces[1].Color = faces.Last().Color = "Green";
            faces.Last().Thread = thread;
            return faces;
        }

        static IntegrityFinding Check(List<Surface> plate, params Hardware[] components)
        {
            var data = new Inventory();
            data.Parts.AddRange(components);
            return TraceEngine.Check(plate,data).Single(r => r.Check != "Trace");
        }

        static void Size(string family, Hardware plug, double spot, double land,
            double drill, double minor, string thread)
        {
            var plate = Port(spot,land,drill,thread,.130);
            var hit = Check(plate,plug);
            Require(hit.Check == family+" plug" && hit.Status=="Matched" &&
                (hit.Focus-new V(2,.130,1)).Length < 1e-7, family+" modern port and model datum");
            Require(Check(plate).Status=="Error",family+" missing hardware");
            // The shoulder follows the actual floor, even at a different
            // depth and with a single entrance taper and internal minor.
            var legacy = Port(spot,0,minor,thread,.052);
            plug.Pose.Offset += new V(0,-.078,0);
            Require(Check(legacy,plug).Status=="Matched",family+" legacy port");
            plug.Pose.Offset += new V(0,.078,0);
            Require(Check(legacy,plug).Status=="Error",family+" incorrect depth");
            plug.Pose.Offset += new V(.004,0,0);
            Require(Check(plate,plug).Status=="Error",family+" off axis");
            plug.Pose.Offset += new V(-.004,0,0);
            // Reverse around the actual bearing face. Its position still
            // matches exactly, so only a directed axis check can catch this.
            plug.Pose.Offset = new V(2,.260-plug.Pose.Offset.Y,1);
            plug.Pose.Y *= -1;
            plug.Pose.Z *= -1;
            Require(Check(plate,plug).Detail.Contains("reversed"),family+" reversed axis");
        }

        public static void Run()
        {
            Size("SAE #2",Installed("2_HP5ON-S_1.par:1",.040,1),.682,.327,.272,.2674,"5/16-24 UNF");
            Size("SAE #2",Installed("SAE PLUG-2.par:1",.130,-1),.682,.327,.272,.2674,"5/16-24 UNF");
            Size("SAE #4",Installed("SAE PLUG-4.par:1",.130,-1),.838,.4475,.3906,.3834,"7/16-20 UNF");
            Size("SAE #6",Installed("SAE PLUG-6.par:1",.130,-1),.979,.5748,.5156,.5024,"9/16-18 UNF");
            Size("SAE #8",Installed("sae plug-8.par:1",.580,0),1.181,.7616,.6875,.6823,"3/4-16 UNF");
            Size("SAE #10",Installed("SAE PLUG-10.par:1",.635,0),1.339,.888,.8125,.7977,"7/8-14 UNF");

            var large = Port(1.339,.888,.8125,"7/8-14 UNF",.130,true);
            var ten = Installed("SAE PLUG-10.par",.635,0);
            var eight = Installed("SAE PLUG-8.par",.580,0);
            Require(Check(large,ten).Status=="Matched","Shared #10 spotface");
            Require(Check(large,eight).Detail.Contains("Wrong plug"),"Different bearing offsets at one seat");
            Require(Check(large,eight,ten).Detail.Contains("Multiple plugs"),"Duplicate bearing faces");
            Require(Check(large,Installed("SAE PLUG-10 COPY.par",.635,0)).Status=="Error",
                "Do not accept an unknown hardware model");
            Require(Check(large,Installed("4 C5BU-S (detailed).par",.130,-1)).Status=="Error",
                "A #4 fitting cannot close a #10 port");
            large[4].Thread = "3/4-16 UNF";
            Require(Check(large,ten).Status=="Review","Conflicting land and tap descriptions");
            var early=TraceEngine.CheckAssembly(new Dictionary<string,List<Surface>> {{"plate",large}},
                new Dictionary<string,ScanLocation> {{"plate",new ScanLocation {Placement=new Pose()}}},
                null,null,null,includeHardware:false);
            Require(early.Any(r=>r.Check=="Port" && r.Status=="Review") && !early.Any(CombinedScan.IsPlug),
                "Circuit-only must retain the thread conflict without checking for an installed plug.");
            var measured = TraceEngine.ClearanceFaces(Port(1.339,.888,.8125,"7/8-14 UNF",.130),null);
            Require(measured.Select(f => f.Id).SequenceEqual(new[] {1,7}),"Retain #10 tap under dry entrance");
            Console.WriteLine("PASS SAE #2 through #10 plug models, bearing faces, axes and conflicting hardware.");
        }
    }
}
