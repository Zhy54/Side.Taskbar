using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowShelf {
sealed class WorkArea : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    internal struct Bar { public int Size; public IntPtr Handle; public uint Callback,Edge; public Native.RECT Rect; public IntPtr Param; }
    internal delegate UIntPtr Send(uint message,ref Bar data);
    readonly Send send;
    public WorkArea():this(SHAppBarMessage){}
    internal WorkArea(Send callback){send=callback;}
    [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint message,ref Bar data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    internal static readonly int Recreated=RegisterWindowMessage("TaskbarCreated");
    internal const int Change=0x8000+402;
    Bar bar;
    bool registered,dirty,busy;
    Rectangle lastScreen,position;
    int lastWidth;
    public bool Notice(Message m) {
        if(m.Msg==Recreated){registered=false;dirty=true;lastWidth=0;position=Rectangle.Empty;return true;}
        if(!busy && m.Msg==Change && m.WParam.ToInt32()==1){dirty=true;return true;}
        return false;
    }
    public Rectangle Place(IntPtr handle,Rectangle monitor,bool right,int width) {
        if(width<=0){Dispose();return Rectangle.Empty;}
        uint edge=right?2u:0u;
        if(registered && (bar.Handle!=handle||bar.Edge!=edge||lastScreen!=monitor))Dispose();
        if(registered && lastWidth==width && !dirty)return position;
        busy=true;
        try {
            if(!registered) {
                bar=new Bar{Size=Marshal.SizeOf(typeof(Bar)),Handle=handle,Callback=Change,Edge=edge};
                registered=send(0,ref bar)!=UIntPtr.Zero;
                if(!registered)return Rectangle.Empty;
            }
            bar.Rect=new Native.RECT{L=right?monitor.Right-width:monitor.Left,T=monitor.Top,
                R=right?monitor.Right:monitor.Left+width,B=monitor.Bottom};
            if(send(2,ref bar)==UIntPtr.Zero){Dispose();return Rectangle.Empty;}
            if(right)bar.Rect.L=bar.Rect.R-width;
            else bar.Rect.R=bar.Rect.L+width;
            if(lastScreen!=monitor || position!=bar.Rect.Rect || lastWidth!=width)
                if(send(3,ref bar)==UIntPtr.Zero){Dispose();return Rectangle.Empty;}
            lastScreen=monitor;
            lastWidth=width;
            dirty=false;
            return position=bar.Rect.Rect;
        } finally {busy=false;}
    }
    public void Dispose() {
        if(registered)send(1,ref bar);
        registered=false;
        lastWidth=0;
        position=Rectangle.Empty;
    }
}
internal struct ScreenInfo {
    internal string Device;
    internal bool Primary;
    internal Rectangle Bounds,WorkingArea;
}
internal struct BarInfo {
    internal IntPtr Handle;
    internal string Class,Device;
    internal bool Visible;
    internal Rectangle Bounds;
    internal float Dpi;
}
internal struct ChildInfo {
    internal IntPtr Handle;
    internal string Class;
    internal bool Visible;
    internal Rectangle Bounds;
}
internal class DisplayProbe {
    internal static readonly DisplayProbe System=new DisplayProbe();
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint x,out uint y);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,uint flags);
    internal virtual ScreenInfo[] Screens() {
        return Screen.AllScreens.Select(s=>new ScreenInfo{
            Device=s.DeviceName,Primary=s.Primary,Bounds=s.Bounds,WorkingArea=s.WorkingArea
        }).ToArray();
    }
    internal virtual float MonitorDpi(Rectangle bounds) {
        uint dx,dy;
        var center=new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
        return GetDpiForMonitor(MonitorFromPoint(center,2),0,out dx,out dy)==0&&dx>0?dx/96f:1f;
    }
    internal virtual BarInfo[] Taskbars(string cls) {
        var list=new List<BarInfo>();
        var seen=new HashSet<IntPtr>();
        IntPtr h=IntPtr.Zero;
        while((h=Native.FindWindowEx(IntPtr.Zero,h,cls,null))!=IntPtr.Zero && seen.Add(h)) {
            Native.RECT r;
            bool visible=Native.IsWindow(h)&&Native.IsWindowVisible(h)&&!Native.IsIconic(h)&&!Native.Cloaked(h);
            Rectangle rect=visible&&Native.GetWindowRect(h,out r)?r.Rect:Rectangle.Empty;
            string owner=visible?Screen.FromHandle(h).DeviceName:"";
            float dpi=visible?Native.GetDpiForWindow(h)/96f:0f;
            list.Add(new BarInfo{Handle=h,Class=cls,Device=owner,Visible=visible,Bounds=rect,Dpi=dpi});
        }
        return list.ToArray();
    }
    internal virtual ChildInfo[] Trays(IntPtr taskbar,string cls) {
        var list=new List<ChildInfo>();
        if(taskbar==IntPtr.Zero||!Native.IsWindow(taskbar))return list.ToArray();
        var seen=new HashSet<IntPtr>();
        IntPtr h=IntPtr.Zero;
        while((h=Native.FindWindowEx(taskbar,h,cls,null))!=IntPtr.Zero && seen.Add(h)) {
            Native.RECT r;
            bool visible=Native.IsWindow(h)&&Native.IsWindowVisible(h);
            Rectangle rect=visible&&Native.GetWindowRect(h,out r)?r.Rect:Rectangle.Empty;
            list.Add(new ChildInfo{Handle=h,Class=cls,Visible=visible,Bounds=rect});
        }
        return list.ToArray();
    }
}
partial class ShelfForm {
    ShelfForm root;
    readonly Dictionary<string,ShelfForm> mirrors=new Dictionary<string,ShelfForm>();
    DisplayProbe probe=DisplayProbe.System;
    WorkArea reservation=new WorkArea();
    string display,knownDisplay;
    IntPtr knownTaskbar;
    int anchor;
    int roomForExpansion=Int32.MaxValue;
    int ExpandedPixels {get{return ReadingGeometry.Expanded(IconRailWidth(),S(settings.ExpandedWidth),roomForExpansion);}}
    bool cover,hadOverlay;
    List<WindowItem> allWindows=new List<WindowItem>();
    ShelfForm Host {get{return root??this;}}
    internal static string ScreenLabel(Screen screen) {
        return screen.DeviceName.Replace(@"\\.\","")+(screen.Primary?" · "+L.T("primaryScreen"):"")+
            "  "+screen.Bounds.Width+"×"+screen.Bounds.Height;
    }
    internal static string Scope(AppSettings options,string device,bool primary) {
        string value;
        return options.Displays.TryGetValue(device,out value)&&(value=="all"||value=="local"||value=="off")
            ? value : primary?"all":"off";
    }
    static List<WindowItem> Filter(List<WindowItem> source,string mode,string device) {
        return source.Where(w=>mode=="all" || (mode=="local"&&w.Display==device)).ToList();
    }
    void RefreshViews() {
        if(testMode)return;
        display=Screen.PrimaryScreen.DeviceName;
        var enabled=Screen.AllScreens.Where(s=>!s.Primary&&Scope(settings,s.DeviceName,false)!="off").ToArray();
        foreach(var name in mirrors.Keys.Where(k=>!enabled.Any(s=>s.DeviceName==k)).ToArray()) {
            var old=mirrors[name];
            mirrors.Remove(name);
            old.Close();
            old.Dispose();
        }
        ApplyView(true);
        foreach(var screen in enabled) {
            ShelfForm view;
            if(!mirrors.TryGetValue(screen.DeviceName,out view)) {
                view=new ShelfForm(System.IO.Path.GetDirectoryName(statePath),true);
                view.root=this;
                view.testMode=false;
                view.Model.Pref=Model.Pref;
                view.display=screen.DeviceName;
                mirrors.Add(view.display,view);
            }
            view.ApplyView(false);
        }
    }
    void ApplyView(bool primary) {
        if(settings!=Host.settings) {
            ClearStrip();
            hoverExpanded=false;
            settings=Host.settings;
            SetFonts(scale);
        }
        RefreshTheme(DateTime.Now);
        SelectTasks();
        BuildRows();
        Invalidate();
    }
    void TogglePause() {
        var host=Host;
        host.paused=!host.paused;
        host.timer.Interval=host.paused?1800:300;
        host.tick=0;
        if(!host.paused){
            host.lastScan=DateTime.UtcNow;
            host.RefreshWindows();
        }
        host.UpdatePlacement();
        host.WriteStatus();
    }
    void UpdateMirrors() {
        foreach(var view in mirrors.Values) {
            view.paused=paused;
            view.RefreshTheme(DateTime.Now);
            view.UpdatePlacement();
        }
    }
    void ShutMirrors() {
        foreach(var view in mirrors.Values.ToArray()){view.Close();view.Dispose();}
        mirrors.Clear();
    }
    struct TrayPart { internal Rectangle Raw,Clipped; }
    internal static bool SameEdgeBar(Rectangle monitor,Rectangle bar,bool right) {
        if(bar.Width<=0 || bar.Width>=bar.Height)return false;
        var overlap=Rectangle.Intersect(monitor,bar);
        return overlap.Width>bar.Width/2 && overlap.Height>0 &&
            Math.Abs(right?bar.Right-monitor.Right:bar.Left-monitor.Left)<=4;
    }
    internal static bool Overlay(Rectangle monitor,Rectangle bar,bool right) {
        return SameEdgeBar(monitor,bar,right) && Rectangle.Intersect(monitor,bar).Height>=monitor.Height/2;
    }
    internal static bool ValidTrayPart(Rectangle rawTask,Rectangle task,Rectangle rawTray,out Rectangle clipped) {
        clipped=Rectangle.Empty;
        if(rawTray.Width<=0 || rawTray.Height<=0)return false;
        if(rawTray.Left<rawTask.Left-4 || rawTray.Right>rawTask.Right+4)return false;
        if(rawTray.Top<=rawTask.Top || rawTray.Bottom>rawTask.Bottom+4)return false;
        clipped=Rectangle.Intersect(task,rawTray);
        return clipped.Width>0 && clipped.Height>0 && clipped.Top>task.Top;
    }
    internal static bool ValidTray(Rectangle rawTask,Rectangle task,Rectangle rawTray,out Rectangle clipped) {
        return ValidTrayPart(rawTask,task,rawTray,out clipped) &&
            rawTask.Bottom-rawTray.Bottom<=Math.Max(32,rawTask.Width);
    }
    internal static bool CombineTrays(Rectangle rawTask,Rectangle task,IEnumerable<ChildInfo> children,int maxJoinGap,out Rectangle tray) {
        tray=Rectangle.Empty;
        var parts=new List<TrayPart>();
        foreach(var child in children) {
            if(!child.Visible)continue;
            if(child.Bounds.Width<=0 || child.Bounds.Height<=0)return false;
            Rectangle clipped;
            if(!ValidTrayPart(rawTask,task,child.Bounds,out clipped))return false;
            parts.Add(new TrayPart{Raw=child.Bounds,Clipped=clipped});
        }
        if(parts.Count==0)return false;
        parts.Sort((a,b)=>{
            int cmp=b.Raw.Bottom.CompareTo(a.Raw.Bottom);
            return cmp!=0?cmp:b.Raw.Top.CompareTo(a.Raw.Top);
        });
        if(rawTask.Bottom-parts[0].Raw.Bottom>Math.Max(32,rawTask.Width))return false;
        Rectangle combinedRaw=parts[0].Raw;
        tray=parts[0].Clipped;
        for(int i=1;i<parts.Count;i++) {
            if(combinedRaw.Top-parts[i].Raw.Bottom>maxJoinGap)return false;
            combinedRaw=Rectangle.Union(combinedRaw,parts[i].Raw);
            tray=Rectangle.Union(tray,parts[i].Clipped);
        }
        return !tray.IsEmpty;
    }
    static int Reserve(AppSettings options,bool pinned,int rail,int wide,bool overlay) {
        return Reserve(options.ReserveSpace,pinned,rail,wide,overlay);
    }
    internal static int Reserve(bool enabled,bool pinned,int rail,int wide,bool overlay) {
        if(!enabled)return 0;
        return Math.Max(0,(pinned?Math.Max(rail,wide):rail)-(overlay?rail:0));
    }
    internal void UseTestEnvironment(DisplayProbe customProbe,WorkArea customWorkArea) {
        if(customProbe!=null)probe=customProbe;
        if(customWorkArea!=null){reservation.Dispose();reservation=customWorkArea;}
    }
    void ClearGeometry() {
        taskbarHandle=IntPtr.Zero;
        cover=false;
        taskRect=trayRect=reservedSlot=Rectangle.Empty;
        anchor=0;
        roomForExpansion=Int32.MaxValue;
        trayLayout=default(TrayLayout);
        lastRailWidth=0;
        trayGuide.Reset();
    }
    bool TryMeasureTray(IntPtr taskbar,string cls,Rectangle rawTask,Rectangle task,out Rectangle tray) {
        var classes=cls=="Shell_SecondaryTrayWnd"?new[]{"TrayNotifyWnd","ClockButton"}:new[]{"TrayNotifyWnd"};
        var children=new List<ChildInfo>();
        foreach(var kind in classes)children.AddRange(probe.Trays(taskbar,kind));
        return CombineTrays(rawTask,task,children,Math.Max(24,S(24)),out tray);
    }
    bool GetGeometry() {
        var screens=probe.Screens();
        var screen=screens.FirstOrDefault(s=>s.Device==display);
        if(knownDisplay!=display){knownDisplay=display;knownTaskbar=IntPtr.Zero;}
        if(String.IsNullOrEmpty(screen.Device)||Scope(settings,display,screen.Primary)=="off"){
            knownTaskbar=IntPtr.Zero;ClearGeometry();return false;
        }
        var b=screen.Bounds;
        bool right=RightEdge;
        var primaryBars=probe.Taskbars("Shell_TrayWnd");
        var secondaryBars=probe.Taskbars("Shell_SecondaryTrayWnd");
        var candidates=new List<BarInfo>();
        var seenBars=new HashSet<IntPtr>();
        bool knownStillVisible=false;
        foreach(var item in primaryBars.Concat(secondaryBars)) {
            if(!item.Visible)continue;
            if(item.Handle!=IntPtr.Zero && !seenBars.Add(item.Handle))continue;
            bool isKnown=knownTaskbar!=IntPtr.Zero && item.Handle==knownTaskbar;
            if(isKnown)knownStillVisible=true;
            if(item.Bounds.Width<=0 || item.Bounds.Height<=0) {
                if(item.Device==display || isKnown){ClearGeometry();return false;}
                continue;
            }
            var overlap=Rectangle.Intersect(b,item.Bounds);
            bool onDisplay=(item.Device==display && overlap.Width>0 && overlap.Height>0) ||
                           (overlap.Width>item.Bounds.Width/2 && overlap.Height>item.Bounds.Height/2);
            if(onDisplay)candidates.Add(item);
            else if(isKnown)knownTaskbar=IntPtr.Zero;
        }
        if(!knownStillVisible)knownTaskbar=IntPtr.Zero;
        // Multiple visible taskbars on the same screen are ambiguous; yield until Explorer settles.
        if(candidates.Count>1){ClearGeometry();return false;}
        bool hasBar=candidates.Count==1;
        BarInfo bar=hasBar?candidates[0]:default(BarInfo);
        if(hasBar)knownTaskbar=bar.Handle;
        if(!hasBar && hadOverlay && !primaryBars.Any(t=>t.Visible&&t.Bounds.Width>0&&t.Bounds.Height>0)){
            ClearGeometry();return false;
        }
        if(hasBar && SameEdgeBar(b,bar.Bounds,right) && !Overlay(b,bar.Bounds,right)){ClearGeometry();return false;}
        bool nextCover=hasBar && Overlay(b,bar.Bounds,right);
        float dpi=hasBar&&bar.Dpi>0?bar.Dpi:probe.MonitorDpi(b);
        if(dpi>0&&Math.Abs(dpi-scale)>.02)SetFonts(dpi);
        Rectangle nextTask,nextTray;
        int rail;
        if(nextCover) {
            nextTask=Rectangle.Intersect(b,bar.Bounds);
            // A missing or stale tray boundary must never cover native tray icons or the clock.
            if(nextTask.Width<=0||nextTask.Height<=0||!TryMeasureTray(bar.Handle,bar.Class,bar.Bounds,nextTask,out nextTray)){
                ClearGeometry();return false;
            }
            int top=nextTask.Top+S(settings.TopInset),bottom=nextTray.Top-S(3);
            if(bottom-top<headerHeight+rowHeight){ClearGeometry();return false;}
            rail=nextTask.Width;
        } else {
            rail=S(settings.RailWidth);
            nextTask=nextTray=Rectangle.Empty;
        }
        int reserve=Reserve(Reserves,Pinned,rail,ReadingGeometry.Expanded(rail,S(settings.ExpandedWidth),b.Width),nextCover);
        Rectangle slot=reservation.Place(Handle,b,right,reserve);
        if(nextCover) {
            taskbarHandle=bar.Handle;
            cover=true;
            hadOverlay=true;
            reservedSlot=slot;
            taskRect=nextTask;
            trayRect=nextTray;
            anchor=right?nextTask.Right:nextTask.Left;
        } else {
            var area=slot.IsEmpty?screen.WorkingArea:slot;
            if(area.Bottom-(area.Top+S(settings.TopInset))<headerHeight+rowHeight){ClearGeometry();return false;}
            taskbarHandle=hasBar?bar.Handle:IntPtr.Zero;
            cover=false;
            hadOverlay=false;
            reservedSlot=Rectangle.Empty;
            anchor=slot.IsEmpty?(right?b.Right:b.Left):(right?slot.Right:slot.Left);
            taskRect=new Rectangle(right?anchor-rail:anchor,area.Top,rail,area.Height);
            trayRect=new Rectangle(taskRect.Left,area.Bottom,rail,0);
        }
        roomForExpansion=right?anchor-b.Left:b.Right-anchor;
        return true;
    }
    void AddMove(ContextMenuStrip menu,WindowItem w) {
        var targets=Screen.AllScreens.Where(s=>s.DeviceName!=w.Display).ToArray();
        if(targets.Length<2){menu.Items.Add(L.T("moveOtherDisplay"),null,delegate{MoveToOtherScreen(w);});return;}
        var move=new ToolStripMenuItem(L.T("moveOtherDisplay"));
        foreach(var screen in targets) {
            string destination=screen.DeviceName;
            move.DropDownItems.Add(ScreenLabel(screen),null,delegate{
                string error;
                if(!WindowMover.Move(w,true,out error,destination))tip.Show(error,this,8,headerHeight,3500);
                else Host.RefreshWindows();
            });
        }
        menu.Items.Add(move);
    }
}
}
