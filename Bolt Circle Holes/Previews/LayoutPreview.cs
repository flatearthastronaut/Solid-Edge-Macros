using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Xml.Linq;

namespace MacroLayoutPreview
{
    internal static class Program
    {
        [STAThread] static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool test=Array.IndexOf(args,"--self-test")>=0;
            string folder=AppDomain.CurrentDomain.BaseDirectory;
            string path=Path.Combine(folder,test?"preview-test-"+Guid.NewGuid().ToString("N")+".xml":"BoltCircleHoles.preview-layout.xml");
            try
            {
                using(var host=new EditorWindow(path,test)) Application.Run(host);
                return Environment.ExitCode;
            }
            catch(Exception ex)
            {
                if(!test)MessageBox.Show(ex.GetBaseException().Message,"Layout preview");
                Console.Error.WriteLine(ex);return 1;
            }
            finally{if(test && File.Exists(path))File.Delete(path);}
        }
    }

    internal sealed class EditorWindow : Form
    {
        readonly Form preview;
        readonly Panel stage=new Panel();
        readonly Label feedback=new Label();
        readonly Button edit=new Button(), save=new Button(), reset=new Button();
        RadioButton single;
        readonly Dictionary<string,Control> items=new Dictionary<string,Control>();
        Dictionary<string,Rectangle> baseline;
        readonly Dictionary<string,Rectangle> offsets=new Dictionary<string,Rectangle>();
        readonly string layoutFile;
        readonly bool testing;
        EditSurface surface;
        bool ready, queued, dirty;
        const int PageWidth=474;

        public EditorWindow(string path,bool test)
        {
            layoutFile=path;testing=test;
            var binary=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Compiled Executables","BoltCircleHoles-v1.0.exe"));
            var type=Assembly.LoadFrom(binary).GetType("BoltCircleHoles.MainWindow",true);
            // The released form's preview constructor skips the Solid Edge connection.
            preview=(Form)Activator.CreateInstance(type,new object[]{true});
            preview.TopMost=false;preview.TopLevel=false;preview.FormBorderStyle=FormBorderStyle.None;
            preview.AutoScaleMode=AutoScaleMode.None;preview.Location=Point.Empty;
            Icon=preview.Icon;Text="Bolt Circle Holes - Layout preview";Font=preview.Font;
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
            if(test){StartPosition=FormStartPosition.Manual;Location=new Point(-30000,-30000);ShowInTaskbar=false;}
            ClientSize=new Size(PageWidth,544);
            var strip=new Panel{Dock=DockStyle.Top,Height=72,BackColor=Color.FromArgb(234,240,245)};
            edit.SetBounds(15,7,122,30);save.SetBounds(145,7,105,30);reset.SetBounds(258,7,105,30);
            edit.Text="Edit layout";save.Text="Save layout";reset.Text="Reset layout";
            feedback.SetBounds(16,42,445,23);feedback.TextAlign=ContentAlignment.MiddleLeft;
            strip.Controls.AddRange(new Control[]{edit,save,reset,feedback});
            stage.SetBounds(0,72,PageWidth,466);stage.Controls.Add(preview);
            Controls.AddRange(new Control[]{stage,strip});
            edit.Click+=delegate{SetEditing(!surface.Visible);};
            save.Click+=delegate{SaveWithFeedback();};
            reset.Click+=delegate{offsets.Clear();ApplyLayout();dirty=true;Hint("Default positions restored. Save layout to keep them.");};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(!dirty || testing)return;
                var choice=MessageBox.Show(this,"Save your layout changes?","Layout preview",MessageBoxButtons.YesNoCancel);
                if(choice==DialogResult.Cancel || (choice==DialogResult.Yes && !SaveWithFeedback()))e.Cancel=true;
            };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            preview.Show();
            // The macro populates its real selectors in its Shown event.
            BeginInvoke(new Action(delegate{
                try{InitializePreview();if(testing)RunTests();}
                catch(Exception ex){
                    Environment.ExitCode=1;Console.Error.WriteLine(ex);
                    if(!testing)MessageBox.Show(this,ex.GetBaseException().Message,"Layout preview");
                    Close();
                }
            }));
        }

        T Field<T>(string name) where T:Control
        {
            return (T)preview.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(preview);
        }
        void InitializePreview()
        {
            // Embedded forms do not always raise Shown before their host.
            if(Field<ComboBox>("sizes").Items.Count==0)
                preview.GetType().GetMethod("Initialize",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(preview,null);
            foreach(Control control in preview.Controls) items.Add(control.Name,control);
            single=(RadioButton)items["single"];
            foreach(var key in new[]{"spacing","description","command"})
                items[key].TextChanged+=delegate { QueueUpdate(); };
            items["place"].Click+=delegate { Hint("Placement is available in the Solid Edge macro."); };
            items["log"].Click+=delegate { Hint("View log opens the run log in the released macro."); };
            preview.FormClosed+=delegate { if(!IsDisposed && !Disposing) Close(); };
            single.PerformClick();
            surface=new EditSurface(preview,items,RecordMove,Hint);
            surface.Visible=false;stage.Controls.Add(surface);
            LoadLayout();ready=true;UpdatePreview();SetEditing(true);
        }

        void QueueUpdate()
        {
            if(!ready || queued || IsDisposed)return;
            queued=true;BeginInvoke(new Action(delegate{queued=false;if(!IsDisposed)UpdatePreview();}));
        }
        void UpdatePreview()
        {
            ApplyLayout();
        }
        void ApplyLayout()
        {
            // The editor works on the production controls and uses their live text measurements.
            baseline=(Dictionary<string,Rectangle>)preview.GetType().GetMethod("SetPreviewLayout")
                .Invoke(preview,new object[]{offsets});
            int height=preview.ClientSize.Height;
            stage.Size=preview.ClientSize;
            ClientSize=new Size(PageWidth,height+stage.Top);surface.Bounds=preview.Bounds;
            surface.RefreshImage();
        }
        void RecordMove(string key,Rectangle r)
        {
            var b=baseline[key];
            offsets[key]=new Rectangle(r.X-b.X,r.Y-b.Y,r.Width-b.Width,r.Height-b.Height);
            dirty=true;
        }
        void SetEditing(bool enabled)
        {
            surface.Visible=enabled;edit.Text=enabled?"Done editing":"Edit layout";
            if(enabled){surface.BringToFront();surface.RefreshImage();surface.Focus();}
            Hint(enabled?"Drag a control to move it. Drag a handle to resize it.":"Try a hole type, or choose Edit layout to adjust the window.");
        }
        void Hint(string message){feedback.Text=message;}
        void LoadLayout()
        {
            if(!File.Exists(layoutFile))return;
            var doc=XDocument.Load(layoutFile);
            if(doc.Root==null || doc.Root.Name!="BoltCircleLayout" || (int?)doc.Root.Attribute("version")!=1)
                throw new InvalidDataException("Unrecognized preview layout file.");
            foreach(var e in doc.Root.Elements("control"))
            {
                string key=(string)e.Attribute("id");if(key==null || !items.ContainsKey(key))continue;
                offsets[key]=new Rectangle((int)e.Attribute("dx"),(int)e.Attribute("dy"),(int)e.Attribute("dw"),(int)e.Attribute("dh"));
            }
        }
        bool SaveWithFeedback()
        {
            string temp=layoutFile+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                var root=new XElement("BoltCircleLayout",new XAttribute("version",1));
                foreach(var kv in offsets.OrderBy(k=>k.Key))
                {
                    var d=kv.Value;
                    if(d==Rectangle.Empty)continue;
                    root.Add(new XElement("control",new XAttribute("id",kv.Key),new XAttribute("dx",d.X),
                        new XAttribute("dy",d.Y),new XAttribute("dw",d.Width),new XAttribute("dh",d.Height)));
                }
                new XDocument(root).Save(temp);
                if(File.Exists(layoutFile))File.Replace(temp,layoutFile,null);else File.Move(temp,layoutFile);
                dirty=false;Hint("Preview layout saved.");return true;
            }
            catch(Exception ex){Hint("Save failed: "+ex.Message);return false;}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }

        void RunTests()
        {
            string key="count.label";var original=items[key].Bounds;
            surface.TestDrag(new Point(original.Left+30,original.Top+10),new Point(-18,12));
            var moved=items[key].Bounds;
            if(moved.X!=original.X-18 || moved.Y!=original.Y+12)throw new Exception("Move failed.");
            surface.TestDrag(new Point(moved.Right,moved.Bottom),new Point(15,8));
            var resized=items[key].Bounds;
            if(resized.Width!=moved.Width+15 || resized.Height!=moved.Height+8)throw new Exception("Resize failed.");
            var count=items["count"];var before=count.Location;
            surface.TestDrag(new Point(count.Left+24,count.Bottom-3),new Point(-9,3));
            if(count.Left!=before.X-9 || count.Enabled)throw new Exception("Disabled control selection failed.");
            if(!SaveWithFeedback())throw new Exception("Could not save.");
            offsets.Clear();ApplyLayout();LoadLayout();ApplyLayout();
            if(items[key].Bounds!=resized)throw new Exception("Layout did not survive reload.");
            SetEditing(false);Field<ComboBox>("sizes").SelectedIndex=0;Field<NumericUpDown>("holeCount").Value=6;UpdatePreview();
            if(single.Checked || !items["spacing"].Text.Contains("60") || items[key].Bounds!=resized)throw new Exception("Pattern preview failed.");
            single.PerformClick();UpdatePreview();
            if(!single.Checked || Field<NumericUpDown>("holeCount").Value!=1)throw new Exception("Single Hole preview failed.");
            offsets.Clear();ApplyLayout();
            if(items[key].Bounds!=original || !SaveWithFeedback())throw new Exception("Reset failed.");
            dirty=false;Close();
        }
    }

    // A rendered copy of the actual form intercepts design-mode input. This
    // makes disabled controls, labels and combo boxes equally easy to select.
    internal sealed class EditSurface : Control
    {
        readonly Form form;
        readonly Dictionary<string,Control> items;
        readonly Action<string,Rectangle> changed;
        readonly Action<string> hint;
        static readonly Color Accent=Color.FromArgb(0,93,164);
        Bitmap image;
        string selected="count.label";
        int handle=-1;
        bool dragging;
        Point start;
        Rectangle initial;
        public EditSurface(Form owner,Dictionary<string,Control> controls,Action<string,Rectangle> update,Action<string> message)
        {
            form=owner;items=controls;changed=update;hint=message;
            SetStyle(ControlStyles.Selectable|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            TabStop=true;
        }
        public void RefreshImage()
        {
            if(!Visible || Width<1 || Height<1)return;
            if(image==null || image.Size!=Size){if(image!=null)image.Dispose();image=new Bitmap(Width,Height);}
            form.DrawToBitmap(image,new Rectangle(Point.Empty,Size));Invalidate();
        }
        protected override void Dispose(bool disposing){if(disposing && image!=null)image.Dispose();base.Dispose(disposing);}
        static Point[] Handles(Rectangle r)
        {
            int x=r.Left+r.Width/2,y=r.Top+r.Height/2;
            return new[]{new Point(r.Left,r.Top),new Point(x,r.Top),new Point(r.Right,r.Top),new Point(r.Right,y),
                new Point(r.Right,r.Bottom),new Point(x,r.Bottom),new Point(r.Left,r.Bottom),new Point(r.Left,y)};
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(image!=null)e.Graphics.DrawImageUnscaled(image,Point.Empty);
            if(selected==null)return;
            var r=items[selected].Bounds;
            using(var pen=new Pen(Accent,1))
            {
                e.Graphics.DrawRectangle(pen,r);
                foreach(var p in Handles(r))
                {
                    var box=new Rectangle(p.X-3,p.Y-3,6,6);e.Graphics.FillRectangle(Brushes.White,box);e.Graphics.DrawRectangle(pen,box);
                }
            }
        }
        int Grip(Point p)
        {
            if(selected!=null)
            {
                var points=Handles(items[selected].Bounds);
                for(int i=0;i<points.Length;i++)if(Math.Abs(p.X-points[i].X)<=4 && Math.Abs(p.Y-points[i].Y)<=4)return i;
            }
            return -1;
        }
        string Hit(Point p)
        {
            return items.Where(k=>k.Value.Visible && k.Value.Bounds.Contains(p))
                .OrderBy(k=>form.Controls.GetChildIndex(k.Value)).Select(k=>k.Key).FirstOrDefault();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left)return;
            Focus();handle=Grip(e.Location);
            if(handle<0)selected=Hit(e.Location);
            if(selected!=null){start=e.Location;initial=items[selected].Bounds;Capture=true;dragging=true;}
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(!dragging)
            {
                int g=Grip(e.Location);
                Cursor=g<0?(Hit(e.Location)==null?Cursors.Default:Cursors.SizeAll):
                    (g==0 || g==4)?Cursors.SizeNWSE:(g==2 || g==6)?Cursors.SizeNESW:(g==1 || g==5)?Cursors.SizeNS:Cursors.SizeWE;
                return;
            }
            int dx=e.X-start.X,dy=e.Y-start.Y;
            var r=initial;
            if(handle<0)
            {
                r.X=Math.Max(0,Math.Min(Width-r.Width,r.X+dx));
                r.Y=Math.Max(0,Math.Min(Height-r.Height,r.Y+dy));
            }
            else
            {
                int l=r.Left,t=r.Top,rr=r.Right,b=r.Bottom;
                if(handle==0 || handle==6 || handle==7)l=Math.Max(0,Math.Min(rr-12,l+dx));
                if(handle==2 || handle==3 || handle==4)rr=Math.Min(Width,Math.Max(l+12,rr+dx));
                if(handle==0 || handle==1 || handle==2)t=Math.Max(0,Math.Min(b-5,t+dy));
                if(handle==4 || handle==5 || handle==6)b=Math.Min(Height,Math.Max(t+5,b+dy));
                r=Rectangle.FromLTRB(l,t,rr,b);
            }
            items[selected].Bounds=r;
            var actual=items[selected].Bounds;
            hint(String.Format("{0}    X {1}   Y {2}    {3} × {4}",selected,actual.X,actual.Y,actual.Width,actual.Height));
            RefreshImage();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(!dragging)return;
            dragging=false;Capture=false;
            if(initial!=items[selected].Bounds)changed(selected,items[selected].Bounds);
        }
        internal void TestDrag(Point from,Point delta)
        {
            OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,from.X,from.Y,0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,from.X+delta.X,from.Y+delta.Y,0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,from.X+delta.X,from.Y+delta.Y,0));
        }
    }
}
