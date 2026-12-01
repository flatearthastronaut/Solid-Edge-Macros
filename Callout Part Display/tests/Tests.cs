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
        try { DisplaySettings.Apply(part, Marker.Phantom); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && a.DeriveDisplayAsReferenceFromAsm && !a.DisplayAsReference &&
            a.VisibleEdgeStyleName == "Visible", "Restore partially edited first body");
        Check(!b.DeriveDisplayAsReferenceFromAsm && b.DisplayAsReference && b.VisibleEdgeStyleName == "Custom",
            "Restore mixed original settings");

        Check(DisplaySettings.Apply(part, Marker.Reference), "Apply reference override");
        Check(!a.DeriveDisplayAsReferenceFromAsm && !b.DeriveDisplayAsReferenceFromAsm &&
            a.DisplayAsReference && b.DisplayAsReference, "Explicit reference on all bodies");
        Check(a.VisibleEdgeStyleName == "Visible" && b.VisibleEdgeStyleName == "Custom", "Retain each REF style");
        b.RejectPhantom = false;
        Check(DisplaySettings.Apply(part, Marker.Phantom) && a.VisibleEdgeStyleName == "Phantom" &&
            b.VisibleEdgeStyleName == "Phantom", "Apply Phantom across occurrence");
        int writes = part.Writes + a.Writes + b.Writes;
        Check(!DisplaySettings.Apply(part, Marker.Reference) && !DisplaySettings.Apply(part, Marker.Phantom) &&
            writes == part.Writes + a.Writes + b.Writes, "Rerun and REF after UC make no redundant edits");
        Check(other.Writes == 0, "Sibling occurrence untouched");
        Console.WriteLine("{0} checks passed.", count);
    }
}
