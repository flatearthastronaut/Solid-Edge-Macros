using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using SE=SolidEdge.Framework.Interop;
using Part=SolidEdge.Part.Interop;
using Geometry=SolidEdge.Geometry.Interop;

namespace BoltCircleHoles
{
    public static class HoleEditor
    {
        const int PartSelectCommand=45000;
        // SE 2026 exposes selection and topology through COM. Edit Definition is
        // a contextual button. Starting the Hole command by ID can create a new
        // feature, so only invoke the edit action offered for the verified seed.
        public static void Open(SE.Application app,Part.PartDocument part,Part.Hole hole,double[] center)
        {
            RequireDocument(app,part);
            if(app.GetActiveCommand()!=PartSelectCommand)
                throw new InvalidOperationException("Finish the active command, then choose Edit Definition for the new hole.");
            var window=(SE.Window)app.ActiveWindow;
            var viewHandle=new IntPtr(window.hWnd);
            uint process=ProcessOf(viewHandle);
            string name=hole.Name;
            var selection=part.SelectSet;
            bool editing=false;
            try
            {
                app.Activate();
                window.View.Update();
                app.DoIdle();
                selection.RemoveAll();
                foreach(var point in RimPoints(hole,center))
                {
                    RequireDocument(app,part);
                    int x,y;
                    window.View.TransformModelToDC(point[0],point[1],point[2],out x,out y);
                    if(!PickInView(viewHandle,process,x,y)){RunLog.Write("EDITOR.view","Rim point obscured "+x+","+y);continue;}
                    var toolbar=WaitWindow(delegate {return FindTop(process,"XTPToolBar",null);},650);
                    bool seedSelected=selection.Count==1 && MainWindow.Same(selection.Item(1),hole);
                    RunLog.Write("EDITOR.pick","point="+x+","+y+" toolbar="+toolbar+" seed="+seedSelected);
                    if(toolbar!=IntPtr.Zero && seedSelected)
                    {
                        var control=AutomationElement.FromHandle(toolbar).FindFirst(TreeScope.Descendants,
                            new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                                             new PropertyCondition(AutomationElement.NameProperty,"Edit Definition")));
                        object invoke;
                        if(control!=null && control.Current.IsEnabled && control.TryGetCurrentPattern(InvokePattern.Pattern,out invoke))
                        {
                            RequireDocument(app,part);
                            if(app.GetActiveCommand()!=PartSelectCommand || selection.Count!=1 || !MainWindow.Same(selection.Item(1),hole))
                                throw new InvalidOperationException("The active selection changed. Select the new hole to edit it.");
                            ((InvokePattern)invoke).Invoke();
                            editing=true;
                            break;
                        }
                    }
                    selection.RemoveAll();
                }
                if(!editing)throw new InvalidOperationException("Select the new hole and choose Edit Definition, then Hole Options.");
                app.DoIdle();

                // The same panel may float or be docked. The Name field proves
                // which feature is being edited before opening its Options dialog.
                var options=WaitWindow(delegate {return OptionsButton(process,name);},3000);
                RunLog.Write("EDITOR.options","feature="+name+" button="+options);
                if(options==IntPtr.Zero)throw new InvalidOperationException("Choose Options beside Saved Settings in the Hole panel.");
                RequireDocument(app,part);
                if(!PostMessage(GetParent(options),0x0111,new IntPtr(32601),options) ||
                   WaitWindow(delegate {return FindTop(process,"#32770","Hole Options");},3000)==IntPtr.Zero)
                    throw new InvalidOperationException("Choose Options beside Saved Settings in the Hole panel.");
            }
            finally
            {
                // A hidden rim or a different UI layout can prevent the handoff.
                // Leave the exact completed feature selected for manual editing.
                if(!editing && MainWindow.Same(app.ActiveDocument,part) && app.GetActiveCommand()==PartSelectCommand)
                {
                    selection.RemoveAll();
                    selection.Add(hole);
                }
            }
        }

        static void RequireDocument(SE.Application app,Part.PartDocument part)
        {
            if(!MainWindow.Same(app.ActiveDocument,part))
                throw new InvalidOperationException("Return to the part containing the new hole to edit it.");
        }

        static double[][] RimPoints(Part.Hole hole,double[] center)
        {
            // Work from the actual machined edge, including when the selected
            // reference plane is offset from the first face that the drill cuts.
            Geometry.Edge nearest=null;
            double closest=double.PositiveInfinity;
            foreach(Geometry.Edge edge in (Geometry.Edges)hole.Edges[Geometry.FeatureTopologyQueryTypeConstants.igQueryAll])
            {
                var circle=edge.Geometry as Geometry.Circle;
                if(circle==null)continue;
                Array xyz=new double[3];circle.GetCenterPoint(ref xyz);
                var delta=HoleEngine.Difference(HoleEngine.Vector(xyz),center);
                double distance=HoleEngine.Dot(delta,delta);
                if(distance<closest){closest=distance;nearest=edge;}
            }
            if(nearest==null)return new double[0][];
            double start,end;nearest.GetParamExtents(out start,out end);
            Array parameters=new double[]{start,start+(end-start)*.25,start+(end-start)*.5,start+(end-start)*.75};
            Array coordinates=new double[12];nearest.GetPointAtParam(4,ref parameters,ref coordinates);
            var points=new double[4][];
            for(int i=0;i<points.Length;i++)points[i]=new[]{(double)coordinates.GetValue(i*3),(double)coordinates.GetValue(i*3+1),(double)coordinates.GetValue(i*3+2)};
            return points;
        }

        static bool PickInView(IntPtr view,uint process,int x,int y)
        {
            // TransformModelToDC returns Solid Edge's device coordinates. Match
            // its window DPI context even when the popup is on another monitor.
            var old=SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(view));
            try{return PickRimPoint(view,process,x,y);}
            finally{if(old!=IntPtr.Zero)SetThreadDpiAwarenessContext(old);}
        }
        static bool PickRimPoint(IntPtr view,uint process,int x,int y)
        {
            var p=new Point(x,y);
            if(!ClientToScreen(view,ref p))return false;
            var hit=WindowFromPoint(p);
            if(ProcessOf(hit)!=process || (hit!=view && !IsChild(view,hit)) || ClassOf(hit)!="Jupiter 3D View")
            {
                // A detached pane or another application can cover the viewport.
                // Address only the model view belonging to this document window.
                hit=IntPtr.Zero;
                if(IsViewport(view,p))hit=view;
                else EnumChildWindows(view,delegate(IntPtr child,IntPtr unused){
                    if(IsViewport(child,p)){hit=child;return false;}return true;
                },IntPtr.Zero);
                if(hit==IntPtr.Zero)return false;
            }
            if(!ScreenToClient(hit,ref p) || p.X<0 || p.Y<0 || p.X>32767 || p.Y>32767)return false;
            var xy=new IntPtr(p.X|(p.Y<<16));
            // Address the known viewport directly. The user's mouse stays put.
            if(!PostMessage(hit,0x0200,IntPtr.Zero,xy))return false;
            Thread.Sleep(180); // Allow Solid Edge's locate highlight to resolve the edge.
            return PostMessage(hit,0x0201,new IntPtr(1),xy) && PostMessage(hit,0x0202,IntPtr.Zero,xy);
        }
        static bool IsViewport(IntPtr h,Point screen)
        {
            Rectangle bounds;
            return IsWindowVisible(h) && ClassOf(h)=="Jupiter 3D View" && ScreenToClient(h,ref screen) &&
                GetClientRect(h,out bounds) && bounds.Contains(screen);
        }

        static IntPtr OptionsButton(uint process,string feature)
        {
            IntPtr found=IntPtr.Zero;
            EnumWindows(delegate(IntPtr top,IntPtr unused){
                if(ProcessOf(top)!=process || !IsWindowVisible(top))return true;
                EnumChildWindows(top,delegate(IntPtr child,IntPtr unused2){
                    if(!IsWindowVisible(child) || GetDlgCtrlID(child)!=32601 || ClassOf(child)!="jbutton")return true;
                    var row=GetParent(child);
                    if(Caption(GetDlgItem(row,32599))!="Options" || ClassOf(GetDlgItem(row,32600))!="ComboBox")return true;
                    // The Options row and Name row belong to the same native task panel.
                    var panel=GetParent(row);
                    while(panel!=IntPtr.Zero && ClassOf(panel)!="XTPDockingPaneTabbedContainer")panel=GetParent(panel);
                    if(panel==IntPtr.Zero || Caption(panel)!="Hole")return true;
                    EnumChildWindows(panel,delegate(IntPtr edit,IntPtr unused3){
                        if(GetDlgCtrlID(edit)==1412 && ClassOf(edit)=="Edit" && EditText(edit)==feature){found=child;return false;}
                        return true;
                    },IntPtr.Zero);
                    return found==IntPtr.Zero;
                },IntPtr.Zero);
                return found==IntPtr.Zero;
            },IntPtr.Zero);
            return found;
        }

        static string EditText(IntPtr edit)
        {
            var text=new StringBuilder(512);UIntPtr result;
            return SendMessageTimeout(edit,0x000D,new UIntPtr(512),text,2,200,out result)!=IntPtr.Zero ? text.ToString() : "";
        }
        static IntPtr FindTop(uint process,string cls,string title)
        {
            IntPtr found=IntPtr.Zero;
            EnumWindows(delegate(IntPtr h,IntPtr u){
                if(ProcessOf(h)==process && IsWindowVisible(h) && ClassOf(h)==cls && (title==null || Caption(h)==title)){found=h;return false;}
                return true;
            },IntPtr.Zero);
            return found;
        }
        static IntPtr WaitWindow(Func<IntPtr> find,int milliseconds)
        {
            var elapsed=Stopwatch.StartNew();IntPtr found;
            while((found=find())==IntPtr.Zero && elapsed.ElapsedMilliseconds<milliseconds)Thread.Sleep(40);
            return found;
        }
        static uint ProcessOf(IntPtr h){uint process;GetWindowThreadProcessId(h,out process);return process;}
        static string ClassOf(IntPtr h){var s=new StringBuilder(128);GetClassName(h,s,s.Capacity);return s.ToString();}
        static string Caption(IntPtr h){var s=new StringBuilder(256);GetWindowText(h,s,s.Capacity);return s.ToString();}
        delegate bool Visitor(IntPtr h,IntPtr u);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visit,IntPtr u);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,Visitor visit,IntPtr u);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent,IntPtr child);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr parent,int id);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint process);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point p);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rectangle bounds);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref Point p);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h,int msg,UIntPtr w,StringBuilder l,uint flags,uint ms,out UIntPtr result);
    }
}
