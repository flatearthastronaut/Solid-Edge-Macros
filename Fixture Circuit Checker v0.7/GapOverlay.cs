using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Hammill.Automation;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    // A small, non-activating, click-through window owned by the CAD frame.
    // An external macro cannot safely draw into the renderer's process-local
    // graphics context. Use Solid Edge's own projection and draw only the
    // annotation pixels. No model objects, dimensions or display styles change.
    internal sealed class GapOverlay : NativeWindow, IDisposable
    {
        readonly F.Application app;
        readonly F.View view;
        readonly IntPtr canvas, frame;
        readonly Timer refresh = new Timer { Interval=75 };
        readonly string label;
        readonly float scale;
        bool projecting;
        Rectangle lastClient;
        internal readonly V First, Second;
        internal readonly double GapInches;
        internal Point FirstPixel { get; private set; }
        internal Point SecondPixel { get; private set; }
        internal bool Visible { get; private set; }
        internal bool IsDisposed { get; private set; }

        internal static GapOverlay Create(F.Application app,F.Window window,F.View view,ZoomBox box,double gap)
        {
            GapOverlay line=null;
            try
            {
                line=new GapOverlay(app,window,view,box,gap);
                line.Start();
                return line;
            }
            catch (COMException) { }
            catch (Win32Exception) { }
            catch (EntryPointNotFoundException) { }
            // The optional line must never prevent the normal two highlights.
            if (line!=null) line.Dispose();
            return null;
        }

        GapOverlay(F.Application app,F.Window window,F.View view,ZoomBox box,double gap)
        {
            this.app=app;
            this.view=view;
            First=box.First;
            Second=box.Second;
            GapInches=gap;
            label=gap.ToString(Advice.GapFormat)+" in";
            canvas=new IntPtr(window.DrawHwnd);
            frame=GetAncestor(canvas,2); // GA_ROOT, not the entire desktop
            scale=Math.Max(1f,GetDpiForWindow(canvas)/96f);
        }

        void Start()
        {
            if (frame==IntPtr.Zero) throw new Win32Exception();
            const int popup=unchecked((int)0x80000000);
            const int layered=0x80000, transparent=0x20, tool=0x80, noActivate=0x8000000;
            CreateHandle(new CreateParams { Style=popup, ExStyle=layered|transparent|tool|noActivate, Parent=frame });
            refresh.Tick+=Project;
            Project(null,EventArgs.Empty);
            if (!IsDisposed) refresh.Start();
        }

        Point Pixel(V world)
        {
            int x,y;
            view.TransformModelToDC(world.X,world.Y,world.Z,out x,out y);
            return new Point(x,y);
        }

        // The projections follow pan, zoom and rotation even when the
        // camera is changed manually. Check document switches before showing
        // the overlay. No bitmap or drawing context survives a repaint.
        void Project(object sender,EventArgs args)
        {
            if (IsDisposed || projecting) return;
            projecting=true;
            try
            {
                Rectangle client;
                var origin=Point.Empty;
                if (Handle==IntPtr.Zero || !IsWindow(canvas)) { Dispose(); return; }
                if (!IsWindowVisible(canvas) || IsIconic(frame) || !GetClientRect(canvas,out client) ||
                    !ClientToScreen(canvas,ref origin)) { Hide(); return; }
                using (var scope=new ComScope())
                {
                    var current=scope.Own((object)app.ActiveWindow) as F.Window;
                    if (current==null || new IntPtr(current.DrawHwnd)!=canvas) { Hide(); return; }
                }
                var a=Pixel(First);
                var b=Pixel(Second);
                if (IsDisposed) return;
                if (!client.Contains(a) || !client.Contains(b)) { Hide(); return; }
                var screen=new Rectangle(origin,client.Size);
                if (Visible && screen==lastClient && FirstPixel==a && SecondPixel==b) return;
                lastClient=screen;
                FirstPixel=a;
                SecondPixel=b;
                Point corner;
                using (var pixels=Render(client.Size,a,b,label,scale,out corner))
                {
                    corner.Offset(origin);
                    Present(pixels,corner);
                }
            }
            catch (COMException) { Hide(); } // A native view command may temporarily reject calls.
            catch (InvalidComObjectException) { Dispose(); }
            catch (ExternalException) { Dispose(); } // A failed display surface must not interrupt inspection.
            finally { projecting=false; }
        }

        internal static Bitmap Render(Size viewport,Point a,Point b,string text,float scale,out Point corner)
        {
            int pad=(int)Math.Ceiling(9*scale);
            int w=(int)Math.Round(86*scale), h=(int)Math.Round(27*scale);
            var mid=new Point((a.X+b.X)/2,(a.Y+b.Y)/2);
            // Offset the label across the projected segment, not along it.
            // Keep it inside the drawing window even after a manual pan.
            int x=mid.X-w/2, y=mid.Y-h/2;
            if (Math.Abs(a.X-b.X)>=Math.Abs(a.Y-b.Y))
                y=mid.Y>=h+3*pad ? mid.Y-h-2*pad : mid.Y+2*pad;
            else x=mid.X+w+3*pad<=viewport.Width ? mid.X+2*pad : mid.X-w-2*pad;
            var tag=new Rectangle(Math.Max(2,Math.Min(viewport.Width-w-2,x)),
                Math.Max(2,Math.Min(viewport.Height-h-2,y)),w,h);
            var bounds=Rectangle.Union(tag,Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),
                Math.Max(a.X,b.X)+1,Math.Max(a.Y,b.Y)+1));
            bounds.Inflate(pad,pad);
            bounds.Intersect(new Rectangle(Point.Empty,viewport));
            corner=bounds.Location;
            var image=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppPArgb);
            var ink=Color.FromArgb(14,37,52);
            var gold=Color.FromArgb(255,205,38);
            using (var g=Graphics.FromImage(image))
            using (var dark=new SolidBrush(ink))
            using (var edge=new Pen(ink,6*scale))
            using (var line=new Pen(gold,3*scale))
            using (var anchor=new Pen(gold,1.5f*scale))
            using (var guide=new Pen(ink,4*scale))
            using (var font=new Font("Segoe UI",14*scale,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var format=new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center })
            using (var plate=new GraphicsPath())
            {
                g.TranslateTransform(-corner.X,-corner.Y);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                var center=new Point(tag.Left+w/2,tag.Top+h/2);
                g.DrawLine(guide,mid,center);
                g.DrawLine(anchor,mid,center);
                g.DrawLine(edge,a,b);
                g.DrawLine(line,a,b);
                // Looking along the measurement can collapse both points
                // into one screen pixel. Keep the true projection as a target.
                if (Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y)<9*scale)
                    Dot(g,mid,scale,Brushes.Gold,dark);
                else
                {
                    Dot(g,a,scale,Brushes.Cyan,dark);
                    Dot(g,b,scale,Brushes.Magenta,dark);
                }
                float d=10*scale;
                plate.AddArc(tag.X,tag.Y,d,d,180,90);
                plate.AddArc(tag.Right-d,tag.Y,d,d,270,90);
                plate.AddArc(tag.Right-d,tag.Bottom-d,d,d,0,90);
                plate.AddArc(tag.X,tag.Bottom-d,d,d,90,90);
                plate.CloseFigure();
                g.FillPath(dark,plate);
                g.DrawPath(anchor,plate);
                g.DrawString(text,font,Brushes.White,tag,format);
            }
            return image;
        }

        static void Dot(Graphics g,Point p,float scale,Brush fill,Brush dark)
        {
            float r=6*scale;
            g.FillEllipse(dark,p.X-r,p.Y-r,r*2,r*2);
            r=4*scale;
            g.FillEllipse(fill,p.X-r,p.Y-r,r*2,r*2);
        }

        void Present(Bitmap bitmap,Point screen)
        {
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero), pixels=IntPtr.Zero, old=IntPtr.Zero;
            try
            {
                if (dc==IntPtr.Zero) throw new Win32Exception();
                pixels=bitmap.GetHbitmap(Color.FromArgb(0));
                old=SelectObject(dc,pixels);
                var size=bitmap.Size;
                Point zero=Point.Empty;
                const int alpha=2;
                var blend=new Blend { ConstantAlpha=255, AlphaFormat=1 };
                if (old==IntPtr.Zero || !UpdateLayeredWindow(Handle,IntPtr.Zero,ref screen,ref size,dc,
                    ref zero,0,ref blend,alpha)) throw new Win32Exception();
                if (!Visible) ShowWindow(Handle,8); // SW_SHOWNA, never take focus
                Visible=true;
            }
            finally
            {
                if (old!=IntPtr.Zero) SelectObject(dc,old);
                if (pixels!=IntPtr.Zero) DeleteObject(pixels);
                if (dc!=IntPtr.Zero) DeleteDC(dc);
            }
        }

        void Hide()
        {
            if (Visible && Handle!=IntPtr.Zero) ShowWindow(Handle,0);
            Visible=false;
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed=true;
            refresh.Stop();
            refresh.Tick-=Project;
            refresh.Dispose();
            Hide();
            if (Handle!=IntPtr.Zero) DestroyHandle();
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Blend { public byte Operation, Flags, ConstantAlpha, AlphaFormat; }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Rectangle rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point point);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,int flag);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int command);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,ref Point pos,
            ref Size size,IntPtr source,ref Point from,int key,ref Blend blend,int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    }
}
