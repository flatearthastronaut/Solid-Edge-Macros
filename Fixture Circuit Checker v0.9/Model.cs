using System;
using System.Collections.Generic;

namespace FixtureChecker
{
    internal sealed class Surface
    {
        public const int Plane = 6, Cone = 7, Cylinder = 10;
        public int Id, Kind;
        public string Feature, Thread, ThreadStandard, Selection;
        // Native thread evidence follows this face ID and survives an
        // occurrence copy. Missing hand data must never default to right hand.
        public bool? ThreadLeft;
        public bool ThreadConflict;
        string color;
        public string Color
        {
            get { return color ?? ""; }
            set { color = CircuitPalette.Name(value); }
        }
        public string ClearanceCircuit { get { return InferredCircuit ?? Circuit; } }
        public string InferredCircuit;
        // An interrupted SAE spotface may have several walls sharing a
        // floor with other ports. Keep only the verified local tap ID.
        public int? ClearanceTapId;
        // A closed edge on a native counterdrill can be the complete rim
        // of a drilled access opening through a curved outer surface.
        public int[] ClosedEdges;
        public int? AccessWallId;
        public bool Counterdrill, NativeHole, Inside;
        public double[] Low, High, Axis, Origin;
        public double Radius;
        // Native annular section evidence, in inches. A bounding box alone
        // is never enough to identify a piston seal.
        public double RingInsideRadius;
        public int[] Edges;
        // Geometry arrays are read-only after the native snapshot. Instance
        // identity must still be distinct for joints, filters and highlighting.
        public Surface ForOccurrence(string name)
        {
            var copy = (Surface)MemberwiseClone();
            copy.Selection = name;
            return copy;
        }
        public string Caption { get { return Feature + "  [" + Id + "]"; } }
        public V Mid { get { return (new V(Low) + new V(High)) * .5; } }
        public V Point { get { return Origin == null ? Mid : new V(Origin); } }
        public V Normal { get { return new V(Axis); } }
        public bool Diameter(double d) { return Kind == Cylinder && Math.Abs(2 * Radius - d) < .0001; }
        public bool Coaxial(Surface b)
        {
            return Kind == Cylinder && b.Kind == Cylinder && Math.Abs(Normal.Dot(b.Normal)) > .99999
                && (Point - b.Point).Radial(Normal) < .0005;
        }
        public string Circuit { get { return Color; } }
    }

    // Lengths are in inches throughout the analysis. Direction vectors are
    // dimensionless. This small value type avoids allocating arrays per match.
    internal struct V
    {
        public readonly double X, Y, Z;
        public V(double x, double y, double z) { X = x; Y = y; Z = z; }
        public V(double[] a) : this(a[0], a[1], a[2]) { }
        public static V operator +(V a, V b) { return new V(a.X+b.X, a.Y+b.Y, a.Z+b.Z); }
        public static V operator -(V a, V b) { return new V(a.X-b.X, a.Y-b.Y, a.Z-b.Z); }
        public static V operator *(V a, double b) { return new V(a.X*b, a.Y*b, a.Z*b); }
        public double Dot(V b) { return X*b.X + Y*b.Y + Z*b.Z; }
        public double Length { get { return Math.Sqrt(Dot(this)); } }
        public double Radial(V axis) { return (this - axis * Dot(axis)).Length; }
        public double[] Metres() { return new[] { X*.0254, Y*.0254, Z*.0254 }; }
    }

    internal sealed class Pose
    {
        public V X = new V(1,0,0), Y = new V(0,1,0), Z = new V(0,0,1), Offset;
        public Pose() { }
        public Pose(double[] m)
        {
            X = new V(m[0],m[1],m[2]);
            Y = new V(m[4],m[5],m[6]);
            Z = new V(m[8],m[9],m[10]);
            Offset = new V(m[12],m[13],m[14]) * (1/.0254);
            if (!(Math.Abs(X.Length-1) < 1e-6 && Math.Abs(Y.Length-1) < 1e-6 &&
                    Math.Abs(Z.Length-1) < 1e-6 && Math.Abs(X.Dot(Y)) < 1e-6 &&
                    Math.Abs(X.Dot(Z)) < 1e-6 && Math.Abs(Z.Dot(Y)) < 1e-6 && Offset.Length < 1e10))
                throw new InvalidOperationException("Invalid component transform. Check its placement.");
        }
        public V Rotate(V d) { return X*d.X + Y*d.Y + Z*d.Z; }
        public V World(V p) { return Offset + Rotate(p); }
        public bool SamePlacement(Pose other)
        {
            return other != null && (Offset-other.Offset).Length < 1e-6 && (X-other.X).Length < 1e-7 &&
                (Y-other.Y).Length < 1e-7 && (Z-other.Z).Length < 1e-7;
        }
    }

    internal sealed class Hardware
    {
        public string Name, FileName, Family, Problem;
        public bool InvalidPlugBody;
        public Pose Pose;
        public V? Center, LocalRingSpan;
        public List<Surface> Bores = new List<Surface>();
        public bool Valid { get { return String.IsNullOrEmpty(Problem) && Pose != null; } }
        public bool Ring { get { return IsRing(Family); } }
        // Older files have no material suffix. Their face-seal
        // identity needs independent size evidence. Keep the .500 model's
        // normal air-plunger classification for all other checks.
        public string LegacyFaceFamily
        {
            get
            {
                if (String.Equals(FileName,"O-RING 250 OD.par",StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(FileName,"O-RING .250 OD.par",StringComparison.OrdinalIgnoreCase)) return "P4300 250";
                if (String.Equals(FileName,"O-RING .500 OD.par",StringComparison.OrdinalIgnoreCase)) return "P4300 500";
                if (String.Equals(FileName,"O-RING 438 OD.par",StringComparison.OrdinalIgnoreCase)) return "P4300 438";
                return null;
            }
        }

        public static bool IsRing(string family)
        {
            return family!=null && (family.StartsWith("P4300") || family=="Other ring" ||
                family=="AS seal" || family=="Tube seal");
        }

        // Keep the HP5ON model distinct until its bearing face is located.
        // It fits the same port as SAE PLUG-2 but has a different origin
        // and axis direction. Occurrence display names can be reassigned.
        public const string Hp5on = "SAE #2 HP5ON";

        public static bool IsSaePlug(string family)
        {
            return family == "SAE #2" || family == Hp5on || family == "SAE #4" ||
                family == "SAE #6" || family == "SAE #8" || family == "SAE #10";
        }

        public static bool IsPlug(string family)
        {
            return IsSaePlug(family) || (family != null && family.StartsWith("Koenig ",StringComparison.Ordinal));
        }

        // Use the same file-first identification for the parts picker,
        // circuits-only mode and hardware inventory, even on renamed instances.
        public static string FamilyOf(string part, string occurrence)
        {
            string family = Identify(System.IO.Path.GetFileName(part) ?? "");
            return family != "" ? family : Identify(occurrence ?? "");
        }

        // These are library families with specific datum conventions. Do not
        // infer an O-ring size or plug type from an arbitrary occurrence suffix.
        public static string Identify(string name)
        {
            string file = name.Split(':')[0].Trim().ToUpperInvariant();
            if (file.EndsWith(".PAR")) file = file.Substring(0, file.Length-4);
            switch (file)
            {
                case "SAE PLUG-2": return "SAE #2";
                case "2_HP5ON-S_1": return Hp5on;
                case "SAE PLUG-4": return "SAE #4";
                case "SAE PLUG-6": return "SAE #6";
                case "SAE PLUG-8": return "SAE #8";
                case "SAE PLUG-10": return "SAE #10";
                case "4 C5BU-S (DETAILED)": return "SAE #4 elbow";
                case "MB-850-050": return "Koenig 5 mm";
                case "MB-850-070": return "Koenig 7 mm";
                case "MB-850-080": return "Koenig 8 mm";
                case "MB-850-100": return "Koenig 10 mm";
                case "MB-850-120": return "Koenig 12 mm";
                case "MB-850-060": return "Koenig 6 mm";
                case "CLR-0460-832-TBC": return "Hydraulic";
                case "JNA010-W": return "Air";
                case "O-RING 375 OD P4300": case "O-RING .375 OD P4300": return "P4300";
            }
            if (file.StartsWith("FITTING ASSY, STRAIGHT ") && file.EndsWith(".ASM")) return "SAE #4 straight";
            if (file.StartsWith("FITTING ASSY, 90DEG ") && file.EndsWith(".ASM")) return "SAE #4 angle";
            switch (file.Replace('_',' ').Replace(" ."," "))
            {
                case "O-RING 250 OD P4300": return "P4300 250";
                case "O-RING 375 OD": case "O-RING 375 OD P4300": return "P4300";
                case "O-RING 438 OD P4300": return "P4300 438";
                case "O-RING 500 OD P4300": return "P4300 500";
                case "O-RING 625 OD P4300": return "P4300 625";
            }
            if (file.StartsWith("OBS") || file.StartsWith("REF_") || file.StartsWith("UC_")) return "";
            if (file == "O-RING .500 OD") return "AS seal";
            if (file.StartsWith("O-RING") || file.StartsWith("O RING")) return "Other ring";
            if (file.StartsWith("O_BANJO TUBE")) return "Tube seal";
            if (file.StartsWith("BANJO TUBE")) return "Banjo";
            if (file.StartsWith("14-6209-01")) return "Clamp";
            if (file.Contains("SPACER") || file.Contains("LOCATOR") && file.Contains("BLOCK")) return "Transfer";
            return "";
        }
    }

    // An unselected component can obscure a port. Its range is enough to
    // request a joint inspection, never enough to report a seal or a flow path.
    internal sealed class MateRange
    {
        public string Name;
        public V Low, High;

        public bool Covers(V point, V axis, double radius, double tolerance)
        {
            // The mate must extend outside the deck, opposite the inward
            // drilling direction. Coincident stock on the plate side cannot
            // provide the opposing surface even if its range spans the port.
            var outside = new V(axis.X>=0 ? Low.X : High.X, axis.Y>=0 ? Low.Y : High.Y,
                axis.Z>=0 ? Low.Z : High.Z);
            if ((outside-point).Dot(axis) >= -1e-6) return false;
            // The projection of a circle on coordinate i has half-width
            // r * sqrt(1 - axis[i]^2), including on a rotated occurrence.
            return Covers(point.X,axis.X,radius,Low.X,High.X,tolerance) &&
                   Covers(point.Y,axis.Y,radius,Low.Y,High.Y,tolerance) &&
                   Covers(point.Z,axis.Z,radius,Low.Z,High.Z,tolerance);
        }

        static bool Covers(double p,double a,double r,double low,double high,double tolerance)
        {
            double half = r*Math.Sqrt(Math.Max(0,1-a*a));
            return low <= p-half+tolerance && high >= p+half-tolerance;
        }
    }

    internal sealed class Inventory
    {
        public Pose Plate = new Pose();
        public List<Hardware> Parts = new List<Hardware>();
        public List<string> Warnings = new List<string>();
        public List<MateRange> Unselected = new List<MateRange>();
        public List<MateRange> SupportRanges = new List<MateRange>();
        public List<List<Surface>> SupportParts = new List<List<Surface>>();
        public Dictionary<string,ScanLocation> SupportLocations = new Dictionary<string,ScanLocation>();
    }

    internal sealed class IntegrityFinding
    {
        public string Status, Circuit, Check, Detail;
        public string InvalidSolidName;
        public string SensingFeedColor;
        public bool DeadEnd, MissingMate, ClampSealReview, AlignedPort, PlugDepthReview;
        // A branch may stop at a joint even when other branches still flow.
        // DeadEnd is reserved for the entire traced path.
        public bool BlockedJoint;
        public bool External;
        public Surface First, Against;
        public Surface[] Members;
        // Local face pairs for this occurrence only, populated when the
        // piston trace confirms the intended entrances to a chamber.
        public long[] ChamberOpenings;
        public int[] PlungerProfile;
        public V Focus;
        public Hardware Mate;
        public int MateFace;
    }
}
