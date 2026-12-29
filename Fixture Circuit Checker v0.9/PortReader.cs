using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Hammill.Automation;
using G = SolidEdge.Geometry.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        // Keep this route separate from Read(): no feature traversal, distance
        // calls, color seeds or native face references on an invalid solid.
        // A failed optional read leaves the existing component and end reviews.
        List<Surface> RecessShapes(Func<bool> cancel)
        {
            var shapes=new List<Surface>();
            using (var scope=new ComScope())
            {
                // Most unsupported hardware has no integrated ring. Avoid
                // traversing every face of a fastener in a large assembly.
                var rings=Keep(scope,body.Faces[G.FeatureTopologyQueryTypeConstants.igQueryTorus]) as G.Faces;
                if (rings==null || rings.Count==0) return shapes;
                var all=Keep(scope,body.Faces[G.FeatureTopologyQueryTypeConstants.igQueryAll]) as G.Faces;
                if (all==null) return shapes;
                int count=all.Count;
                for (int i=1;i<=count;++i)
                using (var item=new ComScope())
                {
                    if (cancel()) throw new OperationCanceledException();
                    var face=(G.Face)Keep(item,all.Item(i));
                    if (face==null) return null;
                    var s=new Surface { Id=face.ID };
                    try { ReadShape(face,s,item,true); }
                    catch (InvalidOperationException) { return null; } // Non-finite local geometry.
                    if (s.Kind!=0) shapes.Add(s);
                }
            }
            return shapes;
        }

        // Run after activation has resolved the final set of unsupported
        // solids. Use the same reference, suppression and branch visibility
        // checks as the main scan, including for nested occurrences.
        internal static List<PortRecess> ReadPortRecesses(IEnumerable<PartChoice> choices, ScanLocation first,
            ActivationScope session,Func<bool> cancel,Action<ScanProgress> progress)
        {
            var result=new List<PortRecess>();
            var skipped=choices.Where(p=>p.Visible && p.UnsupportedSolid).ToList();
            var cache=new Dictionary<Tuple<string,int>,List<Surface>>();
            int index=0;
            foreach (var p in skipped)
            {
                if (cancel()) throw new OperationCanceledException();
                if (progress!=null) progress(new ScanProgress(ScanStage.Faces,index++,skipped.Count) { Part=p.Name });
                try
                {
                    using (var reader=new SolidEdgeSource(p.Name,session,true,false,true))
                    {
                        var where=reader.Location(p.Name);
                        if (where.Document!=first.Document || where.Window!=first.Window || where.Placement==null)
                            throw new InvalidOperationException("Assembly changed during port inspection. Run checks again.");
                        if (Hardware.IsRing(where.Family) || Hardware.IsPlug(where.Family)) continue;
                        var key=Tuple.Create(where.Part,where.Generation);
                        List<Surface> shapes;
                        if (String.IsNullOrWhiteSpace(where.Part) || !cache.TryGetValue(key,out shapes))
                        {
                            shapes=reader.RecessShapes(cancel);
                            if (!String.IsNullOrWhiteSpace(where.Part)) cache.Add(key,shapes);
                        }
                        reader.VerifyCurrent();
                        where.Verify(reader.Location(p.Name));
                        if (shapes!=null) result.AddRange(TraceEngine.PortRecesses(shapes,where));
                    }
                }
                catch (UnsupportedSolidException) { } // Sheets and multibody parts remain excluded.
                catch (COMException) { } // Do not promote an unreadable mate.
            }
            return result;
        }

        internal static void VerifyPortLocations(List<PortRecess> ports,ActivationScope session,Func<bool> cancel)
        {
            // These locations must be current but must never be opened by the
            // preview worker. Only the valid source passage is highlighted.
            foreach (var where in ports.Select(p=>p.Location).Distinct())
            {
                if (cancel()) throw new OperationCanceledException();
                using (var reader=new SolidEdgeSource(where.Selection,session,true,false,true))
                    where.Verify(reader.Location(where.Selection));
            }
        }
    }
}
