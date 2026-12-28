using System;
using System.Runtime.InteropServices;
using G = SolidEdge.Geometry.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        // A compressed O-ring can be a single revolved spline instead of a
        // native torus. Its box gives the outside diameter but cannot prove
        // that it has a hole, or that it actually reaches the groove floor.
        // Read this optional evidence only for single-face solid candidates.
        void ReadRingProfile(Surface ring)
        {
            ring.RingInsideRadius = 0;
            var center = new double[3];
            var span = new double[3];
            int z = 0;
            for (int i=0; i<3; ++i)
            {
                center[i] = (ring.Low[i]+ring.High[i])*.5;
                span[i] = ring.High[i]-ring.Low[i];
                if (span[i]<span[z]) z=i;
            }
            int x=(z+1)%3, y=(z+2)%3;
            double outside=span[x]*.5;
            // This axis is part-local. The matching pass rotates it with
            // the occurrence, including for rotated subassembly instances.
            if (!(span[z]>0 && span[z]<outside && Math.Abs(span[x]-span[y])<.0005)) return;

            try
            {
                var face=faces[ring.Id];
                Array lo=new double[2], hi=new double[2];
                face.GetParamRange(ref lo,ref hi);
                var start=(double[])lo;
                var end=(double[])hi;
                // Batch native evaluation. Sample both directions because
                // either parameter can be the revolution angle. A small
                // offset avoids evaluating a normal directly on the seam.
                const int n=96, sectors=8;
                var uv=new double[2*n*n];
                for (int i=0; i<n*n; ++i)
                {
                    uv[2*i]=start[0]+(end[0]-start[0])*(i%n+.125)/n;
                    uv[2*i+1]=start[1]+(end[1]-start[1])*(i/n+.125)/n;
                }
                Array parameters=uv, points=new double[3*n*n];
                face.GetPointAtParam(n*n,ref parameters,ref points);
                var xyz=(double[])points;
                if (xyz.Length!=3*n*n) return;

                // Require a concentric inside and outside wall in every
                // octant. An oval plug, open arc or eccentric ring cannot
                // qualify just because its maximum dimensions match.
                var radius=new double[n*n];
                var extrema=new int[2*sectors];
                for (int j=0; j<extrema.Length; ++j) extrema[j]=-1;
                double inside=outside;
                for (int i=0; i<n*n; ++i)
                {
                    double a=xyz[3*i+x]/MetresPerInch-center[x];
                    double b=xyz[3*i+y]/MetresPerInch-center[y];
                    double r=Math.Sqrt(a*a+b*b);
                    if (!(r>0 && r<=outside+.0005)) return;
                    radius[i]=r;
                    inside=Math.Min(inside,r);
                    int k=2*Math.Min(sectors-1,(int)((Math.Atan2(b,a)+Math.PI)*sectors/(2*Math.PI)));
                    if (extrema[k]<0 || r<radius[extrema[k]]) extrema[k]=i;
                    if (extrema[k+1]<0 || r>radius[extrema[k+1]]) extrema[k+1]=i;
                }
                if (!(inside>0 && inside<outside)) return;
                var wallParams=new double[2*extrema.Length];
                for (int j=0; j<extrema.Length; ++j)
                {
                    int i=extrema[j];
                    if (i<0 || Math.Abs(radius[i]-(j%2==0 ? inside : outside))>.0005 ||
                        Math.Abs(xyz[3*i+z]/MetresPerInch-center[z])>span[z]*.05) return;
                    wallParams[2*j]=uv[2*i];
                    wallParams[2*j+1]=uv[2*i+1];
                }
                // Solid Edge returns oriented face normals. At the inside
                // equator those normals must point towards the open center.
                Array wallUV=wallParams, normals=new double[3*extrema.Length];
                face.GetNormal(extrema.Length,ref wallUV,ref normals);
                var normal=(double[])normals;
                if (normal.Length!=3*extrema.Length) return;
                for (int j=0; j<extrema.Length; ++j)
                {
                    int i=extrema[j];
                    double dot=(xyz[3*i+x]/MetresPerInch-center[x])*normal[3*j+x]+
                        (xyz[3*i+y]/MetresPerInch-center[y])*normal[3*j+y];
                    if (!((j%2==0 ? -dot : dot)>.95*radius[i])) return;
                }
                ring.RingInsideRadius=inside;
            }
            catch (COMException) { } // Unsupported surface evaluator. Leave this candidate unverified.
        }
    }
}
