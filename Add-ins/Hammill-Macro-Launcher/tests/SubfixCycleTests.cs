using System;
using System.IO;
using System.Xml.Linq;
using System.Reflection;
using Hammill.MacroLauncher;

internal static class SubfixCycleTests
{
    private static void Reject(Action action, string message, Action<bool,string> check)
    {
        try { action(); } catch (InvalidOperationException) { check(true, message); return; }
        check(false, message);
    }

    internal static void Run(string run, Action<bool,string> check)
    {
        var dim = new CycleTestDimension { SubfixString = null, SubfixAlignment = 2, DisplayType = 6 };
        var selection = new CycleTestSelection { Values = new object[] { dim } };
        var doc = new CycleTestDocument { SelectSet = selection };
        var app = new CycleTestApplication { ActiveDocument = doc };
        var addin = new Addin();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        string share=Directory.CreateDirectory(Path.Combine(run,"Subfix share")).FullName;
        string settings=Path.Combine(run,"Subfix settings.xml");
        new XDocument(new XElement("settings",new XElement("source",share))).Save(settings);
        var config=Addin.SharedSubfixSequence(settings);
        File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Compiled Executables","Hammill-Macro-Launcher-v0.15","Shared Configuration",SubfixSequence.FileName),config.Path);
        typeof(Addin).GetField("subfixSequence",flags).SetValue(addin,config);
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
        SubfixCycle.Run(app,config);
        check(dim.SubfixString=="INT", "manual edits set the next step without hidden state");
        string second=Path.Combine(run,"Second user.xml");
        File.Copy(settings,second);
        var other=Addin.SharedSubfixSequence(second);
        File.WriteAllText(config.Path,"# header\n INT \n; note\n\nTYP(6)\n");
        check(config.Get().Next("INT")=="TYP(6)" && other.Get().Next("TYP(6)")=="" && other.Get().Next("")=="INT","two readers see new labels, comments and automatic blank");
        var stamp=File.GetLastWriteTimeUtc(config.Path);
        File.WriteAllText(config.Path,"# header\n INT \n; note\n\nTYP(8)\n");
        File.SetLastWriteTimeUtc(config.Path,stamp);
        command.Invoke(addin,new object[]{Addin.SubfixCommand});
        check(dim.SubfixString=="TYP(8)" && other.Get().Next("INT")=="TYP(8)","same-size edit with same timestamp reloads on next click for both users");
        foreach (string invalid in new[]{"# no entries", "A\na", "A\nB\na",new string('x',65537),null})
        {
            if(invalid==null) File.Delete(config.Path); else File.WriteAllText(config.Path,invalid);
            bool failed=false;
            try { SubfixCycle.Run(app,config); }
            catch(Exception ex){failed=(ex is IOException || ex is InvalidDataException) && ex.Message.Contains(config.Path);}
            check(failed && dim.SubfixString=="TYP(8)" && dim.SubfixAlignment==1,"invalid or missing list reports path without using stale data or editing selection");
        }
        File.WriteAllText(config.Path,"TYP(8)\nTYP(3)\nINT");
        SubfixCycle.Run(app,config);
        check(dim.SubfixString=="TYP(3)","restored shared file works immediately");
        string changed=Directory.CreateDirectory(Path.Combine(run,"Other shared location")).FullName;
        File.WriteAllText(Path.Combine(changed,SubfixSequence.FileName),"TYP(3)\nNEW");
        new XDocument(new XElement("settings",new XElement("source",changed))).Save(settings);
        check(config.Get().Next("TYP(3)")=="NEW" && other.Get().Next("TYP(3)")=="INT","only the user switching Available folders follows the new path");
        dim.SubfixString="TYP(2) KEEP"; dim.SubfixAlignment=2;
        Reject(()=>SubfixCycle.Run(app,config),"custom wording is protected",check);
        check(dim.SubfixString=="TYP(2) KEEP" && dim.SubfixAlignment==2,"custom wording and alignment are unchanged");
        dim.SubfixString="TYP(3)"; dim.IgnoreCenter=true;
        Reject(()=>SubfixCycle.Run(app,config),"ignored centering is detected",check);
        check(dim.SubfixString=="TYP(3)" && dim.SubfixAlignment==2,"partial change rolls back text and alignment");
        dim.IgnoreCenter=false;
        selection.Values = new object[0];
        Reject(()=>SubfixCycle.Run(app,config),"empty selection rejected",check);
        selection.Values = new object[] { dim, dim };
        Reject(()=>SubfixCycle.Run(app,config),"multiple selections rejected",check);
        selection.Values = new object[] { dim }; dim.Type=0;
        Reject(()=>SubfixCycle.Run(app,config),"non-dimension rejected",check);
        doc.Type=3;
        Reject(()=>SubfixCycle.Run(app,config),"non-draft rejected",check);
        var ribbon = new RibbonTarget();
        addin.RegisterButton(ribbon,"{08244193-B78D-11D2-9216-00C04F79BE98}",Addin.SubfixCommand,"cycle-subfix",
            Addin.SubfixCaption,"Drafting",SubfixCycle.Description,IconResources.SubfixImage);
        check(ribbon.CommandId==4 && ribbon.SmallImage==14 && ribbon.LargeImage==15 && ribbon.Names.Contains("\nCycle Subfix\n"),
            "Cycle Subfix uses its own built-in command and icon pair");
    }
}
