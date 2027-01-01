// Exercise the shipped WinForms controls without showing a desktop window,
// running a shell hook, capturing the screen or opening audio devices.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using WindowShelf;

internal static class DockCheck {
    static readonly BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static ShelfForm host;
    static string output;
    static readonly List<string> passed=new List<string>();
    static readonly List<object> samples=new List<object>();
    static T Read<T>(string name){return (T)typeof(ShelfForm).GetField(name,flags).GetValue(host);}
    sealed class FakeProbe : DisplayProbe {
        internal readonly List<ScreenInfo> Connected=new List<ScreenInfo>();
        internal readonly List<BarInfo> PrimaryBars=new List<BarInfo>();
        internal readonly List<BarInfo> SecondaryBars=new List<BarInfo>();
        internal readonly Dictionary<long,List<ChildInfo>> Children=new Dictionary<long,List<ChildInfo>>();
        internal float FallbackDpi=1f;
        internal override ScreenInfo[] Screens(){return Connected.ToArray();}
        internal override float MonitorDpi(Rectangle bounds){return FallbackDpi;}
        internal override BarInfo[] Taskbars(string cls){
            return (cls=="Shell_TrayWnd"?PrimaryBars:SecondaryBars).ToArray();
        }
        internal override ChildInfo[] Trays(IntPtr taskbar,string cls){
            List<ChildInfo> items;
            if(!Children.TryGetValue(taskbar.ToInt64(),out items))return new ChildInfo[0];
            return items.Where(c=>c.Class==cls).ToArray();
        }
        internal void ClearBars(){PrimaryBars.Clear();SecondaryBars.Clear();Children.Clear();}
        internal void SetTray(IntPtr bar,string cls,Rectangle bounds,bool visible=true,int id=1) {
            Children[bar.ToInt64()]=new List<ChildInfo>{new ChildInfo{Handle=new IntPtr(bar.ToInt64()*16+id),Class=cls,Visible=visible,Bounds=bounds}};
        }
    }
    static T ReadOn<T>(ShelfForm form,string name){return (T)typeof(ShelfForm).GetField(name,flags).GetValue(form);}
    static T PropOn<T>(ShelfForm form,string name){return (T)typeof(ShelfForm).GetProperty(name,flags).GetValue(form,null);}
    static void SetOn(ShelfForm form,string name,object value){typeof(ShelfForm).GetField(name,flags).SetValue(form,value);}
    static object RunOn(ShelfForm form,string method,params object[] args){return typeof(ShelfForm).GetMethod(method,flags).Invoke(form,args);}
    static bool Blocks(ShelfForm form,bool shown,Point screenPoint) {
        if(!shown || !form.Bounds.Contains(screenPoint))return false;
        return form.Region==null || form.Region.IsVisible(screenPoint.X-form.Left,screenPoint.Y-form.Top);
    }
    static void VerifyLiveBoundaries() {
        string dir=Path.Combine(output,"boundary");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir,"settings.json"),
            "{\"Language\":\"zh-CN\",\"DefaultLayout\":3,\"ReserveSpace\":true,\"TrayContent\":1,"+
            "\"ExpandedWidth\":280,\"RowHeight\":44,\"HeaderHeight\":34,\"Displays\":{\"\\\\\\\\.\\\\DISPLAY1\":\"all\",\"\\\\\\\\.\\\\DISPLAY2\":\"all\"}}");
        var probe=new FakeProbe();
        int add=0,remove=0,query=0,set=0;
        var work=new WorkArea(delegate(uint message,ref WorkArea.Bar bar){
            switch(message){
                case 0:add++;break;
                case 1:remove++;break;
                case 2:
                    query++;
                    var area=bar.Rect.Rect;
                    int width=area.Width;
                    bool rightEdge=bar.Edge==2u;
                    foreach(var active in probe.PrimaryBars.Concat(probe.SecondaryBars)) {
                        if(!active.Visible)continue;
                        var screen=probe.Connected.FirstOrDefault(s=>s.Device==active.Device);
                        if(String.IsNullOrEmpty(screen.Device))continue;
                        var inter=Rectangle.Intersect(screen.Bounds,area);
                        if(inter.Width<=0||inter.Height<=0)continue;
                        if(ShelfForm.Overlay(screen.Bounds,active.Bounds,rightEdge)) {
                            var clipped=Rectangle.Intersect(screen.Bounds,active.Bounds);
                            if(rightEdge){bar.Rect.R=clipped.Left;bar.Rect.L=bar.Rect.R-width;}
                            else{bar.Rect.L=clipped.Right;bar.Rect.R=bar.Rect.L+width;}
                        } else if(active.Bounds.Width>=active.Bounds.Height && active.Bounds.Top>screen.Bounds.Top) {
                            bar.Rect.B=Math.Min(bar.Rect.B,active.Bounds.Top);
                        }
                    }
                    break;
                case 3:set++;break;
            }
            return new UIntPtr(1);
        });
        using(var shelf=new ShelfForm(dir,true)) {
            var h=shelf.Handle;
            shelf.UseTestEnvironment(probe,work);
            var cfg=ReadOn<AppSettings>(shelf,"settings");
            SetOn(shelf,"targetScreen","all");
            SetOn(shelf,"connected",new[]{@"\\.\DISPLAY1",@"\\.\DISPLAY2"});
            shelf.Model.Windows=Enumerable.Range(1,16).Select(i=>new WindowItem{
                Handle=new IntPtr(100+i),App="App "+i,Title="Window "+i,Group="g"+i,Id="w"+i,Display=i%2==0?@"\\.\DISPLAY2":@"\\.\DISPLAY1"
            }).ToList();

            // Matrix across primary & negative-coordinate secondary, left & right edges, taskbar widths and DPI scales.
            var pBounds=new Rectangle(0,0,2560,1440);
            var sBounds=new Rectangle(-1920,-240,1920,1080);
            int matrixCases=0;
            foreach(bool secondary in new[]{false,true})
            foreach(bool right in new[]{false,true})
            foreach(float dpi in new[]{1f,1.25f,1.5f,2f})
            foreach(int logicalRail in new[]{72,92,128}) {
                Func<int,int> s=v=>(int)Math.Round(v*dpi);
                var mon=secondary?sBounds:pBounds;
                string dev=secondary?@"\\.\DISPLAY2":@"\\.\DISPLAY1";
                int rail=s(logicalRail),trayH=s(190);
                var barRect=new Rectangle(right?mon.Right-rail:mon.Left,mon.Top,rail,mon.Height);
                var trayRect=new Rectangle(barRect.Left,barRect.Bottom-trayH,rail,trayH);
                var barHwnd=new IntPtr(secondary?0x2200+logicalRail:0x1100+logicalRail);
                probe.Connected.Clear();
                probe.Connected.Add(new ScreenInfo{Device=@"\\.\DISPLAY1",Primary=true,Bounds=pBounds,WorkingArea=pBounds});
                probe.Connected.Add(new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=false,Bounds=sBounds,WorkingArea=sBounds});
                probe.ClearBars();
                if(secondary){
                    probe.PrimaryBars.Add(new BarInfo{Handle=new IntPtr(0x1001),Class="Shell_TrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(0,1392,2560,48),Dpi=1f});
                    probe.SecondaryBars.Add(new BarInfo{Handle=barHwnd,Class="Shell_SecondaryTrayWnd",Device=dev,Visible=true,Bounds=barRect,Dpi=dpi});
                    probe.SetTray(barHwnd,"ClockButton",trayRect);
                } else {
                    probe.PrimaryBars.Add(new BarInfo{Handle=barHwnd,Class="Shell_TrayWnd",Device=dev,Visible=true,Bounds=barRect,Dpi=dpi});
                    probe.SetTray(barHwnd,"TrayNotifyWnd",trayRect);
                }
                cfg.RightSide=right;
                cfg.ReserveSpace=true;
                cfg.DefaultLayout=3;
                cfg.TrayContent=1;
                SetOn(shelf,"display",dev);
                bool ok=shelf.ApplyPlacement(true,new Point(mon.Left+mon.Width/2,mon.Top+mon.Height/2));
                int full=Math.Max(rail,s(280));
                int cutTop=trayRect.Top-s(3);
                int trayClientX=right?full-rail/2:rail/2;
                int sideClientX=right?(full-rail)/2:rail+(full-rail)/2;
                int trayClientY=cutTop-shelf.Top+Math.Max(1,trayH/2);
                int aboveClientY=cutTop-shelf.Top-s(12);
                var coverArea=shelf.CoverArea();
                int hitTray=(int)RunOn(shelf,"Hit",new Point(trayClientX,trayClientY));
                var rows=ReadOn<List<ShelfRow>>(shelf,"rows");
                var icon=(Rectangle)RunOn(shelf,"IconRect",rows[0]);
                int hitRow=(int)RunOn(shelf,"Hit",new Point(icon.Left+icon.Width/2,icon.Top+icon.Height/2));
                if(!ok || ReadOn<bool>(shelf,"temporarilyHidden") || shelf.Width!=full || shelf.Height!=mon.Height ||
                   shelf.Left!=(right?mon.Right-full:mon.Left) || shelf.Top!=mon.Top ||
                   coverArea!=new Rectangle(barRect.Left,barRect.Top,rail,cutTop-barRect.Top) ||
                   shelf.Region==null || shelf.Region.IsVisible(trayClientX,trayClientY) ||
                   shelf.Region.IsVisible(trayClientX,shelf.Height-2) ||
                   !shelf.Region.IsVisible(trayClientX,aboveClientY) ||
                   !shelf.Region.IsVisible(sideClientX,trayClientY) ||
                   hitTray!=-1 || hitRow!=0)
                    throw new Exception("Boundary matrix mismatch sec="+secondary+" right="+right+" dpi="+dpi+" rail="+logicalRail);
                matrixCases++;
            }
            Check(matrixCases==48,"Boundary / 48 live ShelfForm placements across primary/secondary negative coords, both edges, 4 DPIs and 3 widths");

            // Secondary monitor boundary failure must hide and release reservation instead of guessing S(96), then recover layout.
            probe.Connected.Clear();
            probe.Connected.Add(new ScreenInfo{Device=@"\\.\DISPLAY1",Primary=true,Bounds=pBounds,WorkingArea=new Rectangle(0,0,2560,1392)});
            probe.Connected.Add(new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=false,Bounds=sBounds,WorkingArea=sBounds});
            probe.ClearBars();
            var secBar=new IntPtr(0x2020);
            probe.PrimaryBars.Add(new BarInfo{Handle=new IntPtr(0x1010),Class="Shell_TrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(0,1392,2560,48),Dpi=1f});
            // Disconnected DISPLAY3 stale bar whose Device snapped to DISPLAY2 must be ignored.
            probe.SecondaryBars.Add(new BarInfo{Handle=new IntPtr(0x2999),Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY2",Visible=true,Bounds=new Rectangle(-3840,-240,92,1080),Dpi=1f});
            // Vertically stacked foreign bar must also be ignored on DISPLAY2.
            probe.SecondaryBars.Add(new BarInfo{Handle=new IntPtr(0x2998),Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(-1920,840,92,1080),Dpi=1f});
            probe.SecondaryBars.Add(new BarInfo{Handle=secBar,Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY2",Visible=true,Bounds=new Rectangle(-92,-240,92,1080),Dpi=1f});
            probe.SetTray(secBar,"ClockButton",new Rectangle(-92,660,92,180));
            cfg.RightSide=true;cfg.ReserveSpace=true;cfg.DefaultLayout=3;cfg.TrayContent=1;
            SetOn(shelf,"display",@"\\.\DISPLAY2");
            Check(shelf.ApplyPlacement(true,new Point(-900,100)) && ReadOn<IntPtr>(shelf,"taskbarHandle")==secBar &&
                  shelf.Bounds==new Rectangle(-280,-240,280,1080) && !shelf.Region.IsVisible(230,920) &&
                  shelf.Region.IsVisible(80,920),"Boundary / secondary ignores stale cross-screen bars and avoids tall 180 px clock");
            int removesBefore=remove,queriesBefore=query;
            // Missing boundary on secondary: no fixed S(96) fallback allowed.
            probe.Children.Remove(secBar.ToInt64());
            Check(!shelf.ApplyPlacement(true,new Point(-900,100)) && ReadOn<bool>(shelf,"temporarilyHidden") &&
                  remove==removesBefore+1 && query==queriesBefore &&
                  ReadOn<IntPtr>(shelf,"taskbarHandle")==IntPtr.Zero &&
                  ReadOn<Rectangle>(shelf,"trayRect").IsEmpty && ReadOn<Rectangle>(shelf,"reservedSlot").IsEmpty &&
                  shelf.CoverArea().IsEmpty && !ReadOn<TraySpace>(shelf,"space").Visible,
                  "Boundary / secondary missing tray hides, clears stale geometry and releases work area without S(96) guess");
            // Hidden or zero-height or stale pre-resize tray rectangles also stay hidden without thrashing WorkArea.
            queriesBefore=query;
            probe.SetTray(secBar,"ClockButton",new Rectangle(-92,660,92,180),false);
            Check(!shelf.ApplyPlacement(true,new Point(-900,100)) && query==queriesBefore,"Boundary / hidden secondary clock rejected before AppBar registration");
            probe.SetTray(secBar,"ClockButton",new Rectangle(-92,839,92,0),true);
            Check(!shelf.ApplyPlacement(true,new Point(-900,100)) && query==queriesBefore,"Boundary / zero-height secondary clock rejected");
            probe.SetTray(secBar,"ClockButton",new Rectangle(-92,660,92,540),true);
            Check(!shelf.ApplyPlacement(true,new Point(-900,100)) && query==queriesBefore,"Boundary / stale oversized pre-resize tray rejected");
            // Hidden dummy TrayNotifyWnd + live ClockButton recovers automatically to user's pinned calendar layout.
            probe.Children[secBar.ToInt64()]=new List<ChildInfo>{
                new ChildInfo{Handle=new IntPtr(0x2021),Class="TrayNotifyWnd",Visible=false,Bounds=new Rectangle(-92,839,92,0)},
                new ChildInfo{Handle=new IntPtr(0x2022),Class="ClockButton",Visible=true,Bounds=new Rectangle(-92,680,92,160)}
            };
            Check(shelf.ApplyPlacement(true,new Point(-900,100)) && !ReadOn<bool>(shelf,"temporarilyHidden") &&
                  shelf.Bounds==new Rectangle(-280,-240,280,1080) && ReadOn<TrayLayout>(shelf,"trayLayout").Docked &&
                  !shelf.Region.IsVisible(230,930) && shelf.Region.IsVisible(80,930),
                  "Boundary / secondary recovers pinned reserved calendar layout when valid ClockButton returns");
            // Monitor disconnect invalidates old screen & reservation; reconnect restores automatically.
            removesBefore=remove;
            probe.Connected.RemoveAll(s=>s.Device==@"\\.\DISPLAY2");
            Check(!shelf.ApplyPlacement(true,new Point(-900,100)) && remove==removesBefore+1 &&
                  ReadOn<IntPtr>(shelf,"taskbarHandle")==IntPtr.Zero,
                  "Boundary / disconnected display invalidates handle and releases work area");
            probe.Connected.Add(new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=false,Bounds=sBounds,WorkingArea=sBounds});
            Check(shelf.ApplyPlacement(true,new Point(-900,100)) && ReadOn<TrayLayout>(shelf,"trayLayout").Docked,
                  "Boundary / reconnected display restores layout");
            // Primary-switch class lag: Shell_SecondaryTrayWnd temporarily on newly-primary screen is still avoided.
            probe.Connected[0]=new ScreenInfo{Device=@"\\.\DISPLAY1",Primary=false,Bounds=pBounds,WorkingArea=pBounds};
            probe.Connected[1]=new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=true,Bounds=sBounds,WorkingArea=sBounds};
            Check(shelf.ApplyPlacement(true,new Point(-900,100)) && ReadOn<bool>(shelf,"cover") && !shelf.Region.IsVisible(230,930),
                  "Boundary / primary switch transition still honors taskbar before Explorer swaps window classes");
            probe.Connected[0]=new ScreenInfo{Device=@"\\.\DISPLAY1",Primary=true,Bounds=pBounds,WorkingArea=pBounds};
            probe.Connected[1]=new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=false,Bounds=sBounds,WorkingArea=sBounds};

            // Notification area expands first (small then multi-row) and then shrinks back; taskbar width also changes in unreserved mode.
            var priBar=new IntPtr(0x1050);
            probe.ClearBars();
            probe.PrimaryBars.Add(new BarInfo{Handle=priBar,Class="Shell_TrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(0,0,92,1440),Dpi=1f});
            probe.SetTray(priBar,"TrayNotifyWnd",new Rectangle(0,1155,92,285));
            cfg.RightSide=false;cfg.ReserveSpace=true;cfg.DefaultLayout=3;cfg.TrayContent=2;
            SetOn(shelf,"display",@"\\.\DISPLAY1");
            Check(shelf.ApplyPlacement(true,new Point(500,500)),"Boundary / primary initial placement");
            var searchEditor=new TextBox{Text="Window",BorderStyle=BorderStyle.FixedSingle};
            shelf.Controls.Add(searchEditor);SetOn(shelf,"searchBox",searchEditor);RunOn(shelf,"PlaceSearch");
            var stableSearch=searchEditor.Bounds;
            int baseBottom=ReadOn<TrayLayout>(shelf,"trayLayout").ListBottom;
            // Small growth (1155 -> 1117), then large growth (1117 -> 820), then shrink back (820 -> 1155).
            probe.SetTray(priBar,"TrayNotifyWnd",new Rectangle(0,1117,92,323));
            Check(shelf.ApplyPlacement(true,new Point(500,500)) &&
                  ReadOn<TrayLayout>(shelf,"trayLayout").ListBottom==baseBottom &&
                  searchEditor.Bounds==stableSearch && !shelf.Region.IsVisible(40,1120) && shelf.Region.IsVisible(40,1105),
                  "Boundary / small expansion exposes new icons while keeping list bottom and search fixed");
            probe.SetTray(priBar,"TrayNotifyWnd",new Rectangle(0,820,92,620));
            Check(shelf.ApplyPlacement(true,new Point(500,500)) &&
                  ReadOn<TrayLayout>(shelf,"trayLayout").ListBottom<=817 &&
                  searchEditor.Bounds==stableSearch && !shelf.Region.IsVisible(40,830) &&
                  shelf.CoverArea()==new Rectangle(0,0,92,817) &&
                  (int)RunOn(shelf,"Hit",new Point(40,825))==-1,
                  "Boundary / large tray expansion lifts list bottom, rail cover and hit targets clear of tray");
            probe.SetTray(priBar,"TrayNotifyWnd",new Rectangle(0,1155,92,285));
            Check(shelf.ApplyPlacement(true,new Point(500,500)) &&
                  ReadOn<TrayLayout>(shelf,"trayLayout").ListBottom==baseBottom &&
                  !shelf.Region.IsVisible(40,1160) && shelf.Region.IsVisible(40,900) &&
                  shelf.CoverArea()==new Rectangle(0,0,92,1152),
                  "Boundary / large tray contraction reclaims list height and rail hit region");
            RunOn(shelf,"EndSearch");

            // Unreserved pinned mode: widening native taskbar from 92 to 128 px rebuilds rail layout without changing outer shelf width.
            cfg.ReserveSpace=false;
            Check(shelf.ApplyPlacement(true,new Point(500,500)) && shelf.Bounds==new Rectangle(0,0,280,1152) && shelf.Region==null,
                  "Boundary / unreserved mode stops above tray");
            int oldIconX=((Rectangle)RunOn(shelf,"IconRect",ReadOn<List<ShelfRow>>(shelf,"rows")[0])).X;
            probe.PrimaryBars[0]=new BarInfo{Handle=priBar,Class="Shell_TrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(0,0,128,1440),Dpi=1f};
            probe.SetTray(priBar,"TrayNotifyWnd",new Rectangle(0,1190,128,250));
            Check(shelf.ApplyPlacement(true,new Point(500,500)) && shelf.Bounds==new Rectangle(0,0,280,1187) &&
                  ((Rectangle)RunOn(shelf,"IconRect",ReadOn<List<ShelfRow>>(shelf,"rows")[0])).X>oldIconX &&
                  PropOn<int>(shelf,"TextLeft")==128,
                  "Boundary / unreserved mode refreshes icon and text columns when taskbar widens");

            // Explorer restart (TaskbarCreated): invalidate old handle, stay hidden while bar or tray is missing, then restore layout & reservation.
            cfg.ReserveSpace=true;cfg.DefaultLayout=3;cfg.TrayContent=1;
            probe.PrimaryBars[0]=new BarInfo{Handle=priBar,Class="Shell_TrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(0,0,92,1440),Dpi=1f};
            probe.SetTray(priBar,"TrayNotifyWnd",new Rectangle(0,1155,92,285));
            Check(shelf.ApplyPlacement(true,new Point(500,500)) && ReadOn<IntPtr>(shelf,"taskbarHandle")==priBar,"Boundary / pre-restart baseline");
            int setsBeforeRestart=set;
            Message created=Message.Create(h,WorkArea.Recreated,IntPtr.Zero,IntPtr.Zero);
            RunOn(shelf,"WndProc",created);
            Check(ReadOn<IntPtr>(shelf,"taskbarHandle")==IntPtr.Zero,"Boundary / TaskbarCreated immediately clears stale taskbar handle");
            probe.ClearBars();
            Check(!shelf.ApplyPlacement(true,new Point(500,500)) && ReadOn<bool>(shelf,"temporarilyHidden"),
                  "Boundary / stay hidden while Explorer has not recreated Shell_TrayWnd yet");
            var newPriBar=new IntPtr(0x3050);
            probe.PrimaryBars.Add(new BarInfo{Handle=newPriBar,Class="Shell_TrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(0,0,92,1440),Dpi=1f});
            Check(!shelf.ApplyPlacement(true,new Point(500,500)),"Boundary / stay hidden until new TrayNotifyWnd has valid bounds");
            probe.SetTray(newPriBar,"TrayNotifyWnd",new Rectangle(0,1140,92,300));
            Check(shelf.ApplyPlacement(true,new Point(500,500)) && ReadOn<IntPtr>(shelf,"taskbarHandle")==newPriBar &&
                  set>setsBeforeRestart && ReadOn<TrayLayout>(shelf,"trayLayout").Docked &&
                  !shelf.Region.IsVisible(40,1145) && shelf.Region.IsVisible(150,1250),
                  "Boundary / Explorer rebuild restores new handle, ABM_SETPOS reservation, calendar and tray cutout");

            // Hover & Reading recovery and non-overlay bottom taskbar mode.
            cfg.DefaultLayout=1;cfg.HoverExpandDelayMs=0;
            Check(shelf.ApplyPlacement(true,new Point(200,500)) && shelf.Bounds==new Rectangle(0,0,92,1137),
                  "Boundary / hover layout starts compact above tray");
            SetOn(shelf,"openMenus",1);
            for(int i=0;i<40;i++)shelf.ApplyPlacement(true,new Point(i%2==0?40:160,200));
            Check(shelf.Width==92 && !ReadOn<bool>(shelf,"hoverExpanded") &&
                  ReadOn<DateTime>(shelf,"enteredAt")==DateTime.MinValue,
                  "Tray menu / cursor over menu never opens compact rail or accrues hover time");
            SetOn(shelf,"openMenus",0);
            Check(shelf.ApplyPlacement(true,new Point(40,200)) && shelf.Bounds==new Rectangle(0,0,280,1137),
                  "Boundary / hover expands above tray when pointer enters rail");
            SetOn(shelf,"openMenus",1);
            SetOn(shelf,"leftAt",DateTime.UtcNow.AddMinutes(-1));
            Check(shelf.ApplyPlacement(true,new Point(600,500)) && shelf.Width==280 &&
                  ReadOn<DateTime>(shelf,"leftAt")==DateTime.MinValue,
                  "Tray menu / expanded shelf stays still until dismissal");
            SetOn(shelf,"openMenus",0);
            probe.Children.Remove(newPriBar.ToInt64());
            Check(!shelf.ApplyPlacement(true,new Point(200,500)),"Boundary / hover hides on tray boundary loss");
            probe.SetTray(newPriBar,"TrayNotifyWnd",new Rectangle(0,1140,92,300));
            Check(shelf.ApplyPlacement(true,new Point(200,500)) && shelf.Bounds==new Rectangle(0,0,92,1137),
                  "Boundary / hover recovers to compact rail instead of testing stale expanded bounds");
            cfg.DefaultLayout=2;
            Check(shelf.ApplyPlacement(true,new Point(500,500)) && shelf.Bounds==new Rectangle(0,0,92,1137),
                  "Boundary / reading layout stays above tray");
            RunOn(shelf,"ReadAt",0);
            Check(shelf.Width==280 && shelf.Bottom==1137 && shelf.Region!=null &&
                  shelf.Region.IsVisible(140,ReadOn<List<ShelfRow>>(shelf,"rows")[0].Bounds.Top+10) &&
                  !shelf.Region.IsVisible(140,shelf.Height-10),
                  "Boundary / reading strip mask preserves desktop click-through and never reaches tray");
            RunOn(shelf,"ClearStrip");
            var oldWindows=shelf.Model.Windows;
            int oldNeighbours=cfg.Neighbours;cfg.Neighbours=0;
            var pair=new List<WindowItem>{
                new WindowItem{Id="r1",Title="First",Group="codex",App="Codex"},
                new WindowItem{Id="r2",Title="Second",Group="codex",App="Codex"}};
            shelf.Model.Windows=pair;
            shelf.Model.Pref.Collapsed.Add("codex");
            shelf.BuildRows();
            RunOn(shelf,"ReadAt",0);
            var readingRows=ReadOn<List<ShelfRow>>(shelf,"rows");
            Check(readingRows.Count==3 && readingRows[0].Header && readingRows[1].Child && readingRows[2].Child &&
                readingRows[1].Bounds.Bottom==readingRows[2].Bounds.Top && readingRows[1].Bounds.Left==92 &&
                shelf.Model.Pref.Collapsed.Contains("codex") && !ReadOn<bool>(shelf,"hoverExpanded"),
                "Reading / folded group presents two titles without expanding rail");
            foreach(var member in readingRows.Skip(1)){
                var labelBox=(Rectangle)RunOn(shelf,"ReadingLabel",member);
                var cross=(Rectangle)RunOn(shelf,"CloseRect",member);
                var center=new Point(labelBox.Left+labelBox.Width/2,labelBox.Top+labelBox.Height/2);
                Check(labelBox.Width>0 && !cross.IntersectsWith(labelBox) && shelf.Region.IsVisible(center) &&
                    (WindowItem)RunOn(shelf,"WindowAt",center)==member.Window &&
                    (WindowItem)RunOn(shelf,"WindowAt",new Point(cross.Left+1,center.Y))==null,
                    "Reading / member title opens only its own window "+member.Window.Id);
            }
            var groupCross=(Rectangle)RunOn(shelf,"CloseRect",readingRows[0]);
            Check(!groupCross.IsEmpty && groupCross.Right<=92 &&
                !groupCross.IntersectsWith(readingRows[1].Bounds),"Reading / group close stays on rail, outside member titles");
            RunOn(shelf,"ClearStrip");shelf.Model.Pref.Collapsed.Remove("codex");shelf.Model.Windows=oldWindows;
            cfg.Neighbours=oldNeighbours;shelf.BuildRows();
            RunOn(shelf,"ClearStrip");
            cfg.DefaultLayout=3;
            probe.ClearBars();
            probe.PrimaryBars.Add(new BarInfo{Handle=newPriBar,Class="Shell_TrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(0,1392,2560,48),Dpi=1f});
            Check(shelf.ApplyPlacement(true,new Point(500,500)) && !ReadOn<bool>(shelf,"cover") &&
                  shelf.Bounds==new Rectangle(0,0,280,1392) && shelf.Region==null,
                  "Boundary / non-overlay mode preserved above horizontal bottom taskbar");

            // ST-0101-B regressions on secondary (-1920,-240,1920,1080) with right vertical taskbar (-92,-240,92,1080).
            var secWorkArea=new Rectangle(-1920,-240,1828,1080);
            var secVertRect=new Rectangle(-92,-240,92,1080);
            var secVertHwnd=new IntPtr(0x2020);
            var staleHorizHwnd=new IntPtr(0x5555);
            var staleHorizRect=new Rectangle(-1920,792,1920,48);
            var primaryHoriz=new BarInfo{Handle=new IntPtr(0x1010),Class="Shell_TrayWnd",Device=@"\\.\DISPLAY1",Visible=true,Bounds=new Rectangle(0,1392,2560,48),Dpi=1f};
            cfg.RightSide=true;cfg.DefaultLayout=3;cfg.TrayContent=1;
            SetOn(shelf,"display",@"\\.\DISPLAY2");

            // 1. Adjacent notification area (-92,720-h,92,120) and clock (-92,840-h,92,h) must both stay exposed.
            foreach(bool reserve in new[]{true,false})
            foreach(int clockH in new[]{60,92,93,120,160})
            foreach(bool clockFirst in new[]{false,true}) {
                probe.Connected.Clear();
                probe.Connected.Add(new ScreenInfo{Device=@"\\.\DISPLAY1",Primary=true,Bounds=pBounds,WorkingArea=new Rectangle(0,0,2560,1392)});
                probe.Connected.Add(new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=false,Bounds=sBounds,WorkingArea=secWorkArea});
                probe.ClearBars();
                probe.PrimaryBars.Add(primaryHoriz);
                probe.SecondaryBars.Add(new BarInfo{Handle=secVertHwnd,Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY2",Visible=true,Bounds=secVertRect,Dpi=1f});
                var notifyChild=new ChildInfo{Handle=new IntPtr(0x2021),Class="TrayNotifyWnd",Visible=true,Bounds=new Rectangle(-92,720-clockH,92,120)};
                var clockChild=new ChildInfo{Handle=new IntPtr(0x2022),Class="ClockButton",Visible=true,Bounds=new Rectangle(-92,840-clockH,92,clockH)};
                probe.Children[secVertHwnd.ToInt64()]=clockFirst
                    ? new List<ChildInfo>{clockChild,notifyChild}
                    : new List<ChildInfo>{notifyChild,clockChild};
                cfg.ReserveSpace=reserve;
                bool shown=shelf.ApplyPlacement(true,new Point(-900,100));
                var notifyPt=new Point(-45,780-clockH);
                var clockPt=new Point(-45,820);
                var railPt=new Point(-45,680-clockH);
                var expectedBounds=reserve?new Rectangle(-280,-240,280,1080):new Rectangle(-280,-240,280,957-clockH);
                bool validShape=shown && shelf.Bounds==expectedBounds && (reserve?shelf.Region!=null && Blocks(shelf,shown,new Point(-180,780-clockH)):shelf.Region==null);
                Check(validShape && !Blocks(shelf,shown,notifyPt) && !Blocks(shelf,shown,clockPt) && Blocks(shelf,shown,railPt),
                    "Boundary / stacked notify+clock exposed reserve="+reserve+" clockH="+clockH+" clockFirst="+clockFirst);
            }
            // Disconnected floating visible TrayNotifyWnd far above ClockButton must still be rejected.
            probe.Children[secVertHwnd.ToInt64()]=new List<ChildInfo>{
                new ChildInfo{Handle=new IntPtr(0x2021),Class="TrayNotifyWnd",Visible=true,Bounds=new Rectangle(-92,120,92,120)},
                new ChildInfo{Handle=new IntPtr(0x2022),Class="ClockButton",Visible=true,Bounds=new Rectangle(-92,680,92,160)}
            };
            bool floatShown=shelf.ApplyPlacement(true,new Point(-900,100));
            Check(!floatShown && !Blocks(shelf,floatShown,new Point(-45,180)),
                "Boundary / disconnected floating visible TrayNotifyWnd rejected");

            // 2. Visible secondary taskbar with transient empty Bounds (twice) must yield instead of acting as no-taskbar mode.
            cfg.ReserveSpace=false;
            var targetClock=new Point(-45,745);
            var activeAbove=new Point(-45,500);
            probe.ClearBars();
            probe.PrimaryBars.Add(primaryHoriz);
            probe.SecondaryBars.Add(new BarInfo{Handle=secVertHwnd,Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY2",Visible=true,Bounds=secVertRect,Dpi=1f});
            probe.SetTray(secVertHwnd,"ClockButton",new Rectangle(-92,680,92,160));
            bool ok0=shelf.ApplyPlacement(true,new Point(-900,100));
            Check(ok0 && shelf.Bounds==new Rectangle(-280,-240,280,917) && !Blocks(shelf,ok0,targetClock) && Blocks(shelf,ok0,activeAbove),
                "Boundary / secondary clock baseline before transient empty bounds");
            probe.SecondaryBars[0]=new BarInfo{Handle=secVertHwnd,Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY2",Visible=true,Bounds=Rectangle.Empty,Dpi=1f};
            bool fail1=shelf.ApplyPlacement(true,new Point(-900,100));
            bool blockFail1=Blocks(shelf,fail1,targetClock);
            bool fail2=shelf.ApplyPlacement(true,new Point(-900,100));
            bool blockFail2=Blocks(shelf,fail2,targetClock);
            Check(!fail1 && !blockFail1 && !fail2 && !blockFail2,
                "Boundary / two consecutive empty taskbar bounds yield without covering clock");
            probe.SecondaryBars[0]=new BarInfo{Handle=secVertHwnd,Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY2",Visible=true,Bounds=secVertRect,Dpi=1f};
            bool restored=shelf.ApplyPlacement(true,new Point(-900,100));
            Check(restored && shelf.Bounds==new Rectangle(-280,-240,280,917) && !Blocks(shelf,restored,targetClock) && Blocks(shelf,restored,activeAbove),
                "Boundary / secondary recovers exact unreserved layout after empty bounds");
            probe.SecondaryBars.Clear();
            probe.Children.Clear();
            probe.Connected[1]=new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=false,Bounds=sBounds,WorkingArea=sBounds};
            bool noBar=shelf.ApplyPlacement(true,new Point(-900,100));
            Check(noBar && !ReadOn<bool>(shelf,"cover") && shelf.Bounds==new Rectangle(-280,-240,280,1080) && Blocks(shelf,noBar,targetClock),
                "Boundary / secondary without taskbar still supports full-height normal shelf");

            // 3. Same-screen stale horizontal bar (-1920,792,1920,48) + live vertical bar in either enumeration order must never cover clock.
            probe.Connected[1]=new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=false,Bounds=sBounds,WorkingArea=secWorkArea};
            var liveBarInfo=new BarInfo{Handle=secVertHwnd,Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY2",Visible=true,Bounds=secVertRect,Dpi=1f};
            var staleBarInfo=new BarInfo{Handle=staleHorizHwnd,Class="Shell_SecondaryTrayWnd",Device=@"\\.\DISPLAY2",Visible=true,Bounds=staleHorizRect,Dpi=1f};
            probe.SetTray(secVertHwnd,"ClockButton",new Rectangle(-92,680,92,160));
            probe.SecondaryBars.Clear();
            probe.SecondaryBars.Add(liveBarInfo);
            probe.SecondaryBars.Add(staleBarInfo);
            bool orderA=shelf.ApplyPlacement(true,new Point(-900,100));
            bool blockClockA=Blocks(shelf,orderA,targetClock);
            bool blockHorizA=Blocks(shelf,orderA,new Point(-45,810));
            probe.SecondaryBars.Clear();
            probe.SecondaryBars.Add(staleBarInfo);
            probe.SecondaryBars.Add(liveBarInfo);
            bool orderB=shelf.ApplyPlacement(true,new Point(-900,100));
            bool blockClockB=Blocks(shelf,orderB,targetClock);
            bool blockHorizB=Blocks(shelf,orderB,new Point(-45,810));
            Check(!orderA && !orderB && !blockClockA && !blockClockB && !blockHorizA && !blockHorizB,
                "Boundary / conflicting horizontal and vertical bars yield safely regardless of enumeration order");
            probe.SecondaryBars.Clear();
            probe.SecondaryBars.Add(liveBarInfo);
            bool afterRemoveStale=shelf.ApplyPlacement(true,new Point(-900,100));
            Check(afterRemoveStale && ReadOn<bool>(shelf,"cover") && shelf.Bounds==new Rectangle(-280,-240,280,917) &&
                !Blocks(shelf,afterRemoveStale,targetClock) && Blocks(shelf,afterRemoveStale,activeAbove),
                "Boundary / removing stale horizontal bar restores normal vertical overlay docking");
            probe.SecondaryBars.Clear();
            probe.Children.Clear();
            probe.SecondaryBars.Add(staleBarInfo);
            probe.Connected[1]=new ScreenInfo{Device=@"\\.\DISPLAY2",Primary=false,Bounds=sBounds,WorkingArea=new Rectangle(-1920,-240,1920,1032)};
            bool horizOnly=shelf.ApplyPlacement(true,new Point(-900,100));
            Check(horizOnly && !ReadOn<bool>(shelf,"cover") && shelf.Bounds==new Rectangle(-280,-240,280,1032) &&
                Blocks(shelf,horizOnly,targetClock) && !Blocks(shelf,horizOnly,new Point(-45,810)),
                "Boundary / single horizontal secondary bar with 792 work-area bottom keeps normal layout");
            Check(!shelf.Visible,"Boundary / no desktop window shown");
        }
    }
    static void Set(string name,object value){typeof(ShelfForm).GetField(name,flags).SetValue(host,value);}
    static object Run(string method,params object[] args) {
        return typeof(ShelfForm).GetMethod(method,flags).Invoke(host,args);
    }
    static void Check(bool ok,string name) {
        if(!ok)throw new InvalidOperationException(name);
        passed.Add(name);
    }
    static FooterLayout Footer(){return (FooterLayout)Run("LayoutFooter");}
    static void Place(int trayY) {
        Set("trayRect",new Rectangle(0,trayY,92,1440-trayY));
        Run("PlaceBody",275);
    }
    static void Click(string action) {
        var r=Footer().Buttons.Single(b=>b.Action==action).Bounds;
        Run("OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,r.Left+r.Width/2,r.Top+r.Height/2,0));
    }
    static string Box(Rectangle b){return String.Join(",",b.X,b.Y,b.Width,b.Height);}
    static void Windows(int count) {
        host.Model.Windows=Enumerable.Range(1,count).Select(i=>new WindowItem{
            Handle=new IntPtr(i),App="Task "+i,Title="Task "+i,Group="app"+i,Id=i.ToString(),Display=@"\\.\DISPLAY2"
        }).ToList();
        host.BuildRows();
    }
    static Bitmap PaintSide(int mode) {
        using(var full=new Bitmap(275,1440)) {
            host.DrawToBitmap(full,host.ClientRectangle);
            // A never-shown parent hides its children. Paint the actual child
            // into its assigned rectangle, as the desktop compositor would.
            if(mode!=0) {
                var widget=Read<TraySpace>("space");
                widget.DrawToBitmap(full,widget.Bounds);
            }
            return full.Clone(new Rectangle(92,1050,183,390),PixelFormat.Format32bppArgb);
        }
    }
    static int Diff(Bitmap a,Bitmap b) {
        int count=0;
        for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)if(a.GetPixel(x,y)!=b.GetPixel(x,y))count++;
        return count;
    }
    static void Verify(int mode,string label) {
        var config=Read<AppSettings>("settings");
        config.TrayContent=mode;
        Place(1155);
        var original=Read<TrayLayout>("trayLayout");
        var rail=host.CoverArea();
        Check(rail==new Rectangle(0,0,92,1152),label+" / cover ends above tray");
        Run("PrepareRail",rail);
        var temporary=Read<Form>("railCover");
        using(var full=new Bitmap(host.Width,host.Height)){
            host.DrawToBitmap(full,host.ClientRectangle);
            using(var expected=full.Clone(rail,full.PixelFormat))
                Check(temporary.Bounds==rail && Diff(expected,(Bitmap)temporary.BackgroundImage)==0,label+" / matching rail pixels");
        }
        Run("RestoreOrder");
        Check(temporary.IsDisposed && Read<Form>("railCover")==null,label+" / release after restore");
        var rows=Read<List<ShelfRow>>("rows");
        var positions=rows.Select(r=>r.Bounds).ToArray();
        var first=Footer();
        var widget=Read<TraySpace>("space");
        Check(original.Docked && host.ClientSize==new Size(275,1440) && !first.Search.IsEmpty &&
            first.Search.Left>=92 && first.Clear.Right==275 && !host.Region.IsVisible(3,1153) &&
            host.Region.IsVisible(3,1130) && host.Region.IsVisible(109,1302),label+" / initial geometry");
        if(mode!=0)Check(widget.Bounds==original.Widget && widget.Bottom==1440 &&
            widget.Parent==host && first.Clear.Bottom==widget.Top,label+" / actual child anchored");
        else Check(first.Clear.Bottom==1440 && original.Widget.IsEmpty,label+" / search at the bottom");
        int moved=0,sized=0;
        EventHandler move=delegate{moved++;},size=delegate{sized++;};
        host.LocationChanged+=move;host.SizeChanged+=size;
        if(widget!=null){widget.LocationChanged+=move;widget.SizeChanged+=size;}
        int differences;
        using(var before=PaintSide(mode)) {
            before.Save(Path.Combine(output,label+".png"),ImageFormat.Png);
            Place(1117);
            using(var after=PaintSide(mode)) {
                differences=Diff(before,after);
                after.Save(Path.Combine(output,label+"-busy.png"),ImageFormat.Png);
            }
            Check(differences==0 && !host.Region.IsVisible(3,1130) && host.Region.IsVisible(109,1302),
                label+" / unchanged side pixels and newly exposed native icons");
        }
        for(int i=0;i<100;i++) {
            Place(i%2==0?1155:1117);
            if(!ReferenceEquals(rows,Read<List<ShelfRow>>("rows")) ||
                !positions.SequenceEqual(rows.Select(r=>r.Bounds)) ||
                !original.SameContent(Read<TrayLayout>("trayLayout")) ||
                Footer().Search!=first.Search || host.Region.IsVisible(47,1130)!=(i%2==0))
                throw new Exception(label+" / layout moved at step "+i+" rows same="+ReferenceEquals(rows,Read<List<ShelfRow>>("rows"))+
                    " positions="+positions.SequenceEqual(rows.Select(r=>r.Bounds))+" layout="+original.SameContent(Read<TrayLayout>("trayLayout"))+
                    " search="+(Footer().Search==first.Search)+" mask="+host.Region.IsVisible(47,1130)+" rect="+host.Bounds+" moves="+moved+" sizes="+sized);
        }
        host.LocationChanged-=move;host.SizeChanged-=size;
        if(widget!=null){widget.LocationChanged-=move;widget.SizeChanged-=size;}
        Check(moved==0 && sized==0,label+" / 100 changes without moving, resizing or rebuilding the list");
        samples.Add(new{mode=label,footer=Box(original.Footer),search=Box(first.Search),widget=Box(original.Widget),
            listY=positions[0].Top,trayTop=new[]{1155,1117},moves=moved,resizes=sized,changes=100,sidePixelDifferences=differences});
        Place(1155);
    }
    [STAThread] static int Main(string[] args) {
        output=Path.GetFullPath(args[0]);
        if(Directory.Exists(output))return 1;
        Directory.CreateDirectory(output);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        File.WriteAllText(Path.Combine(output,"settings.json"),
            "{\"Language\":\"zh-CN\",\"DefaultLayout\":3,\"ReserveSpace\":true,\"TrayContent\":1,"+
            "\"ExpandedWidth\":275,\"RowHeight\":48,\"HeaderHeight\":34,\"Colors\":{\"Header\":\"#EDE3CC\","+
            "\"Background\":\"#F5EFDF\",\"Text\":\"#000000\",\"Accent\":\"#794217\"}}");
        try {
            using(host=new ShelfForm(output,true)) {
                // Production first runs placement from Shown, after handle creation.
                // Create the hidden handle before collecting resize/move events.
                var handle=host.Handle;
                Set("cover",true);Set("anchor",0);Set("display",@"\\.\DISPLAY2");Set("targetScreen","all");
                Set("connected",new[]{@"\\.\DISPLAY2",@"\\.\DISPLAY1"});
                Set("taskRect",new Rectangle(0,0,92,1440));Set("reservedSlot",new Rectangle(92,0,183,1440));
                Windows(7);
                Verify(1,"calendar");
                var widget=Read<TraySpace>("space");
                var initial=widget.month;
                widget.TestClick(174,12);Place(1117);
                Check(widget.month==initial.AddMonths(1),"Calendar / month navigation survives tray update");
                widget.TestClick(7,12);Check(widget.month==initial,"Calendar / back");
                var wheel=new HandledMouseEventArgs(MouseButtons.None,0,90,120,-120);
                typeof(Control).GetMethod("OnMouseWheel",flags).Invoke(widget,new object[]{wheel});
                Check(wheel.Handled && widget.month==initial.AddMonths(1),"Calendar / wheel does not also turn window pages");
                widget.TestClick(7,12);
                var calendarArea=Footer().Search;
                Verify(2,"tasks");
                Check(Footer().Search==calendarArea,"Search / switching widgets leaves search in place");
                var items=Read<TaskBook>("tasks");
                items.Put(-1,"Example task",false);
                widget.TestClick(12,48);Place(1155);
                Check(items.Items[0].Done,"Tasks / checkbox survives tray update");
                for(int n=0;n<10;n++)items.Put(-1,"Example "+n,false);
                widget.TestClick(164,244);
                int offset=(int)typeof(TraySpace).GetField("scroll",flags).GetValue(widget);
                Place(1117);Place(1155);
                Check(offset>0 && (int)typeof(TraySpace).GetField("scroll",flags).GetValue(widget)==offset,
                    "Tasks / pagination retained");
                Verify(0,"plain");
                Windows(55);
                Click("next");Place(1117);
                Check(Read<int>("page")==1,"Navigation / next at drawn coordinates");
                Click("prev");Place(1155);
                Check(Read<int>("page")==0,"Navigation / previous at drawn coordinates");
                Click("scope");Check(Read<string>("selectedScope")=="local","Navigation / local selection");
                Set("targetScreen",@"\\.\DISPLAY2");Click("scope");Check(Read<string>("selectedScope")=="all","Navigation / all selection");
                Click(@"device:\\.\DISPLAY1");Check(Read<string>("selectedScope")==@"\\.\DISPLAY1","Navigation / other screen");
                Set("targetScreen","all");Read<AppSettings>("settings").TrayContent=1;Place(1155);
                using(var nav=PaintSide(1)) {
                    nav.Save(Path.Combine(output,"pages.png"),ImageFormat.Png);
                    Place(1117);
                    using(var after=PaintSide(1))
                        Check(Diff(nav,after)==0,"Paging / stable side pixels with visible arrows and page number");
                    Place(1155);
                }
                var editor=new TextBox{Text="Task",BorderStyle=BorderStyle.FixedSingle};
                host.Controls.Add(editor);Set("searchBox",editor);Run("PlaceSearch");
                var b=editor.Bounds;
                editor.Select(1,2);Place(1117);Place(1155);
                Check(editor.Bounds==b && editor.SelectionStart==1 && editor.SelectionLength==2 && editor.Text=="Task" &&
                    Footer().Search.Contains(b),"Search / input, selection and coordinates stay fixed");
                Run("EndSearch");Check(editor.Text=="","Search / clear");
                Set("flyoutBounds",new Rectangle(104,610,450,800));Run("ApplyShelfClip");
                Check(!host.Region.IsVisible(154,1240)&&host.Region.IsVisible(96,1240),"OneDrive / masks child");
                Set("flyoutBounds",Rectangle.Empty);Run("ApplyShelfClip");
                Check(host.Region.IsVisible(154,1240)&&!host.Region.IsVisible(75,1240),"OneDrive / return without covering tray");
                Read<AppSettings>("settings").RightSide=true;
                Set("anchor",2560);Set("taskRect",new Rectangle(2468,0,92,1440));
                Set("reservedSlot",new Rectangle(2285,0,183,1440));Place(1155);
                var rightFooter=Footer().Search;
                Check(host.CoverArea()==new Rectangle(2468,0,92,1152),"Right edge / only taskbar column");
                Place(1117);
                Check(rightFooter==Footer().Search && rightFooter.Left==8 && widget.Left==0 && widget.Bottom==1440 &&
                    !host.Region.IsVisible(193,1200)&&host.Region.IsVisible(159,1240),"Right edge / mirrored actual controls and tray mask");
                Read<AppSettings>("settings").ReserveSpace=false;Place(1155);
                Check(host.Region==null && host.Height==1152 && Footer().Clear.Bottom==1152,"Unreserved / full-width fallback");
                Check(!host.Visible,"No desktop window shown");
            }
            VerifyLiveBoundaries();
            var report=new{samples=samples,passed=passed.Count,checks=passed};
            File.WriteAllText(Path.Combine(output,"dock.json"),new JavaScriptSerializer().Serialize(report));
            Console.WriteLine("PASS "+passed.Count+" control checks");
            return 0;
        } catch(Exception e){Console.Error.WriteLine("After "+passed.Count+" checks: "+e);return 2;}
    }
}
