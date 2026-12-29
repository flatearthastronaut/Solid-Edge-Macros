using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Hammill.Automation;
using F = SolidEdge.Framework.Interop;
using G = SolidEdge.Geometry.Interop;
using P = SolidEdge.Part.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        // Solid Edge assigns style IDs within a document. Several display
        // triangles represent one exact face. Never vote by triangle count,
        // match RGB, or let an ambiguous face borrow a neighboring color.
        internal static Dictionary<int,int> DisplayedStyles(int count,int[] faces,int[] styles,Func<bool> cancel)
        {
            var result=new Dictionary<int,int>();
            if (count<=0 || faces==null || styles==null || faces.Length!=count || styles.Length!=count)
                return result;
            var conflicts=new HashSet<int>();
            for (int i=0;i<count;++i)
            {
                if ((i & 4095)==0 && cancel!=null && cancel()) throw new OperationCanceledException();
                int prior;
                if (!result.TryGetValue(faces[i],out prior)) result.Add(faces[i],styles[i]);
                else if (prior!=styles[i]) conflicts.Add(faces[i]);
            }
            foreach (int id in conflicts) result.Remove(id);
            return result;
        }

        // Test the native feature type, never a localized or user-edited name.
        static bool IsMirror(object feature)
        {
            return feature is P.MirrorCopy || feature is P.MirrorPart;
        }

        internal static bool NeedsDisplayPaint(string inherited,bool mirrored,bool insideCylinder)
        {
            // SE can store the only paint on the mirrored wall's display
            // facets. Do not start reading the material on plain hardware
            // or turn a painted outer shaft into a passage.
            return !String.IsNullOrEmpty(inherited) || (mirrored && insideCylinder);
        }

        sealed partial class PartStyles
        {
            // Borrowed for one read, on the scanner's STA. No COM objects
            // from the style table or display buffer survive the read.
            readonly P.PartDocument document;
            readonly G.Body solid;
            Dictionary<int,int> displayed;
            readonly Dictionary<int,string> names=new Dictionary<int,string>();

            Dictionary<int,int> ReadDisplay(double tolerance,Func<bool> cancel)
            {
                // Zero tolerance requests the stored display facets. Only
                // their IDs are used. All geometry stays on the native B-rep.
                // The interop signature marks optional buffers as "out
                // object". With null variants SE returns coordinates only.
                // Pass empty typed arrays by reference for the two ID streams.
                object[] args={tolerance,0,new double[0],new double[0],new double[0],new int[0],new int[0],true};
                var refs=new ParameterModifier(args.Length);
                for (int i=1;i<=6;++i) refs[i]=true;
                solid.GetType().InvokeMember("GetFacetData",BindingFlags.InvokeMethod,null,solid,
                    args,new[]{refs},null,null);
                return DisplayedStyles((int)args[1],args[6] as int[],args[5] as int[],cancel);
            }

            // Face.Style and feature.GetStyle() can both be null. Every
            // mirrored wall must supply its own unambiguous display ID.
            // Neither the seed's paint nor a neighbor proves its color.
            public string DisplayedPaint(int face,string inherited,Func<bool> cancel)
            {
                if (displayed==null)
                {
                    if (cancel!=null && cancel()) throw new OperationCanceledException();
                    try
                    {
                        displayed=ReadDisplay(0,cancel);
                        // An inactive occurrence may have no stored facets.
                        // Request fresh IDs once, never per hole.
                        if (displayed.Count==0)
                        {
                            if (cancel!=null && cancel()) throw new OperationCanceledException();
                            displayed=ReadDisplay(.0005,cancel);
                        }
                    }
                    catch (COMException) { displayed=new Dictionary<int,int>(); }
                    catch (ArgumentException ex)
                    {
                        if (ex.HResult!=unchecked((int)0x80070057)) throw;
                        displayed=new Dictionary<int,int>();
                    }
                    catch (TargetInvocationException ex)
                    {
                        if (!(ex.InnerException is COMException)) throw;
                        displayed=new Dictionary<int,int>();
                    }
                }
                int id;
                if (!displayed.TryGetValue(face,out id)) return inherited;
                string name;
                if (!names.TryGetValue(id,out name))
                {
                    using (var scope=new ComScope())
                    {
                        try
                        {
                            var table=Keep(scope,(object)document.FaceStyles) as F.FaceStyles;
                            name=table==null ? "" : Read(scope,table.GetStyleByID(id));
                        }
                        catch (COMException) { name=""; }
                    }
                    names.Add(id,name);
                }
                // Read applies the same body, part and thread exclusions as
                // direct face paint. Never erase an underlying tapped feed.
                return String.IsNullOrEmpty(name) ? inherited : name;
            }
        }
    }
}
