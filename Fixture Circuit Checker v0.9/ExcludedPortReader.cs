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
        // A purchased assembly can hide its individual solids from reports.
        // This exception applies only to a visible part along such a path.
        // Never use a routed body, a closure or a seal as the opposing port.
        static bool PortBody(A.Occurrence leaf)
        {
            string file=leaf.OccurrenceFileName;
            if (String.IsNullOrWhiteSpace(file) || !file.EndsWith(".par",StringComparison.OrdinalIgnoreCase) ||
                leaf.IsTube()) return false;
            string family=Hardware.FamilyOf(file,leaf.Name);
            return !Hardware.IsRing(family) && !Hardware.IsPlug(family);
        }

        // Re-evaluate the real BOM flags when reopening a scan location.
        // The occurrence's native geometry can stay unchanged across edits
        // to report membership, which must still invalidate the old match.
        bool IsExcludedMate()
        {
            return (!occurrence.IncludeInBom || nested.Any(c=>c.ExcludeFromReports) || locals.Any(o=>!o.IncludeInBom)) &&
                PortBody(locals.Count==0 ? occurrence : locals[locals.Count-1]);
        }

        // Native occurrence ranges are in assembly metres at every depth.
        // A range only limits COM work. Alignment still requires actual rim
        // geometry, so an unavailable or degenerate range gets a full read.
        static bool NearPort(A.Occurrence top,A.SubOccurrence child,V[] targets)
        {
            double x,y,z,u,v,w;
            try
            {
                if (child==null) top.Range(out x,out y,out z,out u,out v,out w);
                else child.Range(out x,out y,out z,out u,out v,out w);
            }
            catch (COMException) { return true; }
            if (!(x<u && y<v && z<w)) return true;
            var low=new V(x,y,z)*(1/MetresPerInch);
            var high=new V(u,v,w)*(1/MetresPerInch);
            const double pad=.005;
            return targets.Any(p=>p.X>=low.X-pad && p.X<=high.X+pad && p.Y>=low.Y-pad &&
                p.Y<=high.Y+pad && p.Z>=low.Z-pad && p.Z<=high.Z+pad);
        }

        static void FindExcludedPorts(A.Occurrences root,A.SubOccurrences children,string parent,
            bool excludedParent,V[] targets,List<string> names,ActivationScope session,Func<bool> cancel)
        {
            int count=children==null ? root.Count : children.Count;
            for (int i=1;i<=count;i++)
            using (var scope=new ComScope())
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                try
                {
                    var top=children==null ? Keep(scope,root.Item(i)) : null;
                    var child=children==null ? null : Keep(scope,children.Item(i));
                    if (children==null ? top==null || !top.Visible : child==null || !child.Visible) continue;
                    bool branch=child==null ? top.Subassembly : child.Subassembly;
                    // A normal top-level part is already eligible for the
                    // regular reader. A suboccurrence has two BOM flags, one
                    // on this placement and one on its immediate definition.
                    if (top!=null && !branch && top.IncludeInBom) continue;
                    if (!NearPort(top,child,targets)) continue;
                    A.Occurrence local=top;
                    if ((child==null ? Excluded(top,true) : Excluded(child,scope,out local,true))!=null) continue;
                    bool excluded=excludedParent || !local.IncludeInBom || (child!=null && child.ExcludeFromReports);
                    string name=child==null ? top.Name : ChildName(parent,child.Name);
                    if (!branch)
                    {
                        if (excluded && PortBody(local)) names.Add(name);
                        continue;
                    }
                    if (!local.Activate)
                    {
                        if (child==null) session.Resolve(root,top);
                        else session.Resolve(child);
                    }
                    var nested=Keep(scope,child==null ? top.SubOccurrences : child.SubOccurrences);
                    if (nested!=null) FindExcludedPorts(root,nested,name,excluded,targets,names,session,cancel);
                }
                catch (COMException) { } // No readable geometry, no positive match.
            }
            if ((children==null ? root.Count : children.Count)!=count)
                throw new InvalidOperationException("Assembly changed while checking mating ports. Run checks again.");
        }

        // Read only inside cylinders and their potential planar decks. No
        // feature owners, colors, distance references or trace graph are made
        // for this part. Retain the native IDs for a two-sided joint preview.
        List<Surface> PortShapes(Func<bool> cancel)
        {
            var shapes=new List<Surface>();
            foreach (var kind in new[]{G.FeatureTopologyQueryTypeConstants.igQueryCylinder,
                                       G.FeatureTopologyQueryTypeConstants.igQueryPlane})
            using (var scope=new ComScope())
            {
                var group=Keep(scope,(object)body.Faces[kind]) as G.Faces;
                int count=group==null ? 0 : group.Count;
                for (int i=1;i<=count;++i)
                using (var item=new ComScope())
                {
                    if (cancel!=null && cancel()) throw new OperationCanceledException();
                    var face=Keep(item,(object)group.Item(i)) as G.Face;
                    if (face==null) return null;
                    if (kind==G.FeatureTopologyQueryTypeConstants.igQueryCylinder && !face.IsParamReversed) continue;
                    var s=new Surface { Id=face.ID };
                    s.Feature=kind==G.FeatureTopologyQueryTypeConstants.igQueryCylinder ? "Mating port" : "Mounting face";
                    ReadShape(face,s,item,true);
                    if (s.Kind==Surface.Plane || (s.Kind==Surface.Cylinder && s.Inside)) shapes.Add(s);
                }
                if (shapes.Count==0) break;
            }
            return shapes;
        }

        internal static List<Tuple<ScanLocation,List<Surface>>> ReadExcludedPorts(IEnumerable<V> targets,
            ScanLocation first,ActivationScope session,Func<bool> cancel,Action<ScanProgress> progress)
        {
            var result=new List<Tuple<ScanLocation,List<Surface>>>();
            var points=targets.ToArray();
            if (points.Length==0) return result;
            var names=new List<string>();
            using (var scope=new ComScope())
            {
                var app=Connect(scope);
                var doc=Assembly(Keep(scope,(object)app.ActiveDocument));
                var window=Keep(scope,(object)app.ActiveWindow) as F.Window;
                if (window==null || window.hWnd!=first.Window || doc.FullName!=first.Document)
                    throw new InvalidOperationException("Assembly changed before checking mating ports. Run checks again.");
                FindExcludedPorts(Keep(scope,doc.Occurrences),null,null,false,points,names,session,cancel);
            }

            // Repeated hardware shares only detached part-local shapes.
            // The pose, native occurrence path and surface references stay
            // distinct even when the same inlet is used many times.
            var cache=new Dictionary<Tuple<string,int>,List<Surface>>();
            for (int i=0;i<names.Count;i++)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                string name=names[i];
                if (progress!=null) progress(new ScanProgress(ScanStage.Faces,i,names.Count) { Part="Mating ports  /  "+name });
                try
                {
                    using (var source=new SolidEdgeSource(name,session,visibleOnly:true,preview:false,
                        portInspection:false,excludedMate:true))
                    {
                        var where=source.Location(name);
                        if (where.Window!=first.Window || where.Document!=first.Document || where.Placement==null)
                            throw new InvalidOperationException("Assembly changed while checking mating ports. Run checks again.");
                        var key=Tuple.Create(where.Part,where.Generation);
                        List<Surface> shapes;
                        if (String.IsNullOrWhiteSpace(where.Part) || !cache.TryGetValue(key,out shapes))
                        {
                            shapes=source.PortShapes(cancel);
                            if (!String.IsNullOrWhiteSpace(where.Part)) cache[key]=shapes;
                        }
                        source.VerifyCurrent();
                        where.Verify(source.Location(name));
                        if (shapes!=null && shapes.Count!=0)
                            result.Add(Tuple.Create(where,shapes.Select(s=>s.ForOccurrence(name)).ToList()));
                    }
                }
                catch (UnsupportedSolidException) { } // Requires one valid solid.
                catch (COMException) { } // Leave the fixture opening for review.
            }
            return result;
        }
    }
}
