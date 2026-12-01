using System;
using System.Collections.Generic;
using CalloutPartDisplay;
using Hammill.Automation;

// A ModelMember container propagates writes to its children but returns
// false/empty on reads in the 21930 draft. Reproduce that API behavior here.
internal sealed class Members : List<Member>
{
    public Member Item(int oneBased) { return this[oneBased - 1]; }
}

internal sealed class Member
{
    public string RoadMap { get; set; }
    public string ComponentName { get; set; }
    public string FileName { get; set; }
    public bool IsAlternatePosition { get; set; }
    public bool IsPrimaryAlternatePosition { get; set; }
    public string AlternatePositionMemberName { get; set; }
    public int ComponentType { get; set; }
    public Member ImmediateParent { get; set; }
    public Members ModelMembers { get; private set; }
    private bool derive, reference;
    private string style;
    internal bool RejectPhantom;
    internal int Writes;

    internal Member(int type, bool derive, bool reference, string style, params Member[] children)
    {
        ComponentType = type;
        this.derive = derive;
        this.reference = reference;
        this.style = style;
        ModelMembers = new Members();
        foreach (Member child in children) { ModelMembers.Add(child); child.ImmediateParent = this; }
    }

    public bool DeriveDisplayAsReferenceFromAsm
    {
        get { return ModelMembers.Count == 0 && derive; }
        set
        {
            Writes++;
            derive = value;
            foreach (Member child in ModelMembers) child.DeriveDisplayAsReferenceFromAsm = value;
        }
    }

    public bool DisplayAsReference
    {
        get { return ModelMembers.Count == 0 && reference; }
        set
        {
            Writes++;
            if (DeriveDisplayAsReferenceFromAsm) throw new InvalidOperationException("Reference is inherited.");
            reference = value;
            foreach (Member child in ModelMembers) child.DisplayAsReference = value;
        }
    }

    public string VisibleEdgeStyleName
    {
        get { return ModelMembers.Count == 0 ? style : ""; }
        set
        {
            Writes++;
            if (RejectPhantom && value == "Phantom") throw new InvalidOperationException("Style rejected.");
            style = value;
            foreach (Member child in ModelMembers) child.VisibleEdgeStyleName = value;
        }
    }
}

internal sealed class View
{
    public int DrawingViewType { get; set; }
    public Members ModelMembers { get; set; }
}

internal static class Tests
{
    private static int count;
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        count++;
    }

    public static void Main()
    {
        Check(Engine.ReadMarker(null, "", "NOTE (%ref)", null) == Marker.Reference, "Read prefix");
        Check(Engine.ReadMarker("%REF", "PART\r\n%UC.") == Marker.Phantom, "Combined markers");
        Check(Engine.ReadMarker("", "", "", "%uc") == Marker.Phantom, "Read suffix");
        Check(Engine.ReadMarker("%%UC", "%REF_ONLY", "%UCS", "%REFERENCE") == Marker.None, "Ignore unrelated tokens");
        var a = new Member(7, true, false, "Visible");
        var b = new Member(7, false, true, "Custom");
        var part = new Member(1, false, false, "", a, b);
        var other = new Member(1, true, false, "Visible");
        var nested = new Member(0, false, false, "", part, other);
        using (var scope = new ComScope())
        {
            Check(ReferenceEquals(Engine.OwningPart(a, scope), part), "Find exact part in subassembly");
            Check(ReferenceEquals(Engine.OwningPart(part, scope), part), "Direct part target");
            bool skipped = false;
            try { Engine.OwningPart(nested, scope); }
            catch (InvalidOperationException) { skipped = true; }
            Check(skipped, "Reject assembly-only target");
        }
        b.RejectPhantom = true;
        bool rejected = false;
        try { DisplaySettings.Apply(new[] { part }, Marker.Phantom); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && a.DeriveDisplayAsReferenceFromAsm && !a.DisplayAsReference &&
            a.VisibleEdgeStyleName == "Visible", "Restore partially edited first body");
        Check(!b.DeriveDisplayAsReferenceFromAsm && b.DisplayAsReference && b.VisibleEdgeStyleName == "Custom",
            "Restore mixed original settings");

        Check(DisplaySettings.Apply(new[] { part }, Marker.Reference), "Apply reference override");
        Check(!a.DeriveDisplayAsReferenceFromAsm && !b.DeriveDisplayAsReferenceFromAsm &&
            a.DisplayAsReference && b.DisplayAsReference, "Explicit reference on all bodies");
        Check(a.VisibleEdgeStyleName == "Visible" && b.VisibleEdgeStyleName == "Custom", "Retain each REF style");
        b.RejectPhantom = false;
        Check(DisplaySettings.Apply(new[] { part }, Marker.Phantom) && a.VisibleEdgeStyleName == "Phantom" &&
            b.VisibleEdgeStyleName == "Phantom", "Apply Phantom across occurrence");
        int writes = part.Writes + a.Writes + b.Writes;
        Check(!DisplaySettings.Apply(new[] { part }, Marker.Reference) && !DisplaySettings.Apply(new[] { part }, Marker.Phantom) &&
            writes == part.Writes + a.Writes + b.Writes, "Rerun and REF after UC make no redundant edits");
        Check(other.Writes == 0, "Sibling occurrence untouched");
        TestSectionSegments();
        Console.WriteLine("{0} checks passed.", count);
    }

    private static Member Root(out Member part)
    {
        part = new Member(1, true, false, "Visible") { RoadMap = "/2/9/", ComponentName = "body.par:1" };
        var repeated = new Member(1, true, false, "Visible") { RoadMap = "/2/8/", ComponentName = "body.par:2" };
        var inner = new Member(0, false, false, "", repeated, part) { RoadMap = "/2/", ComponentName = "unit.asm:2" };
        var otherPart = new Member(1, true, false, "Visible") { RoadMap = "/1/9/", ComponentName = "body.par:1" };
        var otherInner = new Member(0, false, false, "", otherPart) { RoadMap = "/1/", ComponentName = "unit.asm:1" };
        return new Member(0, false, false, "", otherInner, inner) { FileName = "assembly.asm" };
    }

    private static void TestSectionSegments()
    {
        Member first, attached, third, alternate;
        var view = new View { DrawingViewType = 8, ModelMembers = new Members {
            Root(out first), Root(out attached), Root(out third), Root(out alternate) } };
        view.ModelMembers[3].IsAlternatePosition = true;
        first.ImmediateParent.ModelMembers.Reverse();
        using (var scope = new ComScope())
        {
            var targets = SectionMembers.ForOccurrence(view, attached, scope);
            Check(targets.Count == 3 && targets[0] == first && targets[1] == attached && targets[2] == third,
                "Resolve the leader occurrence in every cut segment across reordered nested assemblies");
            DisplaySettings.Apply(new[] { attached }, Marker.Reference);
            int attachedWrites = attached.Writes;
            third.VisibleEdgeStyleName = "Custom";
            Check(DisplaySettings.Apply(targets, Marker.Reference) && attached.Writes == attachedWrites &&
                first.DisplayAsReference && third.DisplayAsReference && third.VisibleEdgeStyleName == "Custom",
                "Repair missing segments of an existing REF and retain each segment's edge style");
            third.RejectPhantom = true;
            bool rejected = false;
            try { DisplaySettings.Apply(targets, Marker.Phantom); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected && first.VisibleEdgeStyleName == "Visible" && attached.VisibleEdgeStyleName == "Visible" &&
                third.VisibleEdgeStyleName == "Custom", "Roll back other segments if one rejects the change");
            third.RejectPhantom = false;
            Check(DisplaySettings.Apply(targets, Marker.Phantom) && !DisplaySettings.Apply(targets, Marker.Phantom) &&
                first.VisibleEdgeStyleName == "Phantom" && third.VisibleEdgeStyleName == "Phantom" &&
                attached.VisibleEdgeStyleName == "Phantom" && alternate.Writes == 0, "UC across segments and rerun");

            view.DrawingViewType = 1;
            var principal = SectionMembers.ForOccurrence(view, attached, scope);
            Check(principal.Count == 1 && principal[0] == attached, "Principal view uses only the attached occurrence");
            view.DrawingViewType = 4;
            third.RoadMap = "/not-the-same-occurrence/";
            bool missing = false;
            try { SectionMembers.ForOccurrence(view, attached, scope); }
            catch (InvalidOperationException) { missing = true; }
            Check(missing, "Report a missing segment occurrence before writing");
            third.RoadMap = attached.RoadMap;
            third.ImmediateParent.ModelMembers[0].RoadMap = third.RoadMap;
            bool ambiguous = false;
            try { SectionMembers.ForOccurrence(view, attached, scope); }
            catch (InvalidOperationException) { ambiguous = true; }
            Check(ambiguous, "Reject an ambiguous native occurrence path");
        }
    }
}
