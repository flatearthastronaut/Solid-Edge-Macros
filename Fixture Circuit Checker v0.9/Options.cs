using System;
using System.Drawing;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        readonly CheckBox excludeCounterbores=new CheckBox {
            Name="ExcludeCounterbores", Text="Exclude face-seal and SAE port counterbores",
            AutoSize=true, Anchor=AnchorStyles.Left
        };

        // Labels and glyphs describe the same control and share its tooltip.
        // Clicking an option icon has the same effect as clicking its caption.
        Control CheckOption(CheckBox box,string icon,string hint)
        {
            var picture=Picture(Glyph(icon,Teal,icon=="seal"?24:18));
            picture.Width=24;
            picture.Margin=new Padding(1);
            picture.Cursor=Cursors.Hand;
            picture.Click+=delegate { if(box.Enabled) box.Checked=!box.Checked; };
            box.AccessibleDescription=hint;
            box.Margin=new Padding(2,0,0,0);
            tips.SetToolTip(box,hint);
            tips.SetToolTip(picture,hint);
            var row=Strip(2,picture,box,new Label { AutoSize=true });
            row.Dock=DockStyle.Fill;
            row.AutoSize=false;
            return row;
        }

        Control LimitOption(TextBox input,string label,Image image,string hint)
        {
            var picture=Picture(image);
            // All three cutaways have the same aspect ratio and displayed size.
            picture.Margin=new Padding(1);
            var title=Caption(label);
            var unit=Caption("in",false,Muted,9);
            title.Margin=new Padding(3,0,0,0);
            unit.Margin=new Padding(1,0,5,0);
            input.Anchor=AnchorStyles.Left;
            input.TextAlign=HorizontalAlignment.Right;
            input.AccessibleDescription=hint;
            foreach(var target in new Control[]{picture,title,unit,input})
            {
                tips.SetToolTip(target,hint);
                if(target!=input) target.Click+=delegate { input.Focus(); input.SelectAll(); };
            }
            var row=Strip(1,picture,title,input,unit);
            row.Dock=DockStyle.Fill;
            row.AutoSize=false;
            return row;
        }

        // Use native controls for keyboard access. One table keeps all three
        // columns aligned when the form grows or Windows scales the text.
        Control BuildOptions()
        {
            var frame=Stack(2,1);
            frame.Name="Options";
            frame.AccessibleName="Options";
            frame.Height=Font.Height*6+30;
            frame.Margin=new Padding(3,0,3,10);
            frame.Dock=DockStyle.Top;
            frame.Padding=new Padding(9,1,8,4);
            frame.BackColor=Color.FromArgb(245,249,251);
            var title=Caption("Options",true,Teal,11);
            reset=ActionButton("Reset","Restore defaults","reset","Restore .250 in limits and slider, .0625 in sensing and the counterbore exclusion. Keep the assembly checkboxes.");
            reset.Padding=new Padding(6,0,6,0);
            reset.FlatAppearance.BorderSize=0;
            reset.MinimumSize=new Size(TextRenderer.MeasureText(reset.Text,Font).Width+48,0);
            reset.BackColor=frame.BackColor;
            reset.ForeColor=Teal;
            sensingHint=Caption("Next run",true,Amber,9);
            sensingHint.Name="SensingHint";
            tips.SetToolTip(sensingHint,"The maximum air sensing diameter applies when you run the checks again.");
            var heading=Strip(2,Picture(Glyph("slider",Teal,18)),title,new Label { AutoSize=true },sensingHint,reset);
            frame.Controls.Add(heading,0,0);
            var settings=new TableLayoutPanel {ColumnCount=3,RowCount=3,Dock=DockStyle.Fill,Margin=new Padding(0,4,0,0)};
            foreach(float width in new[]{37f,29f,34f}) settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,width));
            for(int i=0;i<3;i++) settings.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));
            frame.Controls.Add(settings,0,1);
            frame.Paint+=delegate(object sender,PaintEventArgs e) {
                using(var p=new Pen(Line))
                {
                    e.Graphics.DrawRectangle(p,0,0,frame.Width-1,frame.Height-1);
                    e.Graphics.DrawLine(p,0,heading.Bottom,frame.Width,heading.Bottom);
                }
            };
            settings.Paint+=delegate(object sender,PaintEventArgs e) {
                int[] widths=settings.GetColumnWidths();
                if(widths.Length<2) return;
                using(var p=new Pen(Line))
                    foreach(int x in new[]{widths[0],widths[0]+widths[1]})
                        e.Graphics.DrawLine(p,x,1,x,settings.Height-2);
            };
            settings.SizeChanged+=delegate { settings.Invalidate(); };

            settings.Controls.Add(CheckOption(includeHardware,"seal",
                "Check installed O-rings, plugs and mating faces on the next run. Leave clear during early design."),0,0);
            settings.Controls.Add(CheckOption(includeExternal,"external",
                "Trace visible color-coded tubes and fittings on the next run. Different finishes stay separate."),0,1);
            settings.Controls.Add(CheckOption(excludeCounterbores,"recess",
                "Skip recognized face-seal and SAE recesses on both sides of each gap. Drills and taps still count. No rescan needed."),0,2);
            includeHardware.CheckedChanged+=StageChanged;
            includeExternal.CheckedChanged+=StageChanged;
            excludeCounterbores.CheckedChanged+=delegate {
                if(updating || busy) return;
                bool previewCutoff=temporary || debounce.Enabled;
                // Excluding a recess can change which face is closest. Reapply
                // the same cutoff to the alternate measurements in this scan.
                if(selected[0] is Finding) selected[0]=null;
                ApplyLimits();
                if(previewCutoff && cache!=null) HighlightBelow();
            };

            settings.Controls.Add(LimitOption(passages,"Between circuits",Glyph("betweenCircuits",Teal,22),
                "Minimum wall between different circuits. Holes on the same circuit are skipped."),1,0);
            settings.Controls.Add(LimitOption(holes,"To other holes",Glyph("otherHoles",Teal,22),
                "Minimum wall between a circuit and another feature, such as a screw hole."),1,1);
            settings.Controls.Add(LimitOption(sensing,"Max air sensing \u00D8",Glyph("outlet",Teal,22),
                "Maximum diameter at the open tip of a straight or stepped sensing hole with a fixture-side seal. Run checks again to apply."),1,2);
            for(int i=0;i<3;i++) settings.GetControlFromPosition(1,i).Margin=new Padding(9,0,8,0);

            var label=Caption("Highlight gaps below",true);
            cutoff=Caption("",true,Teal,11);
            cutoff.Name="CutoffLabel";
            var symbol=Picture(Glyph("highlight",Teal,18));
            var left=Caption("0.000",false,Muted,9);
            var right=Caption("0.500",false,Muted,9);
            foreach(var control in new Control[]{label,symbol,slider,cutoff,left,right})
                tips.SetToolTip(control,"Highlight pairs under one temporary cutoff. Arrow keys move by .001 in. Both typed limits stay unchanged.");
            slider.BackColor=frame.BackColor;
            slider.AutoSize=false;
            slider.TickFrequency=125;
            slider.Margin=Padding.Empty;
            pairCount=Caption("",false,Muted,9);
            pairCount.Name="PairCount";
            tips.SetToolTip(pairCount,"Measured pairs below the slider value, including contacts. Unmeasured candidates stay separate.");
            highlight=ActionButton("HighlightAll","Highlight all","highlight","Highlight both sides of every measured pair below the slider value.");
            highlight.Padding=new Padding(6,0,6,0);
            highlight.Margin=new Padding(3,0,3,0);
            highlight.MinimumSize=new Size(TextRenderer.MeasureText(" Clear highlights",Font).Width+46,0);
            var tools=new[]{Strip(1,symbol,label,cutoff),Strip(1,left,slider,right),Strip(0,pairCount,highlight)};
            for(int i=0;i<3;i++)
            {
                tools[i].AutoSize=false;
                tools[i].Dock=DockStyle.Fill;
                tools[i].Margin=new Padding(10,0,1,0);
                settings.Controls.Add(tools[i],2,i);
            }
            return frame;
        }
    }
}
