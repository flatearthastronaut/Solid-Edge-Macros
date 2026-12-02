using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Accessibility;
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
            IntPtr options=IntPtr.Zero;
            try
            {
                app.Activate();
                window.View.Update();
                app.DoIdle();
                selection.RemoveAll();
                foreach(var point in PickPoints(hole,center))
                {
                    RequireDocument(app,part);
                    int x,y;
                    window.View.TransformModelToDC(point[0],point[1],point[2],out x,out y);
                    if(!PickInView(viewHandle,process,x,y)){RunLog.Write("EDITOR.view","Rim point obscured "+x+","+y);continue;}
                    // The click is posted. Wait for both the selection and a usable
                    // Edit Definition button, since their lifetimes are independent.
                    options=EditSelection(app,part,hole,process,name);
                    RunLog.Write("EDITOR.pick","point="+x+","+y+" editStarted="+(options!=IntPtr.Zero));
                    if(options!=IntPtr.Zero)break;
                    // Clearing SelectSet alone can leave the native Select tool
                    // displaying the previous (now dismissed) contextual controls.
                    RequireDocument(app,part);
                    if(app.GetActiveCommand()!=PartSelectCommand)
                        throw new InvalidOperationException("The active command changed. Check the Hole panel before continuing.");
                    selection.RemoveAll();
                    app.StartCommand((SE.SolidEdgeCommandConstants)PartSelectCommand);
                    app.DoIdle();
                }
                if(options==IntPtr.Zero)throw new InvalidOperationException("Select the new hole and choose Edit Definition, then Hole Options.");
                RunLog.Write("EDITOR.options","feature="+name+" button="+options);
                RequireDocument(app,part);
                // A cold Solid Edge session may take several seconds to load the native
                // hole tables and show this modal dialog. Send the command only once.
                if(!PostMessage(GetParent(options),0x0111,new IntPtr(32601),options) ||
                   WaitWindow(delegate {return FindTop(process,"#32770","Hole Options");},8000)==IntPtr.Zero)
                    throw new InvalidOperationException("Choose Options beside Saved Settings in the Hole panel.");
            }
            finally
            {
                // A hidden rim or a different UI layout can prevent the handoff.
                // Leave the exact completed feature selected for manual editing.
                if(options==IntPtr.Zero && MainWindow.Same(app.ActiveDocument,part) && app.GetActiveCommand()==PartSelectCommand)
                {
                    selection.RemoveAll();
                    selection.Add(hole);
                }
            }
        }

        static IntPtr EditSelection(SE.Application app,Part.PartDocument part,Part.Hole hole,uint process,string featureName)
        {
            var elapsed=Stopwatch.StartNew();
            bool sawSeed=false,sawToolbar=false;
            do
            {
                RequireDocument(app,part);
                if(app.GetActiveCommand()!=PartSelectCommand)
                    throw new InvalidOperationException("The active command changed. Check the Hole panel before continuing.");
                var selection=part.SelectSet;
                if(selection.Count==1 && MainWindow.Same(selection.Item(1),hole))
                {
                    sawSeed=true;
                    // Solid Edge's floating toolbar implements native MSAA. Enumerate
                    // current windows on each poll instead of caching the first HWND.
                    // A ribbon or another floating toolbar may share the same class.
                    var toolbars=new List<IntPtr>();
                    EnumWindows(delegate(IntPtr h,IntPtr unused){
                        if(ProcessOf(h)==process && IsWindowVisible(h) && ClassOf(h)=="XTPToolBar")toolbars.Add(h);
                        return true;
                    },IntPtr.Zero);
                    foreach(var toolbar in toolbars)
                    {
                        sawToolbar=true;
                        IAccessible button;int child;
                        try
                        {
                            if(!FindEditButton(toolbar,out button,out child))continue;
                        }
                        catch(COMException ex)
                        {
                            // The provider can disconnect during discovery when
                            // Solid Edge replaces the toolbar. No action has run.
                            RunLog.Write("EDITOR.toolbar-refresh","lookup HRESULT=0x"+ex.ErrorCode.ToString("X8"));
                            continue;
                        }
                        RequireDocument(app,part);
                        if(app.GetActiveCommand()!=PartSelectCommand || selection.Count!=1 || !MainWindow.Same(selection.Item(1),hole))
                            throw new InvalidOperationException("The active selection changed. Select the new hole to edit it.");
                        if(ProcessOf(toolbar)!=process || !IsWindowVisible(toolbar))continue;
                        try
                        {
                            button.accDoDefaultAction(child);
                        }
                        catch(COMException ex)
                        {
                            RunLog.Write("EDITOR.toolbar-refresh","invoke HRESULT=0x"+ex.ErrorCode.ToString("X8"));
                        }
                        // A disappearing toolbar can drop an action or report a
                        // disconnect after delivery. In both cases the native
                        // editor's Name field tells us whether it reached this hole.
                        app.DoIdle();
                        var options=WaitWindow(delegate{return OptionsButton(process,featureName);},4000);
                        if(options!=IntPtr.Zero)return options;
                        if(app.GetActiveCommand()!=PartSelectCommand)
                            throw new InvalidOperationException("Choose Options beside Saved Settings in the Hole panel.");
                        return IntPtr.Zero; // Select the same seed again to get a fresh toolbar.
                    }
                }
                else if(selection.Count==1 && elapsed.ElapsedMilliseconds>200)
                {
                    // A rim pixel can land on the surrounding face. The next
                    // pick samples the hole interior instead of waiting for its toolbar.
                    break;
                }
                Thread.Sleep(40);
            }while(elapsed.ElapsedMilliseconds<1100);
            RunLog.Write("EDITOR.reselect","seed="+sawSeed+" toolbar="+sawToolbar);
            return IntPtr.Zero;
        }

        static bool FindEditButton(IntPtr toolbar,out IAccessible button,out int childId)
        {
            button=null;childId=0;
            var iid=typeof(IAccessible).GUID;
            IAccessible bar;
            if(AccessibleObjectFromWindow(toolbar,0xfffffffc,ref iid,out bar)!=0 || bar==null)return false; // OBJID_CLIENT
            int count=bar.accChildCount;
            if(count<=0)return false;
            var children=new object[count];int obtained;
            if(AccessibleChildren(bar,0,count,children,out obtained)<0)return false;
            for(int i=0;i<obtained;i++)
            {
                var control=children[i] as IAccessible;
                int id=0; // CHILDID_SELF for an accessible child object.
                if(control==null)
                {
                    if(!(children[i] is int))continue;
                    control=bar;id=(int)children[i];
                }
                if(control.get_accName(id)!="Edit Definition" || !Object.Equals(control.get_accRole(id),43))continue;
                if((Convert.ToInt32(control.get_accState(id)) & 0x8001)!=0)continue; // Invisible or unavailable.
                button=control;childId=id;return true;
            }
            return false;
        }

        static void RequireDocument(SE.Application app,Part.PartDocument part)
        {
            if(!MainWindow.Same(app.ActiveDocument,part))
                throw new InvalidOperationException("Return to the part containing the new hole to edit it.");
        }

        static IEnumerable<double[]> PickPoints(Part.Hole hole,double[] center)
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
            if(nearest==null)yield break;
            double start,end;nearest.GetParamExtents(out start,out end);
            Array parameters=new double[]{start,start+(end-start)*.25,start+(end-start)*.5,start+(end-start)*.75};
            Array coordinates=new double[12];nearest.GetPointAtParam(4,ref parameters,ref coordinates);
            Array entrance=new double[3];
            ((Geometry.Circle)nearest.Geometry).GetCenterPoint(ref entrance);
            var middle=HoleEngine.Vector(entrance);
            for(int i=0;i<4;i++)
            {
                var rim=new[]{(double)coordinates.GetValue(i*3),(double)coordinates.GetValue(i*3+1),(double)coordinates.GetValue(i*3+2)};
                yield return rim;
                // At an oblique view or low zoom, a rounded rim coordinate may
                // hit the cap. A point inside the rim can hit the bore wall or floor.
                if(i==0)yield return middle;
                yield return new[]{(middle[0]+rim[0])/2,(middle[1]+rim[1])/2,(middle[2]+rim[2])/2};
            }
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
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);
        [DllImport("oleacc.dll")] static extern int AccessibleChildren(IAccessible parent,int start,int count,[Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=2)] object[] children,out int obtained);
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
