using System;
using System.Reflection;
using Hammill.MacroLauncher;

internal static class SubfixCycleTests
{
    private static void Reject(Action action, string message, Action<bool,string> check)
    {
        try { action(); } catch (InvalidOperationException) { check(true, message); return; }
        check(false, message);
    }

    internal static void Run(Action<bool,string> check)
    {
        var dim = new CycleTestDimension { SubfixString = null, SubfixAlignment = 2, DisplayType = 6 };
        var selection = new CycleTestSelection { Values = new object[] { dim } };
        var doc = new CycleTestDocument { SelectSet = selection };
        var app = new CycleTestApplication { ActiveDocument = doc };
        var addin = new Addin();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Addin).GetField("hostApplication",flags).SetValue(addin,app);
        var command = typeof(Addin).GetMethod("OnCommand",flags);
        foreach (string expected in new[] { "TYP(2)", "TYP(3)", "TYP(4)", "B.C.", "INT", "S.C.", "", "TYP(2)" })
        {
            command.Invoke(addin,new object[] { Addin.SubfixCommand });
            check(dim.SubfixString == expected && dim.SubfixAlignment == 1 && selection.Item(1) == dim,
                "Cycle Subfix advances with centered alignment to '" + expected + "'");
            check(dim.PrefixString=="PREFIX" && dim.SuffixString==" B.C" && dim.SuperfixString=="TOP" && dim.SubfixString2=="BOTTOM" &&
                dim.DisplayType==6 && dim.TrackDistance==.023 && dim.PrimaryLowerTolerance=="-.006", "other dimension fields survive subfix edits");
        }
        dim.SubfixString=" b.c. ";
        SubfixCycle.Run(app);
        check(dim.SubfixString=="INT", "manual edits set the next step without hidden state");
        dim.SubfixString="TYP(2) KEEP"; dim.SubfixAlignment=2;
        Reject(()=>SubfixCycle.Run(app),"custom wording is protected",check);
        check(dim.SubfixString=="TYP(2) KEEP" && dim.SubfixAlignment==2,"custom wording and alignment are unchanged");
        dim.SubfixString="TYP(3)"; dim.IgnoreCenter=true;
        Reject(()=>SubfixCycle.Run(app),"ignored centering is detected",check);
        check(dim.SubfixString=="TYP(3)" && dim.SubfixAlignment==2,"partial change rolls back text and alignment");
        dim.IgnoreCenter=false;
        selection.Values = new object[0];
        Reject(()=>SubfixCycle.Run(app),"empty selection rejected",check);
        selection.Values = new object[] { dim, dim };
        Reject(()=>SubfixCycle.Run(app),"multiple selections rejected",check);
        selection.Values = new object[] { dim }; dim.Type=0;
        Reject(()=>SubfixCycle.Run(app),"non-dimension rejected",check);
        doc.Type=3;
        Reject(()=>SubfixCycle.Run(app),"non-draft rejected",check);
        var ribbon = new RibbonTarget();
        addin.RegisterButton(ribbon,"{08244193-B78D-11D2-9216-00C04F79BE98}",Addin.SubfixCommand,"cycle-subfix",
            Addin.SubfixCaption,"Drafting",SubfixCycle.Description,IconResources.SubfixImage);
        check(ribbon.CommandId==4 && ribbon.SmallImage==14 && ribbon.LargeImage==15 && ribbon.Names.Contains("\nCycle Subfix\n"),
            "Cycle Subfix uses its own built-in command and icon pair");
    }
}
