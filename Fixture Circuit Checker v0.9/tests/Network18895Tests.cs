using System;
using System.Linq;

namespace FixtureChecker
{
    // Opt-in read-only fixture test. Check the installed copies separately
    // because each one repeats the same local IDs, including mirrored bores.
    internal static class Network18895Tests
    {
        public static void Run()
        {
            string file="";
            SolidEdgeSource.Discover(()=>false,p=>{},name=>file=name);
            if (!String.Equals(System.IO.Path.GetFileName(file),"18895_assembly.asm",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Open 18895_assembly.asm for this test.");
            var limits=new Targets();
            var scan=CombinedScan.Read(null,limits,()=>false,p=>{},allVisible:true,
                allowUncolored:e=>{ Console.WriteLine("18895 uncolored drills: "+e.Missing.Length); return e.Missing.Length>0; },
                includeHardware:true,includeExternal:true);
            foreach (var group in Advice.Groups(scan.Integrity,scan.At(limits).Configured()))
                Console.WriteLine("18895 "+group.Key+" "+group.Items.Length);
            foreach (var r in scan.Integrity.Where(r=>r.PlungerProfile!=null || r.Check=="Koenig 6 mm plug"))
                Console.WriteLine("{0} {1} {2} {3}",r.First.Selection,r.First.Caption,r.Status,r.Detail);
            for (int i=1;i<=4;++i)
            {
                string prefix="assembly part_18895.asm:"+i+" / 18895_sub_assembly.asm:1 / ";
                string body=prefix+"BODY_18895.par:1", stop=prefix+"PART STOP_18895.par:1";
                foreach (int id in new[]{5287,5579})
                {
                    var plug=scan.Integrity.Single(r=>r.Check=="Koenig 6 mm plug" && r.First.Selection==body && r.First.Id==id);
                    string amount=(id==5287 ? .006 : .016).ToString("0.000");
                    if (plug.Status!="Review" || !plug.PlugDepthReview || !plug.Detail.Contains(amount+" in outward"))
                        throw new Exception("Expected a seating warning on the original assembly at "+body+" "+id);
                }
                foreach (int id in new[]{332,917})
                    if (scan.Integrity.Count(r=>r.PlungerProfile!=null && r.First.Selection==stop && r.First.Id==id)!=1)
                        throw new Exception("Expected one fitted plunger at "+stop+" "+id);
                foreach (var set in new[]{scan.Measurements,scan.WithCounterbores})
                    foreach (var hit in set.Where(r=>r.Gap==0))
                    {
                        long pair=Scan.FacePair(hit.First.Id,hit.Second.Id);
                        if ((hit.First.Selection==body && (pair==Scan.FacePair(5287,123) || pair==Scan.FacePair(5579,4027))) ||
                            (hit.First.Selection==stop && (pair==Scan.FacePair(332,591) || pair==Scan.FacePair(332,723) ||
                                pair==Scan.FacePair(917,1184) || pair==Scan.FacePair(917,1319))))
                            throw new Exception("False contact "+hit.First.Selection+" "+hit.First.Caption+" "+hit.Second.Caption);
                    }
            }
            Console.WriteLine("PASS 18895 all four assemblies, eight plug checks and eight plunger bores in both modes.");
        }
    }
}
