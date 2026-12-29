using System;
using System.Collections.Generic;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;
using G = SolidEdge.Geometry.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        internal const string PathSeparator = " / ";
        readonly string selectionName;
        // A local occurrence describes a definition inside its parent. The
        // corresponding SubOccurrence describes that exact placement in the
        // active assembly, even when the same definition appears twice.
        readonly List<A.SubOccurrence> nested = new List<A.SubOccurrence>();
        readonly List<A.Occurrence> locals = new List<A.Occurrence>();
        readonly List<A.AssemblyDocument> parents = new List<A.AssemblyDocument>();

        internal static string ChildName(string parent, string child)
        {
            if (String.IsNullOrWhiteSpace(parent) || String.IsNullOrWhiteSpace(child) || child.Contains(PathSeparator))
                throw new InvalidOperationException("Use distinct component names without ' / ' in the assembly.");
            return parent + PathSeparator + child;
        }

        internal static string LeafName(string name)
        {
            int at = name == null ? -1 : name.LastIndexOf(PathSeparator,StringComparison.Ordinal);
            return at < 0 ? name : name.Substring(at + PathSeparator.Length);
        }

        void CheckStep(string name, bool visible, string reason)
        {
            if (visibleOnly && !visible)
                throw new InvalidOperationException("Show " + name + " in Solid Edge and run checks again.");
            if (reason != null) throw new InvalidOperationException(name + " - " + reason);
        }

        internal static bool ExternalChild(A.SubOccurrence child)
        {
            return !child.DisplayAsDraftReference && !child.FileMissing() && !child.UseSimplified;
        }

        A.Occurrence ResolveBranch(A.Occurrences root, string[] path, bool reuse)
        {
            var resolved = activation.Resolve(root,occurrence);
            string parent = path[0];
            for (int i=1; i<path.Length; ++i)
            {
                var children = Keep(lifetime,i==1 ? occurrence.SubOccurrences : nested[i-2].SubOccurrences);
                var child = activation.Child(children,parent,path[i],lifetime);
                parent = ChildName(parent,path[i]);
                bool leaf = i==path.Length-1;
                if (child.Subassembly == leaf)
                    throw new InvalidOperationException("The assembly structure changed. Reload the active file.");
                A.Occurrence local;
                if (externalTube && leaf)
                {
                    local=Keep(lifetime,(A.Occurrence)child.ThisAsOccurrence);
                    CheckStep(parent,child.Visible,ExternalChild(child) && local!=null && ExternalCandidate(local)
                        ? null : "External line changed. Run checks again.");
                }
                else CheckStep(parent,child.Visible,Excluded(child,lifetime,out local,excludedMate));
                nested.Add(child);
                locals.Add(local);
                // Borrow only solid geometry for analysis. Native references
                // and all ancestor assemblies require the actual occurrence.
                resolved = local.Activate ? local : activation.Resolve(child,leaf && reuse);
            }
            return resolved;
        }

        bool PathCurrent()
        {
            if (visibleOnly && !occurrence.Visible) return false;
            if (excludedMate && !IsExcludedMate()) return false;
            string name = occurrence.Name;
            foreach (var child in nested)
            {
                if (visibleOnly && !child.Visible) return false;
                name = ChildName(name,child.Name);
            }
            return name == selectionName;
        }

        string BranchIds()
        {
            if (locals.Count == 0) return null;
            return String.Join("/",locals.ConvertAll(o=>o.OccurrenceID.ToString()));
        }

        double[] CurrentMatrix()
        {
            if (occurrence == null) return null;
            Array matrix = new double[16];
            // SubOccurrence supplies the complete world matrix, including
            // intervening rotations. Do not apply the parent transform again.
            if (nested.Count == 0) occurrence.GetMatrix(ref matrix);
            else nested[nested.Count-1].GetMatrix(ref matrix);
            return (double[])matrix;
        }

        Pose CurrentPlacement()
        {
            return occurrence == null ? null : new Pose(CurrentMatrix());
        }

        object FaceReference(G.Face face)
        {
            if (occurrence == null) return face;
            // CreateReference takes a direct child of its owning document.
            // Wrap the face from the innermost assembly out to the root.
            if (parents.Count==0 && nested.Count>0)
                for (int i=0; i<locals.Count; ++i)
                {
                    var owner = i==0 ? occurrence : locals[i-1];
                    parents.Add(Assembly(Keep(lifetime,(object)owner.OccurrenceDocument)));
                }
            object target = face;
            for (int i=locals.Count-1; i>=0; --i)
                target = Keep(lifetime,(object)parents[i].CreateReference(locals[i],target));
            var result = Keep(lifetime,(object)Assembly(active).CreateReference(occurrence,target));
            if (nested.Count>0)
            {
                Array matrix = new double[16];
                ((F.Reference)result).GetMatrix(ref matrix);
                if (!platePose.SamePlacement(new Pose((double[])matrix)))
                    throw new InvalidOperationException("The highlighted component moved. Run checks again.");
            }
            return result;
        }
    }
}
