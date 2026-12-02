using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Xml.Linq;

namespace BoltCircleHoles
{
    public sealed partial class MainWindow
    {
        const int PageWidth=474;
        readonly Dictionary<string,Rectangle> anchors=new Dictionary<string,Rectangle>();
        Dictionary<string,Rectangle> adjustments=new Dictionary<string,Rectangle>();

        void AddControl(string id,Control control,int left,int top,int width,int height)
        {
            control.Name=id;
            anchors.Add(id,new Rectangle(left,top,width,height));
            Controls.Add(control);
        }

        void AddHoleRow(string id,string label,ComboBox selector,HoleSymbol picture,int top)
        {
            AddControl(id+".picture",picture,17,top,37,25);
            var caption=new Label { Text=label, TextAlign=ContentAlignment.MiddleLeft };
            if(selector==metricSizes || selector==metricThreads) caption.BackColor=Color.Yellow;
            AddControl(id+".label",caption,62,top+1,121,23);
            selector.AccessibleName=label;
            selector.DropDownStyle=ComboBoxStyle.DropDownList;
            selector.SelectedIndexChanged+=delegate { SelectSize(selector); };
            AddControl(id,selector,191,top,266,25);
        }

        void BuildWindowLayout()
        {
            AddControl("title",new Label { Text="Choose a hole", Font=new Font(Font.FontFamily,14,FontStyle.Bold) },15,7,442,26);
            partName.AutoEllipsis=true;
            AddControl("part",partName,17,34,440,21);
            AddHoleRow("sizes","Inch C'bores",sizes,new HoleSymbol { Kind="Counterbore" },58);
            AddHoleRow("metricSizes","Metric C'bores",metricSizes,new HoleSymbol { Kind="Counterbore" },86);
            AddHoleRow("a2Sizes","A2 Holes",a2Sizes,a2Symbol,114);
            AddHoleRow("metricThreads","Metric Threads",metricThreads,new HoleSymbol { Kind="Thread" },142);
            AddHoleRow("inchThreads","Inch Threads",inchThreads,new HoleSymbol { Kind="Thread" },170);
            AddControl("simpleHoles.picture",new HoleSymbol { Kind="Simple" },17,198,37,25);
            AddControl("single",singleHole,62,197,125,26);
            AddControl("divider",new Panel { BackColor=Color.FromArgb(199,201,203) },17,231,440,1);
            AddControl("reverse",reverse,17,236,275,25);
            AddControl("count.label",new Label { Text="Number of holes" },305,236,152,21);
            AddControl("count",holeCount,305,258,97,25);
            six.Text="6";six.AccessibleName="Set quantity to six";
            AddControl("six",six,409,258,48,25);
            AddControl("spacing",spacing,305,287,152,24);
            AddControl("description",dimensions,17,316,440,39);
            status.BorderStyle=BorderStyle.FixedSingle;
            status.BackColor=Color.White;
            status.Padding=new Padding(10,2,10,2);
            status.TextAlign=ContentAlignment.MiddleLeft;
            AddControl("command",status,17,361,440,47);
            pick.Text="Select face / plane";
            pick.FlatStyle=FlatStyle.Flat;
            pick.BackColor=Color.FromArgb(248,250,248);
            pick.EnabledChanged+=delegate {
                pick.FlatAppearance.BorderSize=pick.Enabled ? 3 : 1;
                pick.FlatAppearance.BorderColor=pick.Enabled ? Color.FromArgb(20,89,48) : SystemColors.ControlDark;
            };
            AddControl("place",pick,17,417,177,34);
            pick.Enabled=false;
            AddControl("log",new Button { Text="View log" },203,417,121,34);
            back.Text="Close";
            AddControl("close",back,333,417,124,34);

            // The distribution carries the approved editor offsets inside the EXE.
            // All text-dependent heights use the same anchors as the layout editor.
            using(var stream=typeof(MainWindow).Assembly.GetManifestResourceStream("BoltCircleHoles.Layout.xml"))
                foreach(var item in XDocument.Load(stream).Root.Elements("control"))
                    adjustments.Add((string)item.Attribute("id"),new Rectangle((int)item.Attribute("dx"),
                        (int)item.Attribute("dy"),(int)item.Attribute("dw"),(int)item.Attribute("dh")));
            spacing.TextChanged+=delegate { ArrangeControls(); };
            dimensions.TextChanged+=delegate { ArrangeControls(); };
            status.TextChanged+=delegate { ArrangeControls(); };
            ArrangeControls();
        }

        void ArrangeControls()
        {
            // Keep the editor's original vertical anchors for each quantity, while the
            // visible summary fits above the quantity field in the saved layout.
            var fullSpacing=TextRenderer.MeasureText(spacing.AccessibleDescription ?? "",spacing.Font,
                new Size(152,Int32.MaxValue),TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            int spacingHeight=Math.Max(24,fullSpacing.Height+3);
            anchors["spacing"]=new Rectangle(305,287,152,Math.Max(24,spacing.GetPreferredSize(new Size(152,0)).Height+3));
            int descriptionTop=Math.Max(316,287+spacingHeight+7);
            int descriptionHeight=Math.Max(39,dimensions.GetPreferredSize(new Size(440,0)).Height+3);
            anchors["description"]=new Rectangle(17,descriptionTop,440,descriptionHeight);
            int commandTop=Math.Max(361,descriptionTop+descriptionHeight+6);
            int commandHeight=Math.Max(47,status.GetPreferredSize(new Size(440,0)).Height+4);
            anchors["command"]=new Rectangle(17,commandTop,440,commandHeight);
            foreach(string id in new[]{"place","log","close"})
            {
                var box=anchors[id];box.Y=commandTop+commandHeight+9;anchors[id]=box;
            }
            int height=400;
            SuspendLayout();
            try
            {
                foreach(Control control in Controls)
                {
                    var r=anchors[control.Name];
                    Rectangle delta;
                    if(adjustments.TryGetValue(control.Name,out delta))
                    {
                        r.Width=Math.Max(12,Math.Min(PageWidth,r.Width+delta.Width));
                        r.Height=Math.Max(1,Math.Min(700,r.Height+delta.Height));
                        r.X=Math.Max(0,Math.Min(PageWidth-r.Width,r.X+delta.X));
                        r.Y=Math.Max(0,Math.Min(850,r.Y+delta.Y));
                    }
                    control.Bounds=r;
                    height=Math.Max(height,control.Bottom+15);
                }
                ClientSize=new Size(PageWidth,height);
            }
            finally { ResumeLayout(); }
        }

        // The design host needs the unadjusted anchors to save drags as offsets.
        // The live Solid Edge form always uses the embedded release layout.
        public Dictionary<string,Rectangle> SetPreviewLayout(Dictionary<string,Rectangle> offsets)
        {
            if(!preview) throw new InvalidOperationException("Layout editing requires a preview window.");
            adjustments=new Dictionary<string,Rectangle>(offsets);
            ArrangeControls();
            return new Dictionary<string,Rectangle>(anchors);
        }
    }
}
