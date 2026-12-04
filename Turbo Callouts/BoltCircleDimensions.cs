using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using HoleTableFormatter;

namespace TurboCallout
{
    // SDK dispatch IDs. Explicit IDispatch outputs avoid late-bound conversion
    // of GetRelated's graphical object. Related/key-point indices are zero based.
    [ComImport,Guid("3f12b760-2211-11ce-9b15-08003601cedf"),InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    internal interface IBcDimension
    {
        [DispId(39)] void GetRelatedCount(out int count);
        [DispId(40)] void GetRelated(int index,[MarshalAs(UnmanagedType.IDispatch)]out object graphic,out double x,out double y,out double z,out bool keyPoint);
        [DispId(24578)] void GetKeyPoint(int index,out double x,out double y,out double z,out int type,out int handle);
    }
    [ComImport,Guid("4a603c12-e750-11ce-bb40-080036776c02"),InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    internal interface IBcNotePosition
    { [DispId(16386)] void GetKeyPoint(int index,out double x,out double y,out double z,out int type,out int handle); }

    internal static class BoltCircleDimensions
    {
        internal static long Identity(object value)
        { IntPtr p=Marshal.GetIUnknownForObject(value);try{return p.ToInt64();}finally{Marshal.Release(p);} }

        // Use the same model facts as note recognition, never the visible note
        // wording or the bolt-circle diameter itself to infer a tolerance class.
        sealed class DiameterFormat
        {
            internal readonly string Label;
            internal readonly int Places;
            internal DiameterFormat(string label,int places){Label=label;Places=places;}
        }
        static readonly Dictionary<string,DiameterFormat> Formats=new Dictionary<string,DiameterFormat> {
            {"SHCS counterbore",new DiameterFormat("(C'BORES)",2)},
            {"Simple drill",new DiameterFormat("(DRILLED HOLES)",2)},
            {"Threaded hole",new DiameterFormat("(THREADS)",3)},
            {"Jack-screw hole",new DiameterFormat("(JACK SCREW HOLES)",2)},
            {"Spring pin",new DiameterFormat("(SPRING PIN HOLES)",3)},
            {"O-ring face seal",new DiameterFormat("(O-RING FACE SEALS)",3)},
            {"Koenig plug",new DiameterFormat("(CV PLUG HOLES)",3)},
            {"SAE port",new DiameterFormat("(SAE PORTS)",3)},
            {"Dowel",new DiameterFormat("(DOWEL PIN HOLES)",4)}
        };
        static DiameterFormat FormatFor(Decision choice)
        {
            if(choice==null||choice.Slot==0)throw new InvalidOperationException("Hole type is not verified.");
            string family=choice.IsDowel?"Dowel":choice.Port>0?"SAE port":choice.Family??choice.Category;
            DiameterFormat format;
            if(family!=null && Formats.TryGetValue(family,out format))return format;
            throw new InvalidOperationException("No B.C precision rule for "+choice.Category+".");
        }
        internal static int InchPlaces(Decision choice){return FormatFor(choice).Places;}

        internal sealed class DiameterPlan
        {
            internal string Label;
            internal int Places, Lane;
            internal object Note, Existing;
        }

        internal static List<DiameterPlan> PlanDiameters(List<Tuple<Decision,object>> holes)
        {
            // Callout-backed entries come first, followed by any additional
            // native circle members. Repeated occurrences share a family label.
            var plans=holes.GroupBy(h=>FormatFor(h.Item1)).Select(g=>new DiameterPlan {
                Label=g.Key.Label,Places=g.Key.Places,Note=g.First().Item2
            }).ToList();
            if(plans.All(p=>p.Places==plans[0].Places))
                return new List<DiameterPlan>{new DiameterPlan{Places=plans[0].Places,Note=plans[0].Note}};
            return plans;
        }

        internal static string WithSuffix(string suffix)
        {
            // Preserve custom suffix wording and avoid a second B.C on reruns.
            return System.Text.RegularExpressions.Regex.IsMatch(suffix??"",@"(?<!\w)B\.C\.?(?!\w)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)?suffix:
                String.IsNullOrWhiteSpace(suffix)?"B.C":suffix.TrimEnd()+" B.C";
        }

        internal static double DirectedLength(double length,double dx,double dy)
        {
            if(!BoltCircleGeometry.Finite(length)||Math.Abs(length)<1e-12||
                !BoltCircleGeometry.Finite(dx)||!BoltCircleGeometry.Finite(dy)||Math.Abs(dx)<1e-9||Math.Abs(dy)>1e-7)
                throw new InvalidOperationException("Callout has no usable horizontal break line to match.");
            return Math.Sign(dx)*Math.Abs(length);
        }

        static double MatchLength(object note,double length)
        {
            // Compare the physical elbow and text connection, rather than the
            // callout's direction enum (which describes the connection side).
            if(!(bool)((dynamic)note).Leader||!(bool)((dynamic)note).BreakLine||(int)((dynamic)note).KeyPointCount<5)
                throw new InvalidOperationException("Callout has no usable horizontal break line to match.");
            double ex,ey,ez,tx,ty,tz;int type,handle;
            ((IBcNotePosition)note).GetKeyPoint(1,out ex,out ey,out ez,out type,out handle);
            ((IBcNotePosition)note).GetKeyPoint(4,out tx,out ty,out tz,out type,out handle);
            return DirectedLength(length,tx-ex,ty-ey);
        }

        static bool MatchBreakDirection(object dimension,object note)
        {
            if((int)((dynamic)dimension).DimensionType!=4||!(bool)((dynamic)dimension).Leader)
                throw new InvalidOperationException("Existing diameter has no radial break leader; retained for review.");
            double before=(double)((dynamic)dimension).LeaderDistance,wanted=MatchLength(note,before);
            if(Math.Abs(wanted-before)<1e-10)return false;
            // A signed LeaderDistance controls only the horizontal text side.
            // Changing BreakPosition instead moves the elbow across the circle.
            ((dynamic)dimension).LeaderDistance=wanted;
            if(Math.Abs((double)((dynamic)dimension).LeaderDistance-wanted)>1e-8)
                throw new InvalidOperationException("B.C break-line direction did not persist.");
            return true;
        }

        static void MatchExisting(List<DiameterPlan> plans,List<object> existing)
        {
            if(plans.Count==1)
            {
                if(existing.Count>1)throw new InvalidOperationException("Multiple diameters reference a circle requiring a single dimension.");
                plans[0].Existing=existing.FirstOrDefault();
                return;
            }
            object unassigned=null;
            foreach(object item in existing)
            {
                string subfix=(string)((dynamic)item).SubfixString??"";
                var labels=Formats.Values.Where(f=>HasLabel(subfix,f.Label)).Select(f=>f.Label).ToList();
                if(labels.Count>1 || labels.Any(s=>!plans.Any(p=>p.Label==s)))
                    throw new InvalidOperationException("An existing B.C. family label conflicts with the model.");
                var matches=plans.Where(p=>labels.Contains(p.Label)).ToList();
                if(matches.Count==1 && matches[0].Existing==null){matches[0].Existing=item;continue;}
                if(matches.Count>0 || unassigned!=null)
                    throw new InvalidOperationException("Duplicate or ambiguous family diameters reference this circle.");
                unassigned=item;
            }
            if(unassigned==null)return;
            // A pre-split diameter already has a leader. Adopt it for the
            // nearest associated note and retain its manually positioned elbow.
            var available=plans.Where(p=>p.Existing==null).ToList();
            if(available.Count==0)throw new InvalidOperationException("An additional unassigned diameter references this circle.");
            double x,y,z;int type,handle;
            ((IBcDimension)unassigned).GetKeyPoint(3,out x,out y,out z,out type,out handle);
            available.OrderBy(p=>DistanceToNote(p.Note,x,y)).First().Existing=unassigned;
        }

        static double DistanceToNote(object note,double x,double y)
        {
            if(note==null)return Double.PositiveInfinity;
            double nx,ny,nz;int type,handle;
            ((IBcNotePosition)note).GetKeyPoint(1,out nx,out ny,out nz,out type,out handle);
            return (nx-x)*(nx-x)+(ny-y)*(ny-y);
        }

        sealed class DiameterEdit
        {
            internal object Dimension, Style;
            internal bool Created, Changed;
            internal string Suffix, Subfix;
            internal double? Leader;
            internal readonly Dictionary<string,object> Before=new Dictionary<string,object>();

            internal void SetStyle(string property,object wanted)
            {
                object previous=Property.Get(Style,property);
                if(Property.Equal(previous,wanted))return;
                Before.Add(property,previous);
                Property.Set(Style,property,wanted);
                if(!Property.Equal(Property.Get(Style,property),wanted))
                    throw new InvalidOperationException("B.C. style setting did not persist: "+property);
                Changed=true;
            }

            internal void Restore()
            {
                if(Created){((dynamic)Dimension).Delete();return;}
                if(!Leader.HasValue)return; // No writes before the snapshot is complete.
                foreach(var p in Before)Property.Set(Style,p.Key,p.Value);
                ((dynamic)Dimension).SuffixString=Suffix;
                ((dynamic)Dimension).SubfixString=Subfix;
                ((dynamic)Dimension).LeaderDistance=Leader.Value;
            }
        }

        static void SetExistingUnits(DiameterEdit edit,int places,bool pairMetric)
        {
            dynamic style=edit.Style;
            bool primaryInch=(int)style.PrimaryUnits==5, dual=(bool)style.DualDisplay;
            if(!primaryInch && !(dual && (int)style.SecondaryUnits==5))
                throw new InvalidOperationException("Existing diameter has no inch value; retained for review.");
            edit.SetStyle(primaryInch?"PrimaryDecimalRoundOff":"SecondaryDecimalRoundOff",places+2);
            edit.SetStyle(primaryInch?"RoundOffType":"SecondaryUnitRoundOff",1);
            edit.SetStyle(primaryInch?"PrimaryTrailingZeros":"SecondaryTrailingZeros",true);
            if(pairMetric && dual && (int)(primaryInch?style.SecondaryUnits:style.PrimaryUnits)==3)
            {
                edit.SetStyle(primaryInch?"SecondaryDecimalRoundOff":"PrimaryDecimalRoundOff",places+1);
                edit.SetStyle(primaryInch?"SecondaryUnitRoundOff":"RoundOffType",1);
                edit.SetStyle(primaryInch?"SecondaryTrailingZeros":"PrimaryTrailingZeros",true);
            }
        }

        static void ApplyDiameter(DiameterPlan plan,DiameterEdit edit,object dimensions,BoltCircleTarget target,
            bool dual,bool pairMetric,double cx,double cy,double radius,double expected,List<object> held)
        {
            bool split=plan.Label!=null;
            if(plan.Existing==null)
            {
                edit.Dimension=((dynamic)dimensions).AddRadialDiameter(target.Circle);
                edit.Created=true;held.Add(edit.Dimension);
                edit.Style=((dynamic)edit.Dimension).Style;held.Add(edit.Style);
                ApplyPresentation(edit.Style);
                new UnitStyle(edit.Style,new NotePlan{Dual=dual,InchPlaces=plan.Places}).Apply(edit.Style);
                Property.Set(edit.Style,"DimensionScaleMode",1);
                ((dynamic)edit.Dimension).DisplayType=1;
                ((dynamic)edit.Dimension).SuffixString="B.C";
                if(split)((dynamic)edit.Dimension).SubfixString=plan.Label;
                Place(edit.Dimension,plan.Note,cx,cy,radius,edit.Style,plan.Lane,split);
            }
            else
            {
                edit.Dimension=plan.Existing;
                edit.Style=((dynamic)edit.Dimension).Style;held.Add(edit.Style);
                edit.Suffix=(string)((dynamic)edit.Dimension).SuffixString;
                edit.Subfix=(string)((dynamic)edit.Dimension).SubfixString;
                edit.Leader=(double)((dynamic)edit.Dimension).LeaderDistance;
                SetExistingUnits(edit,plan.Places,pairMetric);
                string suffix=WithSuffix(edit.Suffix);
                if(edit.Suffix!=suffix){((dynamic)edit.Dimension).SuffixString=suffix;edit.Changed=true;}
                if(split && !HasLabel(edit.Subfix,plan.Label))
                {
                    // Preserve a custom subfix when upgrading one legacy diameter.
                    ((dynamic)edit.Dimension).SubfixString=String.IsNullOrWhiteSpace(edit.Subfix)
                        ?plan.Label:edit.Subfix.TrimEnd()+"\r"+plan.Label;
                    edit.Changed=true;
                }
                if(plan.Lane==0 && MatchBreakDirection(edit.Dimension,plan.Note))edit.Changed=true;
            }
            if(!RelatedTo(edit.Dimension,target.Circle)||Math.Abs((double)((dynamic)edit.Dimension).Value-expected)>1e-7 ||
                (split && !HasLabel((string)((dynamic)edit.Dimension).SubfixString,plan.Label)))
                throw new InvalidOperationException("The native B.C. attachment, value, or family subfix did not verify.");
        }

        static bool HasLabel(string text,string label)
        {
            return (text??"").Replace("%RT","\n").Split('\r','\n').Any(s=>String.Equals(s.Trim(),label,StringComparison.OrdinalIgnoreCase));
        }

        internal static void Process(object draft,IEnumerable<BoltCircleTarget> targets,RuleBook rules,bool dual,RunReport report,Action<string> progress)
        {
            object sheets=null;
            try
            {
                sheets=((dynamic)draft).Sheets;
                using(var reader=new NativeHole(draft))
                foreach(var group in targets.GroupBy(t=>Identity(t.Circle)))
                {
                    var held=new List<object>();var edits=new List<DiameterEdit>();
                    BoltCircleTarget target=group.First();
                    string label=target.SheetName+", B.C for callout "+target.NoteIndex;
                    try
                    {
                        if(progress!=null)progress("Dimensioning "+label+"...");
                        object sheet=((dynamic)sheets).Item(target.SheetName);held.Add(sheet);
                        object notes=((dynamic)sheet).Balloons;held.Add(notes);
                        var holes=new List<Tuple<Decision,object>>();
                        foreach(var t in group)
                        {
                            object note=((dynamic)notes).Item(t.NoteIndex);held.Add(note);
                            holes.Add(Tuple.Create(Notes.Recognize(rules,reader.Read(note)),note));
                        }
                        object firstNote=holes[0].Item2;
                        var covered=new HashSet<long>(group.SelectMany(t=>t.RepeatedHoleGraphics));
                        int members=(int)((dynamic)target.Circle).Count;
                        if(covered.Count!=members)
                            for(int i=1;i<=members;i++)
                            {
                                object reference=((dynamic)target.Circle).Item(i);held.Add(reference);
                                object graphic=((dynamic)reference).Object;held.Add(graphic);
                                if(covered.Contains(Identity(graphic)))continue;
                                int? quantity;
                                holes.Add(Tuple.Create(Notes.Recognize(rules,reader.Read(firstNote,reference,out quantity)),(object)null));
                            }
                        var plans=PlanDiameters(holes);
                        bool pairMetric=plans.Count>1 || holes.Any(h=>h.Item1.Family=="Jack-screw hole");
                        object dimensions=((dynamic)sheet).Dimensions;held.Add(dimensions);
                        var existing=new List<object>();
                        for(int i=1;i<=(int)((dynamic)dimensions).Count;i++)
                        {
                            object item=((dynamic)dimensions).Item(i);held.Add(item);
                            int type=(int)((dynamic)item).DimensionType;
                            if((type!=4 && type!=5) || !RelatedTo(item,target.Circle))continue;
                            if(!String.IsNullOrEmpty((string)((dynamic)item).OverrideString))
                                throw new InvalidOperationException("Existing diameter has overridden text; left unchanged.");
                            existing.Add(item);
                        }
                        MatchExisting(plans,existing);
                        double cx,cy,r;((dynamic)target.Circle).Circle2d(out cx,out cy,out r);
                        double expected=2*r/(double)((dynamic)target.View).ScaleFactor;
                        int fallbackLane=0;
                        foreach(var plan in plans)
                        {
                            if(plan.Note==null){plan.Note=firstNote;plan.Lane=++fallbackLane;}
                            var edit=new DiameterEdit();edits.Add(edit);
                            ApplyDiameter(plan,edit,dimensions,target,dual,pairMetric,cx,cy,r,expected,held);
                        }
                        // Publish counts only after every family on this circle
                        // verifies. A failure restores the entire group.
                        for(int i=0;i<plans.Count;i++)
                        {
                            var edit=edits[i];
                            if(edit.Created)report.BcDimensionsCreated++;
                            else if(edit.Changed)report.BcDimensionsUpdated++;
                            else report.BcDimensionsExisting++;
                            string source=plans.Count>1?target.SheetName+", shared B.C":label;
                            report.Details.Add(source+": "+plans[i].Places+"-place inch smart diameter"+
                                (plans[i].Label==null?"":" "+plans[i].Label)+".");
                        }
                    }
                    catch(Exception error)
                    {
                        for(int i=edits.Count-1;i>=0;i--)
                            try{edits[i].Restore();}
                            catch(Exception cleanup){report.Errors++;report.Details.Add(label+": dimension restoration needs review: "+cleanup.Message);}
                        report.Review++;report.BcDimensionsReview++;
                        report.Details.Add(label+": dimension left for review: "+error.Message);
                    }
                    finally{for(int i=held.Count-1;i>=0;i--)Com.Release(held[i]);}
                }
            }
            finally{Com.Release(sheets);}
        }

        internal static bool RelatedTo(object dimension,object circle)
        {
            int count;((IBcDimension)dimension).GetRelatedCount(out count);
            for(int i=0;i<count;i++)
            {
                object reference=null;double x,y,z;bool key;
                try
                {((IBcDimension)dimension).GetRelated(i,out reference,out x,out y,out z,out key);
                    if(reference!=null&&Identity(reference)==Identity(circle))return true;}
                finally{Com.Release(reference);}
            }
            return false;
        }

        internal static void ApplyPresentation(object style)
        {
            using(var stream=typeof(BoltCircleDimensions).Assembly.GetManifestResourceStream("TurboCallout.DimensionStandard"))
            {
                if(stream==null)throw new InvalidOperationException("Embedded dimension standard is missing.");
                foreach(var p in XDocument.Load(stream).Root.Elements("Property"))
                {
                    string type=(string)p.Attribute("type"),value=(string)p.Attribute("value");
                    object parsed=type=="System.Boolean"?(object)Boolean.Parse(value):type=="System.Double"?
                        (object)Double.Parse(value,CultureInfo.InvariantCulture):type=="System.String"?(object)value:
                        (object)Int32.Parse(value,CultureInfo.InvariantCulture);
                    Property.Set(style,(string)p.Attribute("name"),parsed);
                }
            }
        }

        static void Place(object dimension,object note,double cx,double cy,double radius,object style,int lane,bool labeled)
        {
            double x,y,z;int type,handle;
            // Attached callouts return (0,0) from GetFreeSpacePoint/GetVertex.
            // Native key point 1 is the leader elbow, including after filling.
            if(!(bool)((dynamic)note).Leader||!(bool)((dynamic)note).BreakLine||(int)((dynamic)note).KeyPointCount<3)
                throw new InvalidOperationException("Callout has no usable leader elbow for nearby dimension placement.");
            ((IBcNotePosition)note).GetKeyPoint(1,out x,out y,out z,out type,out handle);
            double xmin,ymin,xmax,ymax;((dynamic)note).Range(out xmin,out ymin,out xmax,out ymax);
            double height=(double)((dynamic)style).Height*(double)((dynamic)dimension).TextScale;
            // Outside the entire note's range leaves room for stacked dual text
            // and multiline manufacturing instructions without changing the note.
            double gap=height*(3+(labeled?2:0)+5*lane);
            double targetY=y>=cy?Math.Max(y,ymax)+gap:Math.Min(y,ymin)-gap;
            double dx=x-cx,dy=targetY-cy,distance=Math.Sqrt(dx*dx+dy*dy);
            if(!BoltCircleGeometry.Finite(distance)||distance<=radius+height)
                throw new InvalidOperationException("Callout is too close to the B.C center for a clear outside diameter leader.");
            double angle=Math.Atan2(dy,dx);if(angle<0)angle+=2*Math.PI;
            // For a radial diameter, TrackDistance is the radial angle (radians),
            // NOT a linear distance. BreakDistance is the radial extension past
            // the circumference. These match Greg's native Smart Dimension.
            ((dynamic)dimension).TrackDistance=angle;
            // This is the radial-dimension break mode, not the side of the
            // drawing. Switching it to Left reverses the radial extension.
            // TrackDistance selects the radial direction; signed LeaderDistance
            // below selects the horizontal break direction independently.
            ((dynamic)dimension).BreakPosition=1;
            ((dynamic)dimension).BreakDistance=distance-radius;
            ((dynamic)dimension).TerminatorPosition=true;
            // Applying the style alone leaves SE's initial cached break length
            // until save/reopen. Set it after the leader exists so the first
            // display and reopened drawing both use the reference 1.5 heights.
            ((dynamic)dimension).LeaderDistance=MatchLength(note,height*(double)((dynamic)style).LeaderLineLength);
            if(!(bool)((dynamic)dimension).Leader||Math.Abs((double)((dynamic)dimension).TrackDistance-angle)>1e-6||
                Math.Abs((double)((dynamic)dimension).BreakDistance-(distance-radius))>1e-6)
                throw new InvalidOperationException("Native dimension leader placement did not persist.");
            double actualX,actualY,actualZ;int actualType,actualHandle;
            ((IBcDimension)dimension).GetKeyPoint(3,out actualX,out actualY,out actualZ,out actualType,out actualHandle);
            if(Math.Abs(actualY-targetY)>1e-6||Math.Abs(actualX-x)>12*height)
                throw new InvalidOperationException("B.C text did not land beside its associated callout.");
        }
    }
}
