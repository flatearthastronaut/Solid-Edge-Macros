using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;
using G = SolidEdge.Geometry.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        // Routed solids can share one stock file but have different bends and
        // paint on every occurrence. Never borrow an instance or use the
        // ordinary part cache. A BOM exclusion alone is common on routed stock.
        internal static bool ExternalCandidate(A.Occurrence local)
        {
            if (local==null || local.ReferenceOnly || local.DisplayAsReference || local.IsNongraphic ||
                local.FileMissing() || !(local.OccurrenceFileName ?? "").EndsWith(".par",StringComparison.OrdinalIgnoreCase) ||
                (!local.HasBodyOverride && !local.IsTube())) return false;
            if (local.HasSuppressionVariable())
                using (var scope=new ComScope())
                    if (Keep(scope,local.GetSuppressionVariable()).Suppress) return false;
            return true;
        }

        internal static string ExternalStyle(A.Occurrence local)
        {
            using (var scope=new ComScope())
            {
                // A missing appearance must leave an uncolored line, never
                // substitute the stock material or a nearby circuit's paint.
                F.FaceStyle style;
                try { style=Keep(scope,(object)local.FaceStyle) as F.FaceStyle; }
                catch (COMException) { return ""; }
                string name=style==null ? "" : CircuitPalette.Name(style.StyleName);
                if (name=="") return "";
                try
                {
                    float r,g,b;
                    style.GetDiffuse(out r,out g,out b);
                    Func<float,int> channel=v=>Math.Max(0,Math.Min(255,(int)Math.Round(255*v)));
                    CircuitPalette.Register(name,System.Drawing.Color.FromArgb(channel(r),channel(g),channel(b)));
                }
                catch (COMException) { } // The style name is sufficient for tracing.
                return name;
            }
        }

        internal static ExternalInventory ReadExternal(ScanLocation first,ActivationScope session,
            Func<bool> cancel,Action<ScanProgress> progress)
        {
            using (var scope=new ComScope())
            {
                var application=Connect(scope);
                var doc=Assembly(Keep(scope,(object)application.ActiveDocument));
                var window=Keep(scope,(object)application.ActiveWindow) as F.Window;
                if (window==null || window.hWnd!=first.Window || doc.FullName!=first.Document)
                    throw new InvalidOperationException("Assembly changed before checking external lines. Run checks again.");
                var reader=new TubeReader { First=first, Session=session, Cancel=cancel, Progress=progress };
                reader.Visit(Keep(scope,doc.Occurrences),null,null,null);
                FindFittings(reader.Result,reader.Parts,cancel);
                var current=Keep(scope,(object)application.ActiveWindow) as F.Window;
                if (current==null || current.hWnd!=first.Window || !Object.ReferenceEquals(doc,Keep(scope,(object)application.ActiveDocument)))
                    throw new InvalidOperationException("Assembly changed while checking external lines. Run checks again.");
                return reader.Result;
            }
        }

        sealed class TubeReader
        {
            public ScanLocation First;
            public ActivationScope Session;
            public Func<bool> Cancel;
            public Action<ScanProgress> Progress;
            public readonly ExternalInventory Result=new ExternalInventory();
            public readonly List<MateRange> Parts=new List<MateRange>();

            // Occurrence.Range and SubOccurrence.Range are both assembly
            // coordinates, even for an inactive component. A failed range
            // must never remove a possible mate from the exact check.
            void AddPart(string name,A.Occurrence top,A.SubOccurrence child)
            {
                var part=new MateRange { Name=name };
                try
                {
                    double x,y,z,u,v,w;
                    if (child==null) top.Range(out x,out y,out z,out u,out v,out w);
                    else child.Range(out x,out y,out z,out u,out v,out w);
                    part.Low=new V(x,y,z)*(1/MetresPerInch);
                    part.High=new V(u,v,w)*(1/MetresPerInch);
                }
                catch (COMException) { } // A zero extent requests the full check.
                Parts.Add(part);
            }

            public void Visit(A.Occurrences root,A.SubOccurrences children,string parent,Pose parentPose)
            {
                int count=children==null ? root.Count : children.Count;
                for (int i=1;i<=count;++i)
                using (var scope=new ComScope())
                {
                    if (Cancel!=null && Cancel()) throw new OperationCanceledException();
                    string name="Component "+i;
                    if (Progress!=null) Progress(new ScanProgress(ScanStage.Faces,i-1,count) {
                        Part=parent==null ? "External lines" : "External lines  /  "+parent });
                    try
                    {
                        var top=children==null ? Keep(scope,root.Item(i)) : null;
                        var child=children==null ? null : Keep(scope,children.Item(i));
                        if (child==null ? top==null || !top.Visible : !child.Visible) continue;
                        name=child==null ? top.Name : ChildName(parent,child.Name);
                        bool branch=child==null ? top.Subassembly : child.Subassembly;
                        if (branch)
                        {
                            if ((child==null ? Excluded(top) : Excluded(child))!=null) continue;
                        }
                        else
                        {
                            if (child!=null && !ExternalChild(child)) continue;
                            var leaf=child==null ? top : Keep(scope,(A.Occurrence)child.ThisAsOccurrence);
                            if (leaf==null || !(leaf.OccurrenceFileName ?? "").EndsWith(".par",StringComparison.OrdinalIgnoreCase)) continue;
                            if (!leaf.HasBodyOverride && !leaf.IsTube())
                            {
                                if (Excluded(leaf)==null && (child==null ||
                                    (!child.ExcludeFromReports && !child.HasBodyOverride && !child.IsAdjustablePart)))
                                    AddPart(name,top,child);
                                continue;
                            }
                            if (!ExternalCandidate(leaf)) continue;
                        }
                        A.Occurrence resolved;
                        try { resolved=child==null ? Session.Resolve(root,top) : Session.Resolve(child); }
                        catch (InvalidOperationException ex) { Result.Warnings.Add(name+"  "+ex.Message); continue; }
                        if (branch)
                        {
                            var nested=Keep(scope,child==null ? top.SubOccurrences : child.SubOccurrences);
                            if (nested==null) Result.Warnings.Add(name+"  External lines unavailable.");
                            else Visit(root,nested,name,child==null ? Placement(top) : HardwarePose(child));
                        }
                        else ReadBody(resolved,name,parentPose,scope);
                    }
                    catch (COMException) { Result.Warnings.Add(name+"  Cannot inspect external line geometry."); }
                }
                if ((children==null ? root.Count : children.Count)!=count)
                    throw new InvalidOperationException("Assembly changed while reading lines. Run checks again.");
            }

            void ReadBody(A.Occurrence leaf,string name,Pose parentPose,ComScope scope)
            {
                var body=Keep(scope,(object)leaf.Body) as G.Body;
                if (body==null || !body.IsSolid || !body.Valid)
                {
                    Result.Warnings.Add(name+"  No valid solid for external line inspection.");
                    return;
                }
                int before=body.UpdatesCounter;
                string style=ExternalStyle(leaf);
                var all=Keep(scope,(object)body.Faces[G.FeatureTopologyQueryTypeConstants.igQueryAll]) as G.Faces;
                int count=all==null ? 0 : all.Count;
                var faces=new List<Surface>(count);
                for (int i=1;i<=count;++i)
                using (var item=new ComScope())
                {
                    if (Cancel!=null && Cancel()) throw new OperationCanceledException();
                    var face=Keep(item,(object)all.Item(i)) as G.Face;
                    if (face==null) break;
                    var shape=new Surface { Id=face.ID };
                    ReadShape(face,shape,item,false);
                    faces.Add(shape);
                }
                if (before!=body.UpdatesCounter || !body.Valid)
                    throw new InvalidOperationException("External line changed during inspection. Run checks again.");
                var tube=faces.Count==count ? TubeFromShapes(name,style,faces,parentPose) : null;
                if (tube==null)
                {
                    // Assembly cuts can also create overrides. Report uncertain
                    // routes without treating an ordinary cut as a fluid path.
                    if (leaf.IsTube() || faces.Count!=count || (faces.Any(f=>f.Inside) &&
                        faces.Any(f=>f.Kind==Surface.Plane && f.Edges.Length==2)))
                        Result.Warnings.Add(name+"  Cannot confirm two ends of a continuous hollow tube.");
                    return;
                }
                tube.Location=TubeLocation(First,name,leaf,body,style,parentPose);
                Result.Tubes.Add(tube);
            }
        }

        // This broad test only nominates solids to inspect. It is never
        // evidence that an endpoint and the component actually connect.
        internal static void FindFittings(ExternalInventory lines,IEnumerable<MateRange> parts,Func<bool> cancel)
        {
            var points=lines.Tubes.SelectMany(t=>t.Ends).Select(e=>e.Point).ToArray();
            if (points.Length==0) return;
            foreach (var part in parts)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                V a=part.Low,b=part.High;
                if (!(a.X<b.X && a.Y<b.Y && a.Z<b.Z) || points.Any(p=>
                    p.X>=a.X-.005 && p.X<=b.X+.005 && p.Y>=a.Y-.005 && p.Y<=b.Y+.005 &&
                    p.Z>=a.Z-.005 && p.Z<=b.Z+.005)) lines.Candidates.Add(part.Name);
            }
        }

        // An actual run has a continuous bore wall and a separate outer
        // wall. Walking both chains by native edge ID rejects caps, splits,
        // disconnected solids and cross-drills even if their centers align.
        internal static ExternalTube TubeFromShapes(string name,string style,List<Surface> shapes,Pose parent)
        {
            var ends=shapes.Where(s=>s.Kind==Surface.Plane).ToArray();
            if (ends.Length!=2 || shapes.Any(s=>s.Edges==null || s.Edges.Length!=2 || s.Edges[0]==s.Edges[1])) return null;
            var owners=new Dictionary<int,List<Surface>>();
            foreach (var s in shapes)
                foreach (int id in s.Edges)
                {
                    List<Surface> pair;
                    if (!owners.TryGetValue(id,out pair)) owners.Add(id,pair=new List<Surface>());
                    pair.Add(s);
                }
            if (owners.Values.Any(pair=>pair.Count!=2)) return null;

            var seen=new HashSet<Surface> { ends[0],ends[1] };
            var mouths=new List<ExternalEnd>();
            foreach (var end in ends)
            {
                var walls=end.Edges.SelectMany(id=>owners[id]).Where(s=>s!=end).ToArray();
                if (walls[0].Inside==walls[1].Inside) return null;
                var inside=walls.First(s=>s.Inside);
                var outside=walls.First(s=>!s.Inside);
                if (!inside.Coaxial(outside) || inside.Radius<=0 || outside.Radius<=inside.Radius ||
                    (end.Mid-inside.Point).Radial(inside.Normal)>.0001) return null;
                // The exact range of a full annulus is symmetric about the
                // tube center even on tilted ends. Its projected widths must
                // agree with the OD. Cylinder axes may point either way.
                V axis=inside.Normal;
                for (int i=0;i<3;++i)
                {
                    double width=2*outside.Radius*Math.Sqrt(Math.Max(0,1-inside.Axis[i]*inside.Axis[i]));
                    if (Math.Abs(end.High[i]-end.Low[i]-width)>.0001) return null;
                }
                if ((inside.Mid-end.Mid).Dot(axis)<0) axis*=-1;
                if ((inside.Mid-end.Mid).Dot(axis)<1e-7 || (outside.Mid-end.Mid).Dot(axis)<1e-7) return null;
                mouths.Add(new ExternalEnd { Point=parent==null ? end.Mid : parent.World(end.Mid),
                    Inward=parent==null ? axis : parent.Rotate(axis), Face=inside, Outside=outside.Radius });
            }
            foreach (int first in ends[0].Edges)
            {
                int edge=first;
                var previous=ends[0];
                var wall=owners[first].First(s=>s!=previous);
                while (true)
                {
                    var next=owners[edge].First(s=>s!=previous);
                    if (next==ends[1]) break;
                    if (!seen.Add(next) || (next.Kind!=8 && (next.Kind!=Surface.Cylinder ||
                        next.Inside!=wall.Inside || !next.Diameter(2*wall.Radius)))) return null;
                    previous=next;
                    edge=next.Edges[0]==edge ? next.Edges[1] : next.Edges[0];
                }
            }
            if (seen.Count!=shapes.Count) return null;
            foreach (var s in shapes)
            {
                s.Selection=name;
                s.Feature="External tube";
                s.Color=s.Inside && s.Kind==Surface.Cylinder ? style : "";
                if (parent!=null) PlaceShape(s,parent);
            }
            return new ExternalTube { Name=name, Color=CircuitPalette.Name(style), Faces=shapes, Ends=mouths };
        }

        static double[] TubeVector(V v) { return new[] {v.X,v.Y,v.Z}; }

        // Occurrence.Body is in its containing assembly, not the stock part.
        // Transform only by the enclosing assembly. Keep exact axes and
        // points for joins. Conservative rotated boxes are for zoom only.
        static void PlaceShape(Surface s,Pose parent)
        {
            V center=parent.World(s.Mid), half=(new V(s.High)-new V(s.Low))*.5;
            V a=parent.X*half.X,b=parent.Y*half.Y,c=parent.Z*half.Z;
            var span=new V(Math.Abs(a.X)+Math.Abs(b.X)+Math.Abs(c.X),Math.Abs(a.Y)+Math.Abs(b.Y)+Math.Abs(c.Y),
                Math.Abs(a.Z)+Math.Abs(b.Z)+Math.Abs(c.Z));
            s.Low=TubeVector(center-span);
            s.High=TubeVector(center+span);
            if (s.Axis!=null) s.Axis=TubeVector(parent.Rotate(s.Normal));
            if (s.Origin!=null) s.Origin=TubeVector(parent.World(s.Point));
        }
    }
}
