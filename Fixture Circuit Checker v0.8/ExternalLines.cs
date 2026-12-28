using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // Unlike ordinary occurrences, a routed tube can share a file with
    // completely different runs. Keep the installed geometry per instance.
    internal sealed class ExternalInventory
    {
        public List<ExternalTube> Tubes = new List<ExternalTube>();
        public List<string> Warnings = new List<string>();
        public HashSet<string> Candidates = new HashSet<string>();
        public readonly Dictionary<string,List<Surface>> Extra = new Dictionary<string,List<Surface>>();
    }

    internal sealed class ExternalTube
    {
        public string Name, Color;
        public ScanLocation Location;
        public List<Surface> Faces;
        public List<ExternalEnd> Ends;
    }

    internal sealed class ExternalEnd
    {
        public V Point, Inward;
        public Surface Face;
        public double Outside;
    }

    internal sealed partial class CombinedScan
    {
        // Supplemental geometry never enters either clearance cache. In a
        // manual selection read only potential fitting bodies at tube ends.
        ExternalInventory ReadLines(ScanLocation first,Dictionary<string,List<Surface>> parts,
            Dictionary<Tuple<string,int>,LocalPart> cache,ActivationScope session,Func<bool> cancel,Action<ScanProgress> progress)
        {
            var data=SolidEdgeSource.ReadExternal(first,session,cancel,progress);
            TubeCount=data.Tubes.Count;
            if (TubeCount==0) return data;
            PreviewLocations=new Dictionary<string,ScanLocation>(PreviewLocations);
            foreach (var tube in data.Tubes)
            {
                PreviewLocations.Add(tube.Name,tube.Location);
                if (tube.Color!="") Circuits.Add(tube.Color);
            }
            foreach (var name in data.Candidates.Where(n=>!parts.ContainsKey(n) && !PreviewLocations.ContainsKey(n)))
            {
                if (cancel()) throw new OperationCanceledException();
                try
                {
                    using (var source=new SolidEdgeSource(name,session,true))
                    {
                        var where=source.Location(name);
                        if (first.Window!=where.Window || first.Document!=where.Document)
                            throw new InvalidOperationException("The assembly changed while checking external lines.");
                        var key=Tuple.Create(where.Part,where.Generation);
                        LocalPart part;
                        if (!cache.TryGetValue(key,out part))
                        {
                            part=new LocalPart { Faces=source.Read(cancel,p=>{
                                p.Part="Checking fittings  /  "+name;
                                if (progress!=null) progress(p);
                            }) };
                            cache.Add(key,part);
                        }
                        where.Verify(source.Location(name));
                        PreviewLocations.Add(name,where);
                        data.Extra.Add(name,part.Faces.Select(f=>f.ForOccurrence(name)).ToList());
                    }
                }
                catch (UnsupportedSolidException) { data.Warnings.Add(name+"  Fitting geometry unavailable."); }
            }
            return data;
        }
    }
}
