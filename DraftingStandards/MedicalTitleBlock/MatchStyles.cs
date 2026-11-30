using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Hammill.Automation;

// One-job native draft update. Work on a backed-up copy, import dimension styles
// only, then compare complete readable formatting and drawing contents on reopen.
internal static class MatchStyles
{
    static Assembly support, draft;
    static string Value(object value)
    {
        if(value is double)return ((double)value).ToString("R",CultureInfo.InvariantCulture);
        if(value.GetType().IsEnum)return Convert.ToInt32(value).ToString(CultureInfo.InvariantCulture);
        return Convert.ToString(value,CultureInfo.InvariantCulture);
    }
    static XElement Snapshot(object item, string type, bool isDraft=false, bool writableOnly=false)
    {
        var result=new XElement(type);
        var api=(isDraft?draft:support).GetType("SolidEdge."+(isDraft?"Draft":"FrameworkSupport")+".Interop."+type,true);
        foreach(var property in api.GetProperties().OrderBy(p=>p.Name))
        {
            var t=property.PropertyType;
            if(!property.CanRead || (writableOnly && !property.CanWrite) || property.GetIndexParameters().Length!=0 ||
                !(t.IsPrimitive || t.IsEnum || t==typeof(string)))continue;
            try
            {
                object value=property.GetValue(item,null);
                if(value!=null)result.Add(new XElement("Property",new XAttribute("name",property.Name),new XAttribute("value",Value(value))));
            }
            catch(TargetInvocationException) { }
        }
        return result;
    }
    static Dictionary<string,XElement> Styles(object document)
    {
        var result=new Dictionary<string,XElement>(StringComparer.OrdinalIgnoreCase);
        using(var scope=new ComScope())
        {
            dynamic styles=scope.Own(((dynamic)document).DimensionStyles);
            for(int i=1;i<=(int)styles.Count;i++)using(var one=new ComScope())
            {
                dynamic style=one.Own(styles.Item(i));string name=(string)style.Name;
                result.Add(name,Snapshot(style,"DimensionStyle",false,true));
            }
        }
        return result;
    }
    static XElement Contents(object document)
    {
        var result=new XElement("Sheets");
        using(var scope=new ComScope())
        {
            dynamic sheets=scope.Own(((dynamic)document).Sheets);
            for(int i=1;i<=(int)sheets.Count;i++)using(var ss=new ComScope())
            {
                dynamic sheet=ss.Own(sheets.Item(i));
                var row=new XElement("Sheet",new XAttribute("name",(string)sheet.Name),new XAttribute("section",(int)sheet.SectionType));result.Add(row);
                // Check all working/background sheets, including title-block text
                // expressions, geometry coordinates, and entity counts. We do not
                // snapshot dimension-style presentation here: that is the requested edit.
                foreach(string type in new[]{"TextBox","Line2d","Arc2d","Circle2d","Dimension","Balloon"})
                {
                    string collection=type=="TextBox"?"TextBoxes":type=="Line2d"?"Lines2d":type=="Arc2d"?"Arcs2d":type=="Circle2d"?"Circles2d":type+"s";
                    object group=((object)sheet).GetType().InvokeMember(collection,BindingFlags.GetProperty,null,sheet,null);
                    using(var gs=new ComScope())
                    {
                        dynamic items=gs.Own(group);var groupXml=new XElement(collection,new XAttribute("count",(int)items.Count));row.Add(groupXml);
                        for(int n=1;n<=(int)items.Count;n++)using(var one=new ComScope())
                        {
                            dynamic entity=one.Own(items.Item(n));
                            // Scalar snapshots retain native position and text values.
                            var snapshot=Snapshot((object)entity,type);
                            // Displayed text can resolve document-name fields differently
                            // in a work copy; stored field expressions remain verified.
                            // ActualTextLength is a calculated text-layout cache: some
                            // legacy boxes cannot return it until SE refreshes the file.
                            // Compare stored text, fonts, placement and box size instead.
                            snapshot.Elements().Where(p=>((string)p.Attribute("name")).Contains("Displayed") ||
                                (string)p.Attribute("name")=="ActualTextLength").Remove();
                            groupXml.Add(snapshot);
                            if(type=="Line2d")
                            {
                                double x,y,u,v;entity.GetStartPoint(out x,out y);entity.GetEndPoint(out u,out v);
                                snapshot.Add(new XElement("Endpoints",Value(x)+","+Value(y)+","+Value(u)+","+Value(v)));
                            }
                        }
                    }
                }
                dynamic views=ss.Own(sheet.DrawingViews);row.Add(new XAttribute("drawingViews",(int)views.Count));
            }
        }
        return result;
    }
    static void VerifyStyles(Dictionary<string,XElement> expected,Dictionary<string,XElement> actual)
    {
        foreach(var pair in expected)
            if(!actual.ContainsKey(pair.Key) || !XNode.DeepEquals(pair.Value,actual[pair.Key]))
                throw new InvalidOperationException("Dimension-style comparison failed: "+pair.Key);
    }
    static bool SameContents(XElement before,XElement after)
    {
        // SE serializes legacy textbox widths/heights with sub-femtometre
        // roundoff. Compare those sizes at 1e-12 metre resolution; retain exact
        // comparison for text, coordinates, counts, and every other property.
        var copies=new[]{new XElement(before),new XElement(after)};
        foreach(var copy in copies)foreach(var property in copy.Descendants("Property"))
            if((string)property.Attribute("name")=="Width" || (string)property.Attribute("name")=="Height")
            {
                double value;
                if(double.TryParse((string)property.Attribute("value"),NumberStyles.Float,CultureInfo.InvariantCulture,out value))
                    property.SetAttributeValue("value",Value(Math.Round(value,12)));
            }
        return XNode.DeepEquals(copies[0],copies[1]);
    }
    static void VerifySaved(object target,object master,string folder,string list)
    {
        var expected=Styles(master);var actual=Styles(target);VerifyStyles(expected,actual);
        var before=XDocument.Load(Path.Combine(folder,"before.xml")).Root.Element("Sheets");var after=Contents(target);
        new XDocument(after).Save(Path.Combine(folder,"reopened-contents.xml"));
        if(!SameContents(before,after))throw new InvalidOperationException("Saved drawing contents differ from the original.");
        string[] cycle=File.ReadAllLines(list).Select(s=>s.Trim()).Where(s=>s.Length>0 && !s.StartsWith("#") && !s.StartsWith(";") && !s.StartsWith("[")).ToArray();
        if(cycle.Any(n=>!actual.Keys.Any(k=>k.Trim().Equals(n,StringComparison.OrdinalIgnoreCase))))throw new InvalidOperationException("Missing Cycle Places style.");
        new XDocument(new XElement("Verified",after,actual.Select(p=>new XElement("Style",new XAttribute("name",p.Key),p.Value)))).Save(Path.Combine(folder,"verified.xml"));
        string report="PASS: "+expected.Count+" master dimension styles match after save/reopen; "+cycle.Length+" Cycle Places styles present; all sheet text/geometry snapshots preserved (textbox sizes compared to 1e-12 metre).\r\n"+
            "Additional styles retained because Solid Edge reports them in use: "+string.Join(", ",actual.Keys.Where(k=>!expected.ContainsKey(k)))+"\r\n";
        File.WriteAllText(Path.Combine(folder,"verification.txt"),report);Console.WriteLine(report);
    }
    [STAThread]static int Main(string[] args)
    {
        object target=null,master=null,previous=null;bool openedMaster=false;
        using(new OleMessageFilter())using(var scope=new ComScope())
        try
        {
            string original=Path.GetFullPath(args[0]),source=Path.GetFullPath(args[1]),output=Path.GetFullPath(args[2]);
            string folder=Path.GetDirectoryName(output);
            string program=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Siemens","Solid Edge 2026","Program");
            support=Assembly.LoadFrom(Path.Combine(program,"interop.SolidEdgeFrameworkSupportLib.dll"));
            draft=Assembly.LoadFrom(Path.Combine(program,"interop.SolidEdgeDraftLib.dll"));
            dynamic app=scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));dynamic docs=scope.Own(app.Documents);
            if((int)docs.Count>0)previous=scope.Own(app.ActiveDocument);
            for(int i=1;i<=(int)docs.Count;i++)
            {
                dynamic item=docs.Item(i);string path=(string)item.FullName;
                if(path.Equals(original,StringComparison.OrdinalIgnoreCase) || path.Equals(output,StringComparison.OrdinalIgnoreCase))
                {ComScope.Release(item);throw new IOException("Close medical TB.dft before updating it; open user edits must be preserved.");}
                if(path.Equals(source,StringComparison.OrdinalIgnoreCase))master=item;else ComScope.Release(item);
            }
            if(master==null){master=docs.Open(source);openedMaster=true;}
            if((bool)((dynamic)master).Dirty)throw new IOException("Save or close the modified normal master before continuing.");
            if(args.Length>4 && args[4]=="--audit")
            {
                target=docs.Open(output);VerifySaved(target,master,folder,args[3]);return 0;
            }
            if(File.Exists(output))throw new IOException("Output already exists; refusing to overwrite a previous result.");
            Directory.CreateDirectory(folder);Directory.CreateDirectory(Path.Combine(folder,"Backup"));
            string backup=Path.Combine(folder,"Backup","medical TB before style update.dft");
            if(!File.Exists(backup))File.Copy(original,backup);
            File.Copy(original,output);target=docs.Open(output);
            var before=Contents(target);var oldStyles=Styles(target);var expected=Styles(master);
            new XDocument(new XElement("Before",before,oldStyles.Select(p=>new XElement("Style",new XAttribute("name",p.Key),p.Value)))).Save(Path.Combine(folder,"before.xml"));
            Console.WriteLine("Before: "+oldStyles.Count+" dimension styles; master: "+expected.Count+".");
            // igDimensionStyle=0; replacement is intentional for this title-block
            // synchronization, unlike the add-missing-only repair macro.
            ((dynamic)target).ImportStyles2(0,true,master);
            var retained=new List<string>();
            using(var edit=new ComScope())
            {
                dynamic styles=edit.Own(((dynamic)target).DimensionStyles),sourceStyles=edit.Own(((dynamic)master).DimensionStyles);
                styles.Active=sourceStyles.Active;
                foreach(string name in Styles(target).Keys.Where(n=>!expected.ContainsKey(n)))
                {try{styles.Remove(name);}catch(COMException){retained.Add(name);}}
            }
            VerifyStyles(expected,Styles(target));
            var importedContents=Contents(target);new XDocument(importedContents).Save(Path.Combine(folder,"imported-contents.xml"));
            if(!SameContents(before,importedContents))throw new InvalidOperationException("Drawing contents changed; output has not been saved.");
            ((dynamic)target).Save();((dynamic)target).Close(false,Missing.Value,false);ComScope.Release(target);target=null;
            target=docs.Open(output);VerifySaved(target,master,folder,args[3]);
            return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error);return 1;}
        finally
        {
            if(target!=null){((dynamic)target).Close(false,Missing.Value,false);ComScope.Release(target);}
            if(master!=null){if(openedMaster)((dynamic)master).Close(false,Missing.Value,false);ComScope.Release(master);}
            if(previous!=null)((dynamic)previous).Activate();
        }
    }
}
