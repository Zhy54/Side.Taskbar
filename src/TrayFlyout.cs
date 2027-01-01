using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WindowShelf {
// Explorer can repeatedly raise the taskbar while a notification icon is
// being moved. Keep the decision until release, even outside the tray.
sealed class TrayDragOrder {
    IntPtr owner;
    internal bool Hold(IntPtr bar,bool pressed,bool onTray,bool onOverflow) {
        if(!pressed || bar!=owner)owner=IntPtr.Zero;
        if(pressed && (onTray || onOverflow))owner=bar;
        return owner!=IntPtr.Zero;
    }
}
partial class ShelfForm {
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    static bool PrimaryDown(){return GetAsyncKeyState(SystemInformation.MouseButtonsSwapped?2:1)<0;}
    readonly TrayDragOrder trayDrag=new TrayDragOrder();
    Timer trayWatch;
    bool nearTray,held;
    void StopTrayWatch(){
        nearTray=held=false;
        trayDrag.Hold(IntPtr.Zero,false,false,false);
        if(trayWatch!=null){trayWatch.Dispose();trayWatch=null;}
    }
    // Arm the painted rail before Explorer raises its taskbar. No global
    // input hook. Away from the tray the tick only checks the pointer.
    void WatchTray(){
        if(!cover || !Visible || paused || temporarilyHidden || taskbarHandle==IntPtr.Zero){
            if(trayWatch!=null)StopTrayWatch();
            return;
        }
        if(trayWatch!=null || testMode)return;
        trayWatch=new Timer{Interval=40};
        trayWatch.Tick+=delegate{
            if(restoringOrder || !Visible || paused || temporarilyHidden || !cover)return;
            bool inside=trayRect.Contains(Cursor.Position);
            bool pressed=(inside || held || overflow!=IntPtr.Zero) && PrimaryDown();
            if((inside!=nearTray || (held && !pressed) || (inside && pressed && !held && !dragging && !thumbDrag))
                && !Host.HoldForCapture())RestoreOrder();
        };
        trayWatch.Start();
    }
    sealed class BarOwner : IWin32Window {
        public IntPtr Handle {get;set;}
    }
    // Only our painted copy is owned by the bar. Explorer's own windows
    // and the live shelf keep their original owners, geometry and input.
    sealed class RailCover : Form {
        internal IntPtr Bar;
        internal Region SourceClip;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr h,uint color,byte alpha,uint flags);
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);
            SetLayeredWindowAttributes(Handle,0,255,2);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
            base.WndProc(ref m);
        }
        internal RailCover(){
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;
            TopMost=true;
            DoubleBuffered=true;
            BackgroundImageLayout=ImageLayout.None;
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{
            var c=base.CreateParams;c.ExStyle|=0x080800A0;return c;
        }}
        protected override void Dispose(bool disposing){
            if(disposing && BackgroundImage!=null){
                var image=BackgroundImage;BackgroundImage=null;image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    RailCover railCover;
    bool restoringOrder;
    IntPtr overflow;
    void ReleaseRail(){
        var old=railCover;railCover=null;overflow=IntPtr.Zero;
        if(old!=null && !old.IsDisposed){
            if(old.Visible)Native.SetWindowPos(old.Handle,IntPtr.Zero,0,0,0,0,0x297);
            old.Dispose();
        }
    }
    protected override void OnVisibleChanged(EventArgs e){
        if(!Visible){StopTrayWatch();ReleaseRail();}
        base.OnVisibleChanged(e);
    }
    internal Rectangle CoverArea(){
        var area=Rectangle.Intersect(Bounds,taskRect);
        if(!cover || area.Width<=0 || area.Height<=0)return Rectangle.Empty;
        area.Height=Math.Min(area.Bottom,trayLayout.Notch.IsEmpty?trayRect.Top:Top+trayLayout.Notch.Top)-area.Top;
        return area.Height>0?area:Rectangle.Empty;
    }
    internal Bitmap PaintRail(Rectangle area){
        area.Offset(-Left,-Top);
        using(var full=new Bitmap(Width,Height)){
            DrawToBitmap(full,ClientRectangle);
            return full.Clone(area,full.PixelFormat);
        }
    }
    void PrepareRail(Rectangle area){
        var guard=new RailCover{Bar=taskbarHandle,SourceClip=Region,BackgroundImage=PaintRail(area),Bounds=area};
        railCover=guard;
        if(Region!=null){
            var region=Region.Clone();
            region.Translate(Left-area.Left,Top-area.Top);
            region.Intersect(new Rectangle(Point.Empty,area.Size));
            guard.Region=region;
        }
    }
    void FastRail(){
        if(restoringOrder || railCover==null || railCover.IsDisposed || !railCover.Visible ||
            railCover.Bar!=taskbarHandle || !Native.IsAbove(taskbarHandle,Handle))return;
        // Some shell moves explicitly skip owned windows. Repair only the
        // already painted strip, leaving the main window and popup alone.
        Native.KeepAboveTaskbar(railCover.Handle,taskbarHandle);
    }
    bool ProtectRail(IntPtr popup){
        var area=CoverArea();
        if(area.IsEmpty || !Native.IsWindowVisible(taskbarHandle))return false;
        if(railCover==null || railCover.IsDisposed || !railCover.Visible ||
            railCover.Bar!=taskbarHandle || railCover.Bounds!=area || railCover.SourceClip!=Region){
            ReleaseRail();
            PrepareRail(area);
            var guard=railCover;
            try {
                guard.Show(new BarOwner{Handle=taskbarHandle});
                guard.Update();
            } catch(System.ComponentModel.Win32Exception){ReleaseRail();return false;}
              catch(InvalidOperationException){ReleaseRail();return false;}
            // Park behind the real shelf or just above the bar. Never
            // place the new window above a menu already covering the bar.
            IntPtr previous=Native.GetWindow(taskbarHandle,3);
            if(previous!=guard.Handle && previous!=IntPtr.Zero)
                Native.SetWindowPos(guard.Handle,previous,0,0,0,0,0x213);
        }
        overflow=popup;
        Native.KeepAboveTaskbar(railCover.Handle,taskbarHandle);
        return true;
    }
    void RestoreOrder(){
        RestoreOrderFor(Native.FindWindow(Native.OverflowClass,null));
    }
    void RestoreOrderFor(IntPtr popup){
        WatchTray();
        ReconcileOrder(popup,cover && PrimaryDown(),Cursor.Position);
    }
    void ReconcileOrder(IntPtr popup,bool pressed,Point cursor){
        if(restoringOrder)return;
        restoringOrder=true;
        try{
            Rectangle panel;
            bool open=Native.TrayPopup(taskbarHandle,popup,out panel);
            bool eligible=cover && taskbarHandle!=IntPtr.Zero && !dragging && !thumbDrag;
            nearTray=trayRect.Contains(cursor);
            held=trayDrag.Hold(taskbarHandle,eligible && pressed,nearTray,open && panel.Contains(cursor));
            bool behindPopup=open && Native.WaitForOverflow(true,true,Native.IsAbove(taskbarHandle,popup),Bounds,panel);
            // Keep the tray menu above the bar before stacking our windows under it.
            if(TrayMenuVisible)Native.KeepAboveTaskbar(Host.trayMenu.Handle,taskbarHandle);
            bool protect=eligible && (nearTray || held || open);
            if(protect && ProtectRail(open?popup:IntPtr.Zero) && (held || behindPopup))return;
            if(!behindPopup)Native.KeepAboveTaskbar(Handle,taskbarHandle);
            if(protect && railCover!=null && railCover.Visible && Native.IsAbove(Handle,taskbarHandle) &&
                Native.IsAbove(railCover.Handle,Handle))
                Native.SetWindowPos(railCover.Handle,Handle,0,0,0,0,0x213);
            if(railCover!=null && (!protect || railCover.IsDisposed || railCover.Bar!=taskbarHandle || CoverArea().IsEmpty)){
                ReleaseRail();
                if(!behindPopup)Native.KeepAboveTaskbar(Handle,taskbarHandle);
            }
        }finally{restoringOrder=false;}
    }
    const string OneDriveClass="OneDriveReactNativeWin32WindowClass";
    IntPtr flyoutWindow;
    Rectangle flyoutBounds;
    readonly FlyoutClip shelfClip=new FlyoutClip();

    internal static bool OneDrivePanel(string name,string cls,long style) {
        // The tray flyout is an unowned WS_EX_TOOLWINDOW. Leave settings and sync dialogs alone.
        return cls==OneDriveClass && (style&0x80)!=0 &&
            String.Equals(name,"OneDrive",StringComparison.OrdinalIgnoreCase);
    }
    static bool PanelBounds(IntPtr h,out Rectangle bounds) {
        bounds=Rectangle.Empty;
        if(h==IntPtr.Zero || !Native.IsWindowVisible(h) || Native.IsIconic(h) ||
            Native.Class(h)!=OneDriveClass || Native.Cloaked(h))return false;
        var name=Path.GetFileNameWithoutExtension(Native.PathOf(Native.Pid(h)));
        Native.RECT r;
        if(!OneDrivePanel(name,OneDriveClass,Native.GetWindowLongPtr(h,-20).ToInt64()) ||
           !Native.GetWindowRect(h,out r) || r.R<=r.L || r.B<=r.T)return false;
        bounds=r.Rect;
        return true;
    }
    void RefreshFlyout(IntPtr candidate) {
        Rectangle bounds;
        if(PanelBounds(candidate,out bounds))flyoutWindow=candidate;
        else if(candidate==flyoutWindow || !PanelBounds(flyoutWindow,out bounds))flyoutWindow=IntPtr.Zero;
        if(flyoutBounds==bounds)return;
        flyoutBounds=bounds;
        ClipView();
        foreach(var view in mirrors.Values)view.ClipView();
    }
    void ClipView() {
        if(Visible)ApplyShelfClip();
    }
    void ApplyShelfClip() {
        var rail=strip.IsEmpty?Rectangle.Empty:new Rectangle(RailX,0,IconRailWidth(),Height);
        shelfClip.Apply(this,Host.flyoutBounds,rail,strip,Host.searchPanel,trayLayout.Notch);
    }
}

// Cut only the intersection out of our own HWNDs. Win32 uses the same region
// for rendering and hit testing. Never raise, activate or modify another app.
sealed class FlyoutClip {
    Rectangle cut,searchCut,rail,strip,tray;
    Size size;
    internal static Rectangle Cut(Rectangle area,Rectangle panel) {
        Rectangle overlap=Rectangle.Intersect(area,panel);
        if(overlap.Width<=0||overlap.Height<=0)return Rectangle.Empty;
        overlap.Offset(-area.Left,-area.Top);
        return overlap;
    }
    internal static Region Mask(Rectangle client,Rectangle overlap,Rectangle second,Rectangle iconRail,Rectangle titles,Rectangle notch=default(Rectangle)) {
        Region mask=null;
        if(!titles.IsEmpty) {
            mask=new Region(iconRail);
            mask.Union(titles);
        }
        if(!overlap.IsEmpty) {
            if(mask==null)mask=new Region(client);
            mask.Exclude(overlap);
        }
        if(!second.IsEmpty) {
            if(mask==null)mask=new Region(client);
            mask.Exclude(second);
        }
        if(!notch.IsEmpty) {
            if(mask==null)mask=new Region(client);
            mask.Exclude(notch);
        }
        return mask;
    }
    public void Apply(Form form,Rectangle panel,Rectangle iconRail,Rectangle titles,Rectangle search,Rectangle notch) {
        var overlap=Cut(form.Bounds,panel);
        var second=Cut(form.Bounds,search);
        bool same=cut==overlap&&searchCut==second&&rail==iconRail&&strip==titles&&size==form.ClientSize;
        if(same&&notch==tray)return;
        var old=tray;
        var previous=form.Region;
        form.Region=Mask(form.ClientRectangle,overlap,second,iconRail,titles,notch);
        if(previous!=null)previous.Dispose();
        tray=notch;
        searchCut=second;
        cut=overlap;rail=iconRail;strip=titles;size=form.ClientSize;
        if(same&&!old.IsEmpty&&!notch.IsEmpty)form.Invalidate(Rectangle.Union(old,notch));
        else form.Invalidate();
    }
}
}
