using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        // The routing graph ends at the fitting's *inside* flow bore and the
        // plate spotface. Neither identifies the engaged pair of threads.
        // Measure from the inserted tip back toward the body of the fitting.
        sealed class StemBand
        {
            public readonly Surface Wall;
            public readonly double Low,High;

            public StemBand(Mouth stem,TraceEngine body,Surface wall)
            {
                Wall=wall;
                double a=(body.placement.World(Rim(wall,false))-stem.Point).Dot(stem.Inward);
                double b=(body.placement.World(Rim(wall,true))-stem.Point).Dot(stem.Inward);
                Low=Math.Min(a,b);
                High=Math.Max(a,b);
            }

            public bool Engages(StemBand tap)
            {
                return Math.Min(High,tap.High)-Math.Max(0,Math.Max(Low,tap.Low))>Position;
            }

            // Imported cylinders can be split into two half faces. Identical
            // IDs or designations alone cannot merge separate thread bands.
            public bool SameBand(StemBand other)
            {
                return Math.Abs(Low-other.Low)<.0001 && Math.Abs(High-other.High)<.0001 &&
                    Wall.Diameter(2*other.Wall.Radius) && Wall.Coaxial(other.Wall);
            }
        }

        // Accept only explicit pitch and recognizable straight thread series.
        // Nominal dimensions stay in the units of their standard. A table
        // name, face color or measured cylinder diameter never supplies pitch.
        sealed class FittingThread
        {
            static readonly Regex Inch=new Regex(
                @"^(?<size>(?:(?<whole>\d+)[ -])?(?<num>\d+)/(?<den>\d+)|\d*\.?\d+)-(?<pitch>\d+(?:\.\d+)?)(?<series>UNEF|UNF|UNC|UNS|UN)(?:-?[123](?<fit>A|B))?$",
                RegexOptions.CultureInvariant);
            static readonly Regex Metric=new Regex(
                @"^M(?<size>\d+(?:\.\d+)?)X(?<pitch>\d+(?:\.\d+)?)(?:-?(?<fit>[0-9][GH]))?$",
                RegexOptions.CultureInvariant);

            public string Series;
            public decimal Nominal,Pitch;
            public bool? Left;

            static bool Number(string text,out decimal value)
            {
                return Decimal.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value) && value>0;
            }

            public static FittingThread Read(Surface wall,bool male)
            {
                if (wall==null || wall.ThreadConflict || String.IsNullOrWhiteSpace(wall.Thread)) return null;
                string value=Regex.Replace(wall.Thread.Trim().ToUpperInvariant(),@"\s+"," ").Replace('\u00d7','X');
                bool? left=wall.ThreadLeft;
                if (value.EndsWith("LH") || value.EndsWith("RH"))
                {
                    bool namedLeft=value.EndsWith("LH");
                    if (left.HasValue && left.Value!=namedLeft) return null;
                    left=namedLeft;
                    value=value.Substring(0,value.Length-2).TrimEnd(' ','-');
                }
                bool metric=value.StartsWith("M",StringComparison.Ordinal);
                string standard=(wall.ThreadStandard??"").ToUpperInvariant().Replace(" ","");
                if (standard!="" && (metric ? standard!="METRIC" && standard!="ISOMETRIC" && standard!="ANSIMETRIC" :
                    standard!="INCH" && standard!="ANSIINCH" && standard!="UNIFIED")) return null;
                // Keep the separator in a mixed number such as 1 1/16-12 UN.
                value=Regex.Replace(value,@"(?<!\d) | (?!\d)","");
                var match=(metric?Metric:Inch).Match(value);
                if (!match.Success) return null;
                var fit=match.Groups["fit"].Value;
                if (!metric && fit!="" && fit!=(male?"A":"B")) return null;
                decimal size,pitch;
                if (!Number(match.Groups["pitch"].Value,out pitch)) return null;
                if (match.Groups["den"].Success)
                {
                    decimal n,d,whole=0;
                    if (!Number(match.Groups["num"].Value,out n) || !Number(match.Groups["den"].Value,out d) ||
                        n>=d || (match.Groups["whole"].Success && !Number(match.Groups["whole"].Value,out whole))) return null;
                    size=whole+n/d;
                }
                else if (!Number(match.Groups["size"].Value,out size)) return null;
                return new FittingThread {Series=metric?"M":match.Groups["series"].Value,Nominal=size,Pitch=pitch,Left=left};
            }

            public bool Conflicts(FittingThread other)
            {
                return Nominal!=other.Nominal || Pitch!=other.Pitch || Series!=other.Series ||
                    (Left.HasValue && other.Left.HasValue && Left!=other.Left);
            }

            public static string Label(Surface wall,FittingThread thread)
            {
                if (wall==null || String.IsNullOrWhiteSpace(wall.Thread)) return "unknown";
                string label=wall.Thread.Trim();
                if (thread==null) return label+" (unverified)";
                if (!thread.Left.HasValue) return label+" (hand unknown)";
                if (label.EndsWith("LH",StringComparison.OrdinalIgnoreCase) ||
                    label.EndsWith("RH",StringComparison.OrdinalIgnoreCase)) return label;
                return label+(thread.Left.Value?" LH":" RH");
            }
        }

        static void CheckFittingThreads(Mouth stem,Mouth port)
        {
            var receiver=port.Path.Body;
            var fitting=stem.Path.Body;
            // The clamp's matched wall is already the inserted bore. On the
            // plate discard other features (including larger threaded lands)
            // and require the very same tap geometry used by ConnectExternal.
            var size=SizeOfPort(port.Face);
            var taps=port.Path.SidePort ? new[]{port.Face} :
                port.Path.Faces.Where(f=>size!=null && size.IsTap(f) && f.Coaxial(port.Face) &&
                    Enters(stem,receiver,f)).ToArray();
            var female=taps.Length==1 ? taps[0] : null;
            Surface male=null;
            bool ambiguous=female==null;
            if (female!=null)
            {
                var tap=new StemBand(stem,receiver,female);
                var bands=fitting.adjacent.Keys.Where(s=>!s.Inside && s.Kind==Surface.Cylinder &&
                    s.Radius>stem.Face.Radius && s.Coaxial(stem.Face) &&
                    (s.ThreadConflict || !String.IsNullOrWhiteSpace(s.Thread)))
                    .Select(s=>new StemBand(stem,fitting,s)).Where(b=>b.Engages(tap))
                    .OrderBy(b=>b.Wall.Id).ToArray();
                if (bands.Length!=0)
                {
                    var first=bands[0];
                    ambiguous=bands.Any(b=>!first.SameBand(b) || b.Wall.ThreadConflict ||
                        b.Wall.Thread!=first.Wall.Thread || b.Wall.ThreadLeft!=first.Wall.ThreadLeft ||
                        b.Wall.ThreadStandard!=first.Wall.ThreadStandard);
                    if (!ambiguous) male=first.Wall;
                }
            }

            var tapThread=FittingThread.Read(female,false);
            var stemThread=FittingThread.Read(male,true);
            bool both=tapThread!=null && stemThread!=null;
            bool mismatch=both && tapThread.Conflicts(stemThread);
            bool matched=both && !mismatch && tapThread.Left.HasValue && stemThread.Left.HasValue;
            // Keep the matched pair in the scan for trace and preview lookup.
            // Only uncertain threads and conflicts need action here. Concrete
            // seal and plug findings are generated by their own checks.
            string check=mismatch?"Thread mismatch":"Fitting";
            string status=mismatch?"Error":matched?"Matched":"Review";
            string evidence="Port "+FittingThread.Label(female,tapThread)+", fitting "+FittingThread.Label(male,stemThread)+".";
            string detail=mismatch ? "Thread mismatch. "+evidence :
                matched ? "Threads match "+FittingThread.Label(female,tapThread)+"." :
                ambiguous ? "Thread unverified. Multiple or unclear thread surfaces. Verify thread, seating and seal." :
                "Thread unverified. "+evidence+" Verify thread, seating and seal.";
            var row=receiver.Add(status,check,female??port.Face,detail);
            row.Focus=female==null?port.Local:female.Mid;
            row.External=true;
            row.Against=male??stem.Face;
        }
    }
}
