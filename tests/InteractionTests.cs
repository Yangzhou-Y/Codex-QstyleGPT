using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Mist {
 partial class Companion {
    static void Check(bool condition,string error) {
        if(!condition) throw new Exception(error);
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr CreateWindowEx(int exStyle,string cls,string title,uint style,int x,int y,int w,int h,
        IntPtr owner,IntPtr menu,IntPtr instance,IntPtr data);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint key,byte alpha,uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int command);
    static IntPtr MockWindow(IntPtr owner,bool picker) {
        // Real, transparent Win32 windows, including the standard common-dialog class.
        var h=CreateWindowEx(0x80000,picker?"#32770":"STATIC","",picker?0x80CF0000u:0x00CF0000u,
            180,120,710,520,owner,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        Check(h!=IntPtr.Zero && SetLayeredWindowAttributes(h,0,0,2),"Mock window creation failed");
        ShowWindow(h,4);
        return h;
    }
    internal static int MockHost() {
        var host=new Window{Height=610,Width=810,Top=20,Left=40,Opacity=.008,Background=Brushes.White,ShowActivated=false,
            ShowInTaskbar=false,WindowStyle=WindowStyle.None,AllowsTransparency=true};
        host.Show();
        IntPtr main=new WindowInteropHelper(host).Handle;
        IntPtr picker=MockWindow(main,true);
        IntPtr second=MockWindow(IntPtr.Zero,false);
        foreach(var h in new[]{main,picker,MockWindow(picker,true),MockWindow(IntPtr.Zero,true),
            second,MockWindow(second,true)}) Console.WriteLine(h.ToInt64());
        Console.Out.Flush();
        var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
        timeout.Tick+=delegate {Application.Current.Shutdown();};
        timeout.Start();
        Application.Current.Run();
        return 0;
    }
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point pt);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    void TestCoverage(IntPtr frame,IntPtr surface) {
        // Use near-transparent, non-activating test windows and the OS hit-test,
        // so the test doesn't need to click anything in the actual editor.
        Check((GetWindowLong(surface,-20)&ExTopmost)==0,"Follow surface is globally topmost");
        // Isolate these hit tests from foreground apps on the interactive desktop.
        // Only the transparent test fixtures enter the topmost band.
        SetWindowPos(frame,new IntPtr(-1),0,0,0,0,0x13);
        SetWindowPos(surface,new IntPtr(-1),0,0,0,0,0x213);
        Box b;GetWindowRect(frame,out b);
        Point p=Find<Image>("Art").PointToScreen(new Point(prefs.Size*.5,prefs.Size*.5));
        Point q=badge.PointToScreen(new Point(28,28));
        var face=new System.Drawing.Point((int)p.X,(int)p.Y);
        var cloud=new System.Drawing.Point((int)q.X,(int)q.Y);
        IntPtr blocker=CreateWindowEx(0x08080080,"STATIC","",0x80000100,0,0,1,1,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        try {
            Check(blocker!=IntPtr.Zero && SetLayeredWindowAttributes(blocker,0,1,2),"Occluder creation");
            Action<int,IntPtr,IntPtr> cover=(right,expectedCloud,expectedFace)=>{
                Check(SetWindowPos(blocker,new IntPtr(-1),b.Left,b.Top,right-b.Left,b.Bottom-b.Top,0x50),"Occluder move");
                var wait=Stopwatch.StartNew();
                int stable=0;
                while(stable<3) {
                    Pump();System.Threading.Thread.Sleep(8);
                    var atCloud=WindowFromPoint(cloud);
                    var atFace=WindowFromPoint(face);
                    if(atCloud==expectedCloud && atFace==expectedFace) stable++;else stable=0;
                    // A busy compositor may delay the first paint. Still require
                    // three consecutive hits, including the last sample.
                    if(stable<3 && wait.ElapsedMilliseconds>2500) {
                        throw new Exception(String.Format("Overlap {0} expected cloud {1}, face {2}, got {3} {4}, blocker {5}, host {6}",right,expectedCloud,expectedFace,atCloud,atFace,blocker,frame));}
                }
            };
            cover(cloud.X-60,surface,surface);
            cover((face.X+cloud.X)/2,blocker,surface);
            cover(b.Right,blocker,blocker);
            cover(cloud.X-60,surface,surface);
            Console.WriteLine("Exposed, partially covered, fully covered and restored hit tests passed.");
        } finally {
            DestroyWindow(blocker);
            SetWindowPos(frame,new IntPtr(-2),0,0,0,0,0x13);
            SetWindowPos(surface,new IntPtr(-2),0,0,0,0,0x213);
        }
    }
    internal void TestBackgroundStartup() {
        Check(SelectHost(IntPtr.Zero),"Could not find the open Codex window at startup");
        IntPtr main=target;
        Check(SelectHost(GetShellWindow()) && target==main,"Lost background Codex host");
        Console.WriteLine("Background startup found the current Codex frame.");
    }
    static void Pump() {
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(delegate {frame.Continue=false;}));
        Dispatcher.PushFrame(frame);
    }
    internal void TestFollow() {
        var info=new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"--host") {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
        };
        using(var host=Process.Start(info)) {
            try {
                Func<IntPtr> read=()=>new IntPtr(long.Parse(host.StandardOutput.ReadLine()));
                IntPtr main=read(),picker=read(),nested=read(),unowned=read(),other=read(),otherPicker=read();
                cachedPid=host.Id;isHost=true;
                prefs=new Preferences{Follow=true,Size=162,X=1,Y=1};
                Render();window.Opacity=1;visualRoot.Opacity=.04;
                var standalone=new WindowInteropHelper(window).EnsureHandle();
                dpi=HwndSource.FromHwnd(standalone).CompositionTarget.TransformToDevice.M11;
                StartFollowing(standalone);
                UnhookWinEvent(focusHook);focusHook=IntPtr.Zero;
                Check(SelectHost(nested) && target==main,"Started on a nested dialog");
                Check(SelectHost(otherPicker) && target==other,"Wrong owner when two main windows exist");
                Check(SelectHost(main) && target==main,"Cannot switch main windows");
                Watch(target);
                SetWindowPos(main,IntPtr.Zero,0,0,0,0,0x13);
                Check(ShowSurface(target) && AttachedTo(main),"Could not attach to mock host");
                var handle=standalone;
                Check((GetWindowLong(handle,-16)&0x40000000)==0 && !window.Topmost && window.IsVisible,
                    "Expected a visible owned surface");
                Check(locationHook!=IntPtr.Zero && !fallback.IsEnabled,"Event hook unavailable");
                Check(ReadHostBounds(),"Host bounds missing");
                Position();Pump();
                var art=Find<Image>("Art");
                Point anchor=art.PointToScreen(new Point());
                var announcement=new ResetNotice{Scope="both",At=2000000000};
                ShowCountdown(announcement,announcement.At-10);Position();Pump();
                Check(Find<Viewbox>("NoticeCloud").IsVisible && (art.PointToScreen(new Point())-anchor).Length<=1,
                    "Countdown did not appear above the anchored portrait");
                ShowCountdown(announcement,announcement.At);Position();Pump();
                Check(!Find<Viewbox>("NoticeCloud").IsVisible && (art.PointToScreen(new Point())-anchor).Length<=1,
                    "Countdown moved the portrait on expiry");
                TestCoverage(main,handle);
                sample=new Snapshot();
                sample.Windows.Add(new Meter{WindowMinutes=10080,Remaining=50});
                Render();Position();Pump();
                Check(weekly.Details.Opacity==0 && weekly.Amount.RenderTransform.Value.OffsetY==0,
                    "First quota arrived without a centered opening");
                var wave=(TranslateTransform)weekly.NearWave.Shape.RenderTransform;
                Check(weekly.WavesRunning && wave.HasAnimatedProperties,"Visible water did not start");
                double x0=wave.X;
                var elapsed=Stopwatch.StartNew();
                while(elapsed.ElapsedMilliseconds<200) {Pump();System.Threading.Thread.Sleep(5);}
                Check(Math.Abs(wave.X-x0)>.1,"Liquid surface is not moving");
                var cloud=badge;
                var gauge=weekly.Layer;
                Check(cloudStarted && gauge.Opacity==1 && eyes.Opacity==0,"Cloud should start with quota");
                cloudLoop.SeekAlignedToLastTick(cloud,TimeSpan.FromSeconds(11),TimeSeekOrigin.BeginTime);
                Check(gauge.Opacity==0 && eyes.Opacity==1 && gaze.X>4,"Eyes did not look toward pet");
                Render();
                Check(eyes.Opacity==1 && gaze.X>4,"Quota refresh interrupted gaze");
                HideSurface();Pump();
                Check(!weekly.WavesRunning && !wave.HasAnimatedProperties,"Hidden widget still animating");
                Check(ShowSurface(main) && AttachedTo(main),"Could not reattach");Position();Pump();
                Check(weekly.WavesRunning && wave.HasAnimatedProperties,"Wave animation did not resume");
                Check(eyes.Opacity==1 && !cloudLoop.GetIsPaused(cloud),"Cloud reset instead of resuming");
                var surface=Find<Grid>("Layout");
                foreach(double phase in new[]{11.0,9.8,19.6,8.8}) {
                    cloudLoop.SeekAlignedToLastTick(cloud,TimeSpan.FromSeconds(phase),TimeSeekOrigin.BeginTime);
                    var center=cloud.TranslatePoint(new Point(cloud.ActualWidth/2,cloud.ActualHeight/2),surface);
                    var hit=surface.InputHitTest(center) as Visual;
                    double fromEyes=eyes.Opacity,fromGauge=gauge.Opacity;
                    ClickSurface(hit);
                    if(phase==8.8) {
                        Check(cloudFade==null && cloudLoop.GetCurrentTime(cloud)==TimeSpan.FromSeconds(RevealSeconds) &&
                            weekly.Details.Opacity==1,"Tap on details hid or replayed them");
                    } else {
                        var fade=cloudFade;
                        Check(fade!=null,"Missing click fade");
                        fade.SeekAlignedToLastTick(cloud,TimeSpan.Zero,TimeSeekOrigin.BeginTime);
                        Check(Math.Abs(gauge.Opacity-fromGauge)<.001 && Math.Abs(eyes.Opacity-fromEyes)<.001,
                            "Click jumped from current cloud opacity");
                        fade.SeekAlignedToLastTick(cloud,TimeSpan.FromMilliseconds(170),TimeSeekOrigin.BeginTime);
                        Check(gauge.Opacity>fromGauge && gauge.Opacity<1 && eyes.Opacity<=fromEyes &&
                            (phase!=11 || (eyes.Opacity>0 && eyes.Opacity<1)),"Missing intermediate click fade");
                        ClickSurface(hit);
                        Check(cloudFade==fade,"Repeated click restarted the fade");
                        var wait=Stopwatch.StartNew();
                        while((cloudFade!=null || cloudLoop.GetCurrentTime(cloud)==null) && wait.ElapsedMilliseconds<1500) {
                            Pump();System.Threading.Thread.Sleep(5);
                        }
                        Pump();
                        double expected=phase==9.8?RevealSeconds:0;
                        Check(cloudFade==null && cloudLoop.GetCurrentTime(cloud)>=TimeSpan.FromSeconds(expected) &&
                            cloudLoop.GetCurrentTime(cloud)<TimeSpan.FromSeconds(expected+1) &&
                            weekly.Details.Opacity==(phase==9.8?1:0),
                            "Click fade failed at "+phase+" after "+wait.ElapsedMilliseconds+"ms, fading="+(cloudFade!=null)+
                            ", time="+cloudLoop.GetCurrentTime(cloud)+", paused="+cloudLoop.GetIsPaused(cloud));
                    }
                    Check(gauge.Opacity==1 && eyes.Opacity==0 &&
                        weekly.Value.Text=="50%" && wave.HasAnimatedProperties,
                        "Cloud click failed to reveal quota at phase "+phase);
                    Check(!reactionClock.IsRunning && !busy,"Cloud click triggered portrait or quota fetch");
                }
                cloudLoop.SeekAlignedToLastTick(cloud,TimeSpan.FromSeconds(2.6),TimeSeekOrigin.BeginTime);
                double y=weekly.Amount.RenderTransform.Value.OffsetY;
                double opacity=weekly.Details.Opacity;
                ClickSurface(cloud);
                Check(y<0 && y>-AmountLift && opacity>0 && opacity<1 &&
                    Math.Abs(weekly.Amount.RenderTransform.Value.OffsetY-y)<.01 &&
                    Math.Abs(weekly.Details.Opacity-opacity)<.01,"Tap interrupted the reveal");
                cloudLoop.SeekAlignedToLastTick(cloud,TimeSpan.FromSeconds(11),TimeSeekOrigin.BeginTime);
                Check(eyes.Opacity==1 && !cloudLoop.GetIsPaused(cloud),"Cloud stopped cycling after click");
                var before=FitLayout();
                var shortWindow=new Meter{WindowMinutes=300,Remaining=38,Reset=DateTime.Now.AddHours(2)};
                sample.Windows.Add(shortWindow);Render();Position();Pump();
                Check(FitLayout()==before && fiveHour.WavesRunning && cloudStarted,"Adding five hours moved the widget");
                cloudLoop.SeekAlignedToLastTick(cloud,TimeSpan.FromSeconds(15),TimeSeekOrigin.BeginTime);
                var playback=cloudLoop;
                shortWindow.Remaining=24;Render();
                Check(cloudLoop==playback && fiveHour.Layer.Opacity==1 && fiveHour.Value.Text=="24%" &&
                    weekly.Layer.Opacity==0,"15s background refresh interrupted green phase");
                ClickSurface(fiveHour.Value);
                Check(fiveHour.Layer.Opacity==1 && fiveHour.Details.Opacity==1 && cloudFade==null && !reactionClock.IsRunning && !busy,
                    "Tapping green switched periods or animated the portrait");
                foreach(double t in new[]{15.4,15.8,18.5}) {
                    cloudLoop.SeekAlignedToLastTick(cloud,TimeSpan.FromSeconds(t),TimeSeekOrigin.BeginTime);
                    double label=fiveHour.Period.Opacity,reset=fiveHour.ResetLabel.Opacity;
                    ClickSurface(fiveHour.Value);
                    Check(Math.Abs(fiveHour.Period.Opacity-label)<.01 && Math.Abs(fiveHour.ResetLabel.Opacity-reset)<.01,
                        "Cloud tap interrupted a label transition");
                }
                cloudLoop.SeekAlignedToLastTick(cloud,TimeSpan.FromSeconds(10.2),TimeSeekOrigin.BeginTime);
                Check(fiveHour.Layer.Opacity>0 && fiveHour.Layer.Opacity<1,"Expected fading green gauge");
                ClickSurface(cloud);
                var timer=Stopwatch.StartNew();
                while((cloudFade!=null || cloudLoop.GetCurrentTime(cloud)==null) && timer.ElapsedMilliseconds<1500) {
                    Pump();System.Threading.Thread.Sleep(5);
                }
                Pump();
                Check(cloudFade==null && fiveHour.Layer.Opacity==1 && weekly.Layer.Opacity==0 &&
                    cloudLoop.GetCurrentTime(cloud)>=TimeSpan.FromSeconds(10.4) &&
                    cloudLoop.GetCurrentTime(cloud)<TimeSpan.FromSeconds(11.4),"Green tap lost the active period");
                cloudLoop.SeekAlignedToLastTick(cloud,TimeSpan.FromSeconds(22),TimeSeekOrigin.BeginTime);
                ClickSurface(eyes);
                Check(cloudFade!=null && eyes.Opacity==1,"Gaze click should fade");
                sample.Windows.Remove(shortWindow);Render();Position();Pump();
                Check(cloudFade==null && CloudCycle==20 && !fiveHour.WavesRunning && weekly.Layer.Opacity==1 &&
                    FitLayout()==before,"Stale clock after removing a period mid-fade");
                Console.WriteLine("Cloud clicks, quota changes mid-fade and uninterrupted refresh passed.");
                UpdateLook(1200000);
                Check(changeClock.IsRunning && starred,"Scheduled switch did not start");
                DrawChange(810);Render();Position();Pump();
                Check(classic.IsVisible && stardust.IsVisible && effects.IsVisible &&
                    !cloudLoop.GetIsPaused(cloud) && wave.HasAnimatedProperties,"Refresh broke the transition");
                DrawChange(ChangeMs);
                Check((Find<Image>("StarArt").PointToScreen(new Point())-anchor).Length<=2 &&
                    !classic.IsVisible && !effects.IsVisible && stardust.OpacityMask==null,"Portrait jumped after switch");
                SwitchLook();
                Check(!starred && changeClock.IsRunning,"Manual switch failed");
                HideSurface();Pump();
                Check(!changeClock.IsRunning && classic.OpacityMask==null,"Hidden transition did not settle");
                Check(ShowSurface(main),"Reattach after switch failed");Position();Pump();
                UpdateLook(599999);
                Check(!starred && !changeClock.IsRunning,"Manual switch did not restart countdown");
                var faceHit=surface.InputHitTest(art.TranslatePoint(new Point(70,70),surface)) as Visual;
                for(int count=0;count<6;count++) ClickSurface(faceHit);
                Check(starred && changeClock.IsRunning,"Rapid clicks on the portrait must switch exactly once");
                PortraitClick(10,0);
                Check(starred && lastClick==-1 && previousClick==-1,"Click re-triggered a transition");
                DrawChange(ChangeMs);CancelReaction();
                UpdateLook(599999);Check(starred,"Tap did not restart the ten-minute interval");
                UpdateLook(600000);Check(!starred && changeClock.IsRunning,"Timed change did not resume");
                DrawChange(ChangeMs);
                Render();Position();Pump();
                Box start,first;
                GetWindowRect(target,out start);GetWindowRect(handle,out first);
                var hook=locationHook;
                foreach(var popup in new[]{picker,nested,unowned,main}) {
                    if(popup!=main) Check(SetWindowPos(popup,IntPtr.Zero,360,220,0,0,21),"Picker move failed");
                    Pump();
                    Check(SelectHost(popup) && target==main,"Picker captured the anchor");
                    Watch(target);Position();Pump();
                    Box current;GetWindowRect(handle,out current);
                    Check(locationHook==hook && current.Left==first.Left && current.Top==first.Top,
                        "Picker changed widget position or movement hook");
                }
                Check(SelectHost(picker) && target==main,"Moving host with active picker");
                Check(SelectHost(IntPtr.Zero) && target==main,"Focus transition lost the anchor");
                Check(SelectHost(GetShellWindow()) && target==main,"Switching to another app hid the widget");
                Check(SelectHost(handle) && target==main && locationHook==hook,"Widget focus changed the anchor");
                cachedPid=host.Id;isHost=true;
                Console.WriteLine("Dialogs, focus loss and another foreground app kept the correct anchor.");
                var latency=new List<double>();
                var total=Stopwatch.StartNew();
                for(int i=1;i<=60;i++) {
                    int dx=i*4, dy=(i<=30?i:60-i)*3;
                    var sw=Stopwatch.StartNew();
                    Check(SetWindowPos(target,IntPtr.Zero,start.Left+dx,start.Top+dy,0,0,21),"Mock move failed");
                    while(true) {
                        Pump();
                        Box b;GetWindowRect(handle,out b);
                        if(Math.Abs(b.Left-first.Left-dx)<=1 && Math.Abs(b.Top-first.Top-dy)<=1) break;
                        Check(sw.ElapsedMilliseconds<500,"Missed movement "+i);
                    }
                    latency.Add(sw.Elapsed.TotalMilliseconds);
                    while(total.Elapsed.TotalMilliseconds < i*16.66) {
                        Pump();System.Threading.Thread.Sleep(1);
                    }
                }
                var settle=Stopwatch.StartNew();
                while(settle.ElapsedMilliseconds<160) { Pump();System.Threading.Thread.Sleep(1); }
                Box settled;GetWindowRect(handle,out settled);
                Check(Math.Abs(settled.Left-first.Left-240)<=1 && Math.Abs(settled.Top-first.Top)<=1,"Animation drifted after drag");
                latency.Sort();
                Check(!fallback.IsEnabled,"Motion timer did not stop");
                Check(SelectHost(main) && target==main,"Returning to main window moved the anchor");
                Console.WriteLine("60 native moves, within 1 px. Median {0:F2} ms, p95 {1:F2} ms, max {2:F2} ms.",
                    latency[29],latency[56],latency[59]);
                Watch(IntPtr.Zero);
                Check(locationHook==IntPtr.Zero && !fallback.IsEnabled,"Hook leak");
                Check(SelectHost(other) && ShowSurface(other) && AttachedTo(other),"Switch owner failed");
                prefs.Follow=false;
                Check(ShowSurface(IntPtr.Zero) && window.IsVisible && window.Topmost &&
                    GetWindow(handle,OwnerWindow)!=other,"Standalone transition failed");
                prefs.Follow=true;
                Check(SelectHost(main) && ShowSurface(main) && AttachedTo(main) && !window.Topmost &&
                    (GetWindowLong(handle,-20)&ExTopmost)==0,"Failed to return to follow mode");
            } finally {
                StopFollowing();window.Close();
                if(!host.HasExited) {host.Kill();host.WaitForExit();}
            }
        }
    }
    internal void TestPetMenu(Snapshot data) {
        prefs=new Preferences{Size=162};sample=data;
        AttachInput();Render();
        var refresh=(MenuItem)menu.FindName("RefreshQuota");
        var change=(MenuItem)menu.FindName("ChangeLook");
        Action arrange=()=>{
            UpdateMenuStatus();menu.UpdateLayout();
            menu.Measure(new Size(400,500));
            menu.Arrange(new Rect(menu.DesiredSize));menu.UpdateLayout();
        };
        arrange();
        var status=(TextBlock)refresh.Template.FindName("Status",refresh);
        var highlight=(Border)change.Template.FindName("Highlight",change);
        Check(visualRoot.ContextMenu==menu && status.Visibility==Visibility.Collapsed && highlight.Opacity==0,
            "Wrong default menu state");
        double height=menu.ActualHeight;
        QuotaFailure(new QueryError("网络连接失败，正在重试",true));arrange();
        Check(status.Text=="上次更新 "+data.Time.ToString("HH:mm:ss") && status.ActualHeight>0 &&
            menu.ActualHeight>height,"Missing cached quota timestamp");
        sample=null;arrange();
        Check(status.Text==warning && status.ActualHeight<18,"Menu lost the network error or wrapped it");
        sample=data;warning=null;networkFailures=0;arrange();
        Check(status.Visibility==Visibility.Collapsed && menu.ActualHeight==height,"Stale menu warning");
        // Render the actual highlighted row without moving the system cursor.
        var highlighted=typeof(MenuItem).GetProperty("IsHighlighted");
        highlighted.SetValue(change,true,null);menu.UpdateLayout();
        Check(highlight.Opacity==1,"No menu selection feedback");
        PreviewPetMenu();
        highlighted.SetValue(change,false,null);
        // Briefly open an invisible native popup to exercise focus and hit targets.
        menu.Opacity=0;
        menu.Placement=System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint;
        try {
            menu.IsOpen=true;Pump();
            var popup=PresentationSource.FromVisual(menu) as HwndSource;
            Check(popup!=null && popup.UsesPerPixelOpacity && menu.IsOpen,"The custom popup is not transparent");
            foreach(var child in menu.Items) {
                var item=child as MenuItem;
                if(item==null) continue;
                var center=item.TranslatePoint(new Point(item.ActualWidth/2,item.ActualHeight/2),menu);
                var hit=menu.InputHitTest(center) as Visual;
                Check(item.Icon!=null && item.ActualHeight>=34 && hit!=null &&
                    (hit==item || item.IsAncestorOf(hit)),"Menu action has no hit area");
                // Verify WPF focus within this popup without activating the test process.
                System.Windows.Input.FocusManager.SetFocusedElement(menu,item);Pump();
                var focus=(Border)item.Template.FindName("Highlight",item);
                Check(item.Focusable && item.IsFocused && focus.Opacity==1,"Focus cue missing on "+item.Header);
            }
        } finally {menu.IsOpen=false;Pump();}
        bool wasStar=starred;
        change.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(starred!=wasStar,"Menu did not change the portrait");
        ((MenuItem)menu.FindName("HidePet")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(paused,"Menu did not hide the pet");
        Console.WriteLine("Pet menu: custom popup, icons, selection, status, hit targets, hide and switch passed.");
    }
    void PreviewPetMenu() {
        var layout=Find<Grid>("Layout");
        window.Content=null;
        var size=new Size(layout.Width+24,layout.Height+24);
        visualRoot.Measure(size);visualRoot.Arrange(new Rect(size));visualRoot.UpdateLayout();
        cloudLoop.Begin(badge,true);cloudLoop.Pause(badge);
        cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(4),TimeSeekOrigin.BeginTime);
        int width=(int)Math.Ceiling(size.Width+menu.ActualWidth+24);
        int height=(int)Math.Ceiling(Math.Max(size.Height,menu.ActualHeight)+20);
        var scene=new DrawingVisual();
        using(var dc=scene.RenderOpen()) {
            dc.DrawRectangle(Ink("#F7F5F1"),null,new Rect(0,0,width,height));
            foreach(var element in new FrameworkElement[]{visualRoot,menu}) {
                var bounds=new Rect(element.RenderSize);
                var brush=new VisualBrush(element){Viewbox=bounds,ViewboxUnits=BrushMappingMode.Absolute};
                bounds.Offset(element==menu?size.Width+12:12,(height-bounds.Height)/2);
                dc.DrawRectangle(brush,null,bounds);
            }
        }
        var bitmap=new RenderTargetBitmap(width*2,height*2,192,192,PixelFormats.Pbgra32);
        bitmap.Render(scene);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create("tests/menu.png")) png.Save(stream);
        cloudLoop.Remove(badge);
    }
    internal void TestQuotaOutage() {
        var timeout=new QueryError("timeout",true);
        QuotaFailure(timeout);Render();
        Check(sample==null && weekly.Value.Text=="—" && !showFive && QuotaStatus()=="timeout",
            "An initial outage must leave the quota empty");
        var lastRead=DateTime.Now.AddMinutes(-12);
        var online=new Snapshot{Time=lastRead};
        online.Windows.Add(new Meter{WindowMinutes=10080,Remaining=62,Reset=DateTime.Now.AddDays(2)});
        online.Windows.Add(new Meter{WindowMinutes=300,Remaining=38,Reset=DateTime.Now.AddMinutes(10)});
        sample=online;
        for(int n=0;n<5;n++) {
            QuotaFailure(timeout);Render();
            Check(sample==online && sample.Time==lastRead && weekly.Value.Text=="62%" &&
                fiveHour.Value.Text=="38%" && QuotaStatus()=="上次更新 "+lastRead.ToString("HH:mm:ss"),
                "Retry replaced the last successful online result");
        }
        online.FiveHour.Reset=DateTime.Now.AddSeconds(-1);
        QuotaFailure(timeout);Render();
        Check(sample==online && showWeek && !showFive,"Retry kept a reset period");
        online.Time=DateTime.Now.AddHours(-1);
        QuotaFailure(timeout);Render();
        Check(sample==null && weekly.Value.Text=="—" && !showFive,"Retry kept an expired result");
        Console.WriteLine("Online quota only: empty startup, retries, reset and cache expiry passed.");
    }
    internal void TestCloudStates(Snapshot one,Snapshot two) {
        prefs=new Preferences{Size=152};
        AttachInput();
        sample=two;
        Render();
        Check(window.FindName("Bubble")==null && window.FindName("FarBand")==null &&
            Find<Grid>("Layout").Children.Count==3 && badge.ToolTip==null,"Unexpected popup or second cloud");
        var actions=new List<string>();
        foreach(var child in menu.Items) {
            var choice=child as MenuItem;
            if(choice==null) continue;
            Check(!choice.HasItems,"Unexpected submenu");
            actions.Add(choice.Header.ToString());
        }
        Check(string.Join("|",actions)=="刷新额度|切换形象|检查更新|隐藏到托盘|退出雾羽",
            "Unexpected widget menu");
        foreach(bool follow in new[]{false,true}) {
            prefs.Follow=follow;
            using(var list=TrayMenu()) {
                var standalone=(System.Windows.Forms.ToolStripMenuItem)list.Items[1];
                Check(list.Items.Count==4 && list.Items[0].Text=="显示雾羽" &&
                    standalone.Text=="独立显示在桌面" && standalone.CheckOnClick && standalone.Checked==!follow &&
                    list.Items[2].Text=="随 Codex 自动唤醒" && list.Items[3].Text=="退出雾羽","Unexpected tray menu or mode");
            }
        }
        var layer=Find<Grid>("Layout");
        var art=Find<Image>("Art");
        cloudLoop.Begin(badge,true);cloudLoop.Pause(badge);
        foreach(int size in new[]{90,142,152,162,230}) {
            prefs.Size=size;Render();
            double diameter=Math.Max(43,Math.Min(64,Math.Round(size*.37)));
            Check(badge.Width==diameter && badge.Height==diameter,"Unexpected cloud size");
            layer.Measure(new Size(window.Width,window.Height));
            layer.Arrange(new Rect(0,0,layer.Width,layer.Height));layer.UpdateLayout();
            var box=badge.TransformToAncestor(layer).TransformBounds(new Rect(badge.RenderSize));
            var face=art.TranslatePoint(new Point(.2*size,.5*size),layer);
            Check(box.Left>=-1 && box.Top>=-1 && box.Right<face.X && box.Bottom<face.Y &&
                layer.Width+24<=window.Width && layer.Height+24<=window.Height,"Quota cloud clipped or overlaps face");
            foreach(var gauge in new[]{weekly,fiveHour}) {
                double start=gauge==weekly?0:10.4;
                cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(start+.5),TimeSeekOrigin.BeginTime);
                Func<TextBlock,Rect> line=t=>t.TransformToAncestor(badge).TransformBounds(new Rect(t.RenderSize));
                var centered=line(gauge.Value);
                CheckQuotaText(gauge,false);
                Check(Math.Abs(centered.Left+centered.Width/2-diameter/2)<.1 && gauge.Details.Opacity==0,
                    "First percentage is off center");
                cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(start+4),TimeSeekOrigin.BeginTime);
                CheckQuotaText(gauge,true);
                Rect value=line(gauge.Value),period=line(gauge.Period),time=line(gauge.ResetTime);
                Check(Math.Abs(time.Left+time.Right-diameter)<.5,"Countdown is off center");
                cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(start+6),TimeSeekOrigin.BeginTime);
                CheckQuotaText(gauge,true);
                Check(line(gauge.ResetLabel)==period && line(gauge.Value)==value && line(gauge.ResetTime)==time,
                    "Label swap moved quota text");
                Check(value.Height<centered.Height && gauge.Details.Opacity==1 &&
                    value.Top<period.Top && period.Top<time.Top && time.Bottom<badge.Height &&
                    time.Left>0 && time.Right<badge.Width && time.Width>0,"Quota text order or bounds");
            }
            foreach(var bounds in new[]{new Rect(0,0,260,180),new Rect(-1920,30,1280,800)}) {
                area=bounds;
                foreach(double x in new[]{0.0,1.0}) foreach(double y in new[]{0.0,1.0}) {
                    prefs.X=x;prefs.Y=y;
                    Check(area.Contains(FitLayout()) && prefs.X==x && prefs.Y==y,"Changed anchor");
                }
            }
        }
        cloudLoop.Remove(badge);
        var original=FitLayout();
        Check(weekly.Value.Text=="62%" && fiveHour.Value.Text=="84%" && CloudCycle==30,"Wrong amounts");
        Check(weekly.Period.Text=="weekly" && fiveHour.Period.Text=="5hours","Wrong period labels");
        foreach(var gauge in new[]{weekly,fiveHour}) {
            var fill=gauge.NearWave.Shape.Fill as SolidColorBrush;
            Check(fill!=null && fill.IsFrozen && fill==gauge.FarWave.Shape.Fill &&
                fill.Color==(gauge==weekly?WeeklyLilac:StarMint),"Moving water must use one fixed color per period");
        }
        foreach(var meter in new[]{two.Week,two.FiveHour}) {
            var gauge=meter.Weekly?weekly:fiveHour;
            var saved=meter.Remaining;
            var reset=meter.Reset;
            var loop=cloudLoop;
            var target=reset.Value.ToUniversalTime();
            Action<TimeSpan,string> countdown=(remaining,expected)=>{
                gauge.UpdateCountdown(target-remaining);
                Check(gauge.ResetTime.Text==expected && gauge.Details.Visibility==Visibility.Visible &&
                    cloudLoop==loop,"Wrong countdown or animation restart for "+gauge.Period.Text+" at "+remaining);
            };
            countdown(new TimeSpan(2,5,59,59),"2d 5h");
            countdown(TimeSpan.FromDays(1),"1d 0h");
            countdown(new TimeSpan(23,59,59),"23h 59m");
            countdown(new TimeSpan(3,18,45),"3h 18m");
            countdown(new TimeSpan(0,5,2),"0h 5m");
            countdown(TimeSpan.FromMinutes(1),"0h 1m");
            countdown(TimeSpan.FromSeconds(59),"<1m");
            countdown(TimeSpan.Zero,"—");
            countdown(TimeSpan.FromSeconds(-3),"—");
            meter.Reset=DateTime.UtcNow.AddHours(1).AddMinutes(32).AddSeconds(45).ToLocalTime();
            Render();
            Check(gauge.ResetTime.Text=="1h 32m" && loop==cloudLoop,"Reset-only update restarted animation or lost time");
            meter.Reset=null;Render();
            cloudLoop.Begin(badge,true);cloudLoop.Pause(badge);
            cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(meter.Weekly?7:17),TimeSeekOrigin.BeginTime);
            Check(gauge.ResetTime.Text=="—" && gauge.Details.Visibility==Visibility.Visible &&
                gauge.Value.Text==meter.Percent && gauge.Period.Opacity==1 && gauge.ResetLabel.Opacity==0,
                "Missing timestamp should retain the period label");
            cloudLoop.Remove(badge);
            meter.Reset=reset;
            foreach(double left in new double[]{0,1,12.5,50,75,99,99.9,100}) {
                meter.Remaining=left;Render();
                Check(gauge.Value.Text==meter.Percent && !gauge.Value.Text.Contains(".") &&
                    (gauge.Water.Visibility==Visibility.Visible)==(left>0)
                    && CloudCycle==30,"Empty or full balance lost a period");
                if(left==0) continue;
                double y=((TranslateTransform)gauge.NearWave.Shape.RenderTransform).Y;
                var clip=gauge.Water.Clip.Bounds;
                Check(left==100?y<clip.Top:Math.Abs(clip.Bottom-clip.Height*left/100-y)<.001,"Wrong wave height");
            }
            meter.Remaining=saved;
        }
        sample=one;Render();
        Check(CloudCycle==20 && !showFive && weekly.Value.Text=="99%" && FitLayout()==original,
            "Single-period quota changed cloud position");
        cloudLoop.Begin(badge,true);cloudLoop.Pause(badge);
        cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(11),TimeSeekOrigin.BeginTime);
        Check(eyes.Opacity==1 && fiveHour.Layer.Visibility==Visibility.Collapsed,"Missing first gaze");
        cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(20),TimeSeekOrigin.BeginTime);
        Check(weekly.Layer.Opacity==1 && eyes.Opacity==0 && weekly.Details.Opacity==0,"Weekly-only loop");
        TestReveal(weekly,20);
        cloudLoop.Remove(badge);
        sample=two;
        var week=two.Week;var five=two.FiveHour;
        var resetWeek=week.Reset;var resetFive=five.Reset;
        week.Reset=DateTime.Now.AddSeconds(-1);Render();
        Check(!showWeek && showFive && CloudCycle==20 && fiveHour.Layer.Opacity==1 &&
            fiveHour.Value.Text=="84%" && nextExpiry==two.Time.AddHours(1),"Five-hour-only fallback");
        cloudLoop.Begin(badge,true);cloudLoop.Pause(badge);
        TestReveal(fiveHour,0);
        cloudLoop.Remove(badge);
        week.Reset=resetWeek;five.Reset=DateTime.Now.AddSeconds(-1);Render();
        Check(showWeek && !showFive && CloudCycle==20 && weekly.Layer.Opacity==1,"Expired five-hour data");
        five.Reset=DateTime.Now.AddMinutes(1);Render();
        Check(nextExpiry==five.Reset && showFive,"Failed to schedule expiry");
        five.Reset=resetFive;
        var previous=sample.Time;sample.Time=DateTime.Now.AddMinutes(-48);
        QuotaFailure(new QueryError("timeout",true));Render();
        Check(weekly.Value.Text=="62%" && fiveHour.Value.Text=="84%" && fiveHour.Water.Opacity==1 &&
            weekly.Water.Opacity==1 && QuotaStatus().Contains(sample.Time.ToString("HH:mm:ss")),"Cached data lost");
        sample.Time=DateTime.Now.AddHours(-1);Render();
        Check(weekly.Value.Text=="—" && !showFive && weekly.Details.Visibility==Visibility.Collapsed &&
            weekly.ResetTime.Text=="" && fiveHour.ResetTime.Text=="","Stale data");
        busy=true;Render();
        Check(weekly.Value.Text=="···" && weekly.Details.Visibility==Visibility.Collapsed,"Loading with stale labels");
        busy=false;sample.Time=previous;
        QuotaFailure(new QueryError("login"));Render();
        Check(weekly.Value.Text=="—" && sample==null && !showFive,"Stale data on login failure");
        Console.WriteLine("One cloud, countdown boundaries, period labels, expiry, cache, widget and tray menus, and sizing passed.");
    }
    internal void TestReaction(Snapshot data) {
        prefs=new Preferences();sample=data;lastAttempt=DateTime.Now;
        Render();
        var wing=(System.Windows.Shapes.Path)Find<Canvas>("WingCanvas").Children[0];
        foreach(int size in new[]{90,142,230}) {
            prefs.Size=size;Render();
            Check(Find<Grid>("Pet").Width==size && Find<Grid>("Pet").Height==size,"Wing scale mismatch");
        }
        prefs.Size=142;Render();
        var idle=wing.Data.Bounds;
        var before=FitLayout();
        PetClick();
        Check(reactionClock.IsRunning && before==FitLayout() && !busy && menu==null && badge.ToolTip==null,
            "Click should only flap the wings");
        Animate(110);Check(wing.Data.Bounds.Top<idle.Top-10,"Wings did not lift");
        var layers=Find<Canvas>("WingCanvas").Children;
        Func<bool> clear=()=>layers[3].Opacity==0 && layers[4].Opacity==0 && layers[8].Opacity==0 && layers[9].Opacity==0;
        foreach(int size in new[]{90,142,230}) {
            prefs.Size=size;Render();
            for(int beat=0;beat<3;beat++) {
                Animate(beat*300+190);
                foreach(int i in new[]{3,4,8,9}) {
                    var light=(FrameworkElement)layers[i];
                    Check(light.Opacity>.3,"Missing wing glint");
                    var point=light.RenderTransform.Transform(new Point(0,0));
                    Check((point.X<23 || point.X>127) && point.Y>40 && point.Y<115,"Glint crossed the face");
                }
                Animate(beat*300+299);Check(clear(),"Glint outlived beat");
            }
        }
        prefs.Size=142;Render();Animate(180);
        PetClick();Animate(FlapMs);
        Check(clear() && !reactionClock.IsRunning && wing.Data.Bounds==idle,"Wings did not settle");
        busy=true;PetClick();Check(weekly.Value.Text==data.Week.Percent,"Fetch blocked cached value");
        sample=null;Render();Check(weekly.Value.Text=="···","Uncached loading");
        sample=data;busy=false;Render();
        Check(weekly.Value.Text==data.Week.Percent && reactionClock.IsRunning,"Result blocked on animation");
        warning="模拟失败";Render();Check(weekly.Value.Text=="—","Failure showed old data");
        warning=null;Render();CancelReaction();
        Console.WriteLine("Popup-free wing animation, rapid taps, loading and error checks passed.");
        Demo();
    }
    internal void TestLookClicks(Snapshot data) {
        prefs=new Preferences{Size=152};
        sample=data;nextCheck=DateTime.Now.AddMinutes(1);
        UpdateLook(0);
        int hits=0;
        for(int roll=0;roll<100;roll++) {
            bool before=starred;
            PortraitClick(1000L*roll,roll);
            if(starred!=before) hits++;
            Check((starred!=before)==(roll<2) && reactionClock.IsRunning,
                "Incorrect chance or missing wing animation at roll "+roll);
        }
        Check(hits==2,"Expected exactly two winning rolls out of 100");
        ResetClicks();
        PortraitClick(0,90);PortraitClick(401,90);PortraitClick(801,90);
        Check(starred,"Triplet exceeded the time window");
        PortraitClick(1201,90);
        Check(!starred,"Failed to recognize the last three clicks within 800 ms");
        PortraitClick(0,5);PortraitClick(80,5);
        ClickSurface(weekly.Value);
        PortraitClick(150,5);
        Check(!starred,"A cloud tap must break the sequence");
        ResetClicks();
        PortraitClick(300,15);PortraitClick(380,15);PortraitClick(460,15);
        Check(starred && previousClick==-1 && lastClick==-1,"Triple click should reset the counter");
        PortraitClick(500,1);
        Check(!starred && reactionClock.IsRunning,"Random change lost the regular click action");
        CancelReaction();
        Console.WriteLine("Rolling triple clicks, 2 of 100 rolls, and cloud isolation passed.");
    }
    internal void TestLooks(Snapshot data) {
        prefs=new Preferences{Size=168};
        sample=data;Render();
        UpdateLook(0);
        Check(starred && stardust.Visibility==Visibility.Visible && !changeClock.IsRunning,"New appearance at startup");
        UpdateLook(599999);Check(starred,"Early automatic change");
        UpdateLook(600000);Check(!starred,"Missing 10-minute change");
        UpdateLook(1200000);Check(starred,"Missing 20-minute return");
        UpdateLook(3000010);Check(!starred,"Missed intervals should not queue animations");
        SwitchLook();
        Check(starred && !changeClock.IsRunning && lookClock.IsRunning,"Manual switch clock");
        var wing=(System.Windows.Shapes.Path)Find<Canvas>("StarWings").Children[0];
        var rest=wing.Data.Bounds;
        PortraitClick(0,99);Animate(110);
        Check(reactionClock.IsRunning && wing.Data.Bounds.Top<rest.Top-10,"Star wing click failed");
        Animate(FlapMs);
        Check(wing.Data.Bounds==rest && !reactionClock.IsRunning,"Star wing not settled");
        var layout=Find<Grid>("Layout");
        foreach(int size in new[]{90,152,230}) {
            prefs.Size=size;Render();var w=layout.Width;var h=layout.Height;
            ChangeLook(false,true);DrawChange(830);Render();
            Check(w==layout.Width && h==layout.Height && effects.Visibility==Visibility.Visible &&
                classic.OpacityMask==reveal && stardust.OpacityMask==retire,"Changing layout resized the pet");
            DrawChange(ChangeMs);
            Check(classic.OpacityMask==null && stardust.Visibility==Visibility.Collapsed && !changeClock.IsRunning,
                "Transition left a mask");
            ChangeLook(true,false);
        }
        Console.WriteLine("Two portraits, 10-minute cadence, missed intervals, click, scale and cleanup passed.");
        prefs.Size=168;Render();
        var root=Find<Grid>("Root");
        window.Content=null;
        int width=(int)layout.Width+28,height=(int)layout.Height+28;
        var bg=new DrawingVisual();
        using(var dc=bg.RenderOpen()) dc.DrawRectangle(Ink("#F6F4EE"),null,new Rect(0,0,width,height));
        var gif=new GifBitmapEncoder();
        for(int i=0;i<180;i++) {
            if(i==24 || i==121) ChangeLook(!starred,true);
            if(changeClock.IsRunning) DrawChange((i-(i<121?24:121))*40);
            if(i==3 || i==80) reactionClock.Restart();
            if(reactionClock.IsRunning) Animate((i-(i<80?3:80))*40);
            SampleWaves(i/25.0);
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            var bitmap=new RenderTargetBitmap(width*2,height*2,192,192,PixelFormats.Pbgra32);
            bitmap.Render(bg);bitmap.Render(root);
            if(i==0 || i==6 || i==33 || i==41 || i==46 || i==51 || i==58 || i==76 || i==142) {
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using(var stream=File.Create(i==0?"tests/stardust.png":"tests/switch"+i+".png")) png.Save(stream);
            }
            var frame=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            frame.Render(bg);frame.Render(root);
            gif.Frames.Add(BitmapFrame.Create(frame));
        }
        WriteGif(gif,"tests/switch.gif");
    }
    internal void TestUpdateCloud(Snapshot data) {
        string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try {
            updates=new UpdateState(dir,new Version(1,19,0));
            prefs=new Preferences{Size=172,X=1,Y=1};
            area=new Rect(0,0,1250,720);sample=data;
            AttachInput();Render();
            var now=DateTime.UtcNow;
            var layout=Find<Grid>("Layout");
            var notice=Find<Viewbox>("NoticeCloud");
            var release=Find<Grid>("UpdateContent");
            var dismiss=Find<Grid>("DismissUpdate");
            var row=(MenuItem)menu.FindName("CheckUpdate");
            var anchor=FitLayout();
            updates.Complete(now,new Version(1,20,0));
            RefreshNotice();UpdateMenuStatus();
            Check(row.Header.ToString()=="查看更新" && row.Tag.ToString().Contains("1.20.0") &&
                notice.IsHitTestVisible && release.Visibility==Visibility.Visible &&
                Find<TextBlock>("UpdateVersion").Text=="v1.20.0","Missing update action");
            Check(FitLayout().Bottom==anchor.Bottom && FitLayout().Right==anchor.Right,"Update moved the portrait");
            var reset=new ResetNotice{Scope="both",At=2000000000};
            ShowCountdown(reset,reset.At-90);
            Check(!notice.IsHitTestVisible && release.Visibility==Visibility.Collapsed &&
                Find<TextBlock>("ResetClock").Text=="00:01:30","Update hid reset clock");
            ShowCountdown(reset,reset.At);
            Check(notice.IsHitTestVisible && release.Visibility==Visibility.Visible && updates.Notify,
                "Update did not return after reset");
            notice.BeginAnimation(UIElement.OpacityProperty,null);
            // WPF's input hit testing requires a visible visual tree.
            window.Opacity=0;window.Show();Pump();
            foreach(int size in new[]{90,142,172,230}) {
                prefs.Size=size;Render();
                window.UpdateLayout();
                var box=notice.TransformToAncestor(layout).TransformBounds(new Rect(notice.RenderSize));
                Check(box.Bottom<=badge.TranslatePoint(new Point(),layout).Y &&
                    box.Bottom<=Find<Grid>("Pet").TranslatePoint(new Point(),layout).Y &&
                    layout.Width+24<=window.Width && layout.Height+24<=window.Height,
                    "Update and quota overlap at "+size);
                var hit=layout.InputHitTest(dismiss.TranslatePoint(new Point(17,18),layout)) as Visual;
                Check(hit!=null && (hit==dismiss || dismiss.IsAncestorOf(hit)),"No dismiss hit target at "+size);
            }
            prefs.Size=172;Render();window.UpdateLayout();
            cloudLoop.Pause(badge);
            cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(4),TimeSeekOrigin.BeginTime);
            var preview=new DrawingVisual();
            int width=(int)layout.Width+32,height=(int)layout.Height+32;
            using(var dc=preview.RenderOpen()) {
                dc.DrawRectangle(Ink("#F7F5F1"),null,new Rect(0,0,width,height));
                var origin=layout.TranslatePoint(new Point(),visualRoot);
                var brush=new VisualBrush(visualRoot){Viewbox=new Rect(origin,layout.RenderSize),ViewboxUnits=BrushMappingMode.Absolute};
                dc.DrawRectangle(brush,null,new Rect(new Point(16,16),layout.RenderSize));
            }
            var bitmap=new RenderTargetBitmap(2*width,2*height,192,192,PixelFormats.Pbgra32);
            bitmap.Render(preview);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var stream=File.Create("tests/update.png")) png.Save(stream);
            ClickSurface(dismiss);
            Check(notice.Visibility==Visibility.Collapsed && !updates.Notify && updates.Available!=null &&
                FitLayout()==anchor && weekly.Value.Text==data.Week.Percent,"Dismiss changed portrait or quota");
            Console.WriteLine("Update cloud: hit targets, dismiss, quota, menu and countdown priority passed.");
        } finally {
            window.Close();
            if(Directory.Exists(dir)) {
                File.Delete(Path.Combine(dir,"seen-release.txt"));
                Directory.Delete(dir);
            }
        }
    }
    internal void TestResetCloud(Snapshot data) {
        prefs=new Preferences{Size=172,X=1,Y=1};
        sample=data;
        area=new Rect(0,0,1250,720);
        Render();
        var layout=Find<Grid>("Layout");
        var reset=Find<Viewbox>("NoticeCloud");
        var clock=Find<TextBlock>("ResetClock");
        var upper=badge;
        var art=Find<Image>("Art");
        var notice=new ResetNotice{Scope="codex",At=2000000000};
        Check(reset.Visibility==Visibility.Collapsed && topInset==0,"Unexpected scheduled quota reset cloud");
        ShowCountdown(notice,notice.At-90061);
        Check(clock.Text=="1天 01:01:01","Reset day rollover");
        ShowCountdown(notice,notice.At-86399);
        Check(clock.Text=="23:59:59","Reset time below one day");
        ShowCountdown(notice,notice.At-1);
        Check(clock.Text=="00:00:01","Last second missing");
        ShowCountdown(notice,notice.At);
        Check(reset.Visibility==Visibility.Collapsed && clock.Text=="","Clock survived reset");
        ShowCountdown(notice,notice.At-100);
        ShowCountdown(null,notice.At-99);
        Check(reset.Visibility==Visibility.Collapsed,"Cancelled countdown still visible");
        foreach(int size in new[]{90,142,172,230}) {
            prefs.Size=size;
            Render();
            var before=FitLayout();
            ShowCountdown(notice,notice.At-90061);
            var after=FitLayout();
            Check(before.Right==after.Right && before.Bottom==after.Bottom,"Timer moved portrait");
            layout.Measure(new Size(540,600));
            layout.Arrange(new Rect(0,0,layout.Width,layout.Height));layout.UpdateLayout();
            Func<FrameworkElement,Rect> box=e=>e.TransformToAncestor(layout).TransformBounds(new Rect(e.RenderSize));
            var cloud=box(reset);
            Check(cloud.Width>box(upper).Width && cloud.Height>box(upper).Height &&
                cloud.Bottom<=box(art).Top && cloud.Bottom<=box(upper).Top &&
                cloud.Contains(box(clock)) && box(clock).Width>0,"Reset cloud clipped or overlaps at "+size);
            Check(layout.Width+24<=window.Width && layout.Height+24<=window.Height,"Reset cloud exceeds window");
            area=new Rect(0,0,260,180);
            foreach(int corner in new[]{0,1}) {
                prefs.X=prefs.Y=corner;
                Check(area.Contains(FitLayout()),"Countdown outside small host");
            }
            area=new Rect(0,0,1250,720);
            ShowCountdown(notice,notice.At+1);
            Check(FitLayout()==before && weekly.Value.Text==data.Week.Percent,
                "Weekly value or portrait changed after reset");
        }
        Console.WriteLine("Reset cloud: seconds, days, cancellation, expiry, placement and scaling passed.");
        prefs=new Preferences{Size=172};
        ShowCountdown(notice,notice.At-22184);
        var root=Find<Grid>("Root");
        window.Content=null;
        int width=(int)layout.Width+32,height=(int)layout.Height+32;
        root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
        var bg=new DrawingVisual();
        using(var ctx=bg.RenderOpen()) ctx.DrawRectangle(Ink("#F7F5F1"),null,new Rect(0,0,width,height));
        var gif=new GifBitmapEncoder();
        foreach(int left in new[]{22184,4,3,2,1,0,-1}) {
            ShowCountdown(notice,notice.At-left);
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            var bitmap=new RenderTargetBitmap(width*2,height*2,192,192,PixelFormats.Pbgra32);
            bitmap.Render(bg);bitmap.Render(root);
            if(left==22184) {
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using(var stream=File.Create("tests/reset-cloud.png")) png.Save(stream);
            } else gif.Frames.Add(BitmapFrame.Create(bitmap));
        }
        WriteGif(gif,"tests/reset-cloud.gif",null,100);
    }
    // Font line boxes contain leading. Check the visible ink on the cloud's 60-unit grid.
    static void CheckQuotaText(Gauge gauge,bool expanded) {
        const int scale=4,side=60*scale;
        var image=new RenderTargetBitmap(side,side,96*scale,96*scale,PixelFormats.Pbgra32);
        image.Render((Visual)gauge.Amount.Parent);
        var pixels=new byte[side*side*4];
        image.CopyPixels(pixels,side*4,0);
        var edges=new List<int>();
        bool writing=false;
        for(int y=0;y<side;y++) {
            bool ink=false;
            for(int x=0;x<side;x++) if(pixels[4*(side*y+x)+3]>50) {ink=true;break;}
            if(ink!=writing) {edges.Add(y);writing=ink;}
        }
        Check(edges.Count==(expanded?6:2),"Quota lines merged or clipped");
        Check(Math.Abs(edges[0]+edges[edges.Count-1]-side)<=2*scale,"Quota text off center");
        if(expanded) {
            Check(edges[1]-edges[0]>=9.5*scale,"Percentage shrank");
            Check(edges[2]-edges[1]<=3*scale && edges[4]-edges[3]<=4*scale,"Loose spacing in quota text");
        }
    }
    void TestReveal(Gauge gauge,double start) {
        Action<double> seek=t=>cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(start+t),TimeSeekOrigin.BeginTime);
        seek(1.5);
        Matrix opening=gauge.Amount.RenderTransform.Value;
        Check(gauge.Layer.Opacity==1 && gauge.Details.Opacity==0 && opening.OffsetY==0 &&
            opening.M11>1 && opening.M11==opening.M22,"Uncentered intro");
        seek(2.1);
        Matrix moving=gauge.Amount.RenderTransform.Value;
        Check(gauge.Details.Opacity==0 && moving.OffsetY<0 && moving.OffsetY>-AmountLift &&
            moving.M11<opening.M11 && moving.M11>1 && moving.M11==moving.M22,"Missing lift before details");
        seek(2.7);
        var position=gauge.Amount.RenderTransform.Value;
        double opacity=gauge.Details.Opacity;
        Check(position.OffsetY<moving.OffsetY && position.M11<moving.M11 && opacity>0 && opacity<1,
            "Expected a gradual reveal");
        Render();
        Check(gauge.Amount.RenderTransform.Value==position && opacity==gauge.Details.Opacity,
            "Background refresh restarted the reveal");
        seek(3.4);
        var final=gauge.Amount.RenderTransform.Value;
        Check(final.OffsetY==-AmountLift && final.M11==1 && final.M22==1 && gauge.Details.Opacity==1,
            "Percentage did not settle above the details");
        string time=gauge.ResetTime.Text;
        Check(gauge.ResetLabel.Text=="reset in" && gauge.ResetLabel.Foreground==gauge.Period.Foreground,
            "Wrong reset label or color");
        seek(4.8);
        Check(gauge.Period.Opacity==1 && gauge.ResetLabel.Opacity==0,"Period held for less than 1.6s");
        seek(5);
        double period=gauge.Period.Opacity;
        Check(period>0 && period<1 && gauge.ResetLabel.Opacity==0,"Missing period fade-out");
        Render();
        Check(gauge.Period.Opacity==period,"Refresh rewound the label");
        seek(5.2);
        Check(gauge.Period.Opacity==0 && gauge.ResetLabel.Opacity==0,"Overlapping captions");
        seek(5.4);
        Check(gauge.ResetLabel.Opacity>0 && gauge.ResetLabel.Opacity<1 && gauge.Period.Opacity==0,
            "Missing reset label fade-in");
        foreach(double t in new[]{5.6,8.9}) {
            seek(t);
            Check(gauge.ResetLabel.Opacity==1 && gauge.Period.Opacity==0 && gauge.Details.Opacity==1 &&
                gauge.Amount.RenderTransform.Value==final && gauge.ResetTime.Text==time,"Unstable reset label");
        }
    }
    void TestWaveColor(Gauge gauge,Color fill) {
        const int side=60;
        var pixels=new byte[side*side*4];
        var crests=new HashSet<int>();
        for(int frame=0;frame<24;frame++) {
            SampleWaves(frame*WaveSeconds/24);
            var bmp=new RenderTargetBitmap(side,side,96,96,PixelFormats.Pbgra32);
            bmp.Render(gauge.Water);
            bmp.CopyPixels(pixels,side*4,0);
            // The surface must move, while every submerged interior sample stays unchanged.
            for(int y=0;y<side;y++) if(pixels[(y*side+30)*4+3]>127) {
                crests.Add(y);break;
            }
            for(int y=34;y<=42;y++) for(int x=16;x<=44;x++) {
                int i=(y*side+x)*4;
                Check(pixels[i]==fill.B && pixels[i+1]==fill.G && pixels[i+2]==fill.R && pixels[i+3]==255,
                    "Liquid color changed in "+gauge.Period.Text+" at frame "+frame+" pixel "+x+","+y);
            }
        }
        Check(crests.Count>=2,"Liquid stopped moving");
    }
    internal void CloudDemo(Snapshot data) {
        prefs=new Preferences{Size=162};sample=data;
        Render();
        var root=Find<Grid>("Root");
        System.Windows.Documents.TextElement.SetFontFamily(root,window.FontFamily);
        window.Content=null;
        var layout=Find<Grid>("Layout");
        int width=(int)layout.Width+24,height=(int)layout.Height+24;
        root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
        var gif=new GifBitmapEncoder();
        var bg=new DrawingVisual();
        using(var ctx=bg.RenderOpen()) ctx.DrawRectangle(Ink("#F5F2FC"),null,new Rect(0,0,width,height));
        cloudLoop.Begin(badge,true);
        cloudLoop.Pause(badge);
        Action<double> seek=t=>cloudLoop.SeekAlignedToLastTick(badge,TimeSpan.FromSeconds(t),TimeSeekOrigin.BeginTime);
        seek(4);TestWaveColor(weekly,WeeklyLilac);
        seek(14.4);TestWaveColor(fiveHour,StarMint);
        Console.WriteLine("Moving wave and exact fill colors across 24 frames per period passed.");
        TestReveal(weekly,0);
        TestReveal(fiveHour,10.4);
        TestReveal(weekly,30);
        seek(9.5);Check(weekly.Layer.Opacity==1 && eyes.Opacity==0 && fiveHour.Layer.Opacity==0,"Early switch");
        seek(9.8);Check(weekly.Layer.Opacity>0 && weekly.Layer.Opacity<1 && fiveHour.Layer.Opacity==0,"Weekly fade");
        seek(10.2);Check(fiveHour.Layer.Opacity>0 && fiveHour.Layer.Opacity<1 && weekly.Layer.Opacity==0,"Green fade");
        seek(15);Check(fiveHour.Layer.Opacity==1 && eyes.Opacity==0,"Missing five-hour slot");
        seek(19.8);Check(fiveHour.Layer.Opacity>0 && fiveHour.Layer.Opacity<1,"Missing five-hour fade");
        seek(20.2);Check(eyes.Opacity>0 && eyes.Opacity<1,"Missing gaze fade");
        seek(21.555);Check(lids.ScaleY<.15,"Eyes never blink");
        seek(22);Check(gaze.Y<-3,"Eyes did not look up");
        seek(23);Check(gaze.X<-4,"Eyes did not look left");
        seek(24);Check(gaze.Y>3,"Eyes did not look down");
        seek(25.8);Check(gaze.X<-4 && eyes.Opacity==1,"Second gaze sequence missing");
        seek(30.5);Check(weekly.Layer.Opacity==1 && eyes.Opacity==0,"Quota failed to return");
        seek(60);Check(weekly.Layer.Opacity==1 && eyes.Opacity==0,"Second cycle failed");
        Console.WriteLine("Centered values, label handoff after 1.6s, weekly, five-hour, gaze and repeat passed.");
        var origin=badge.TranslatePoint(new Point(),root);
        var region=new Int32Rect((int)(2*origin.X)-8,(int)(2*origin.Y)-8,(int)(2*badge.Width)+16,(int)(2*badge.Height)+16);
        for(int i=0;i<CloudCycle*25;i++) {
            double seconds=i/25.0;
            seek(seconds);
            SampleWaves(seconds>=25?seconds-CloudCycle+8*WaveSeconds:seconds);
            var bitmap=new RenderTargetBitmap(2*width,2*height,192,192,PixelFormats.Pbgra32);
            bitmap.Render(bg);bitmap.Render(root);
            if(i==0 || i==60 || i==100 || i==160 || i==360 || i==420 || i==550) {
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                string name=i==0?"center":i==60?"rise":i==100?"week":i==160?"reset-week":
                    i==360?"five":i==420?"reset-five":"eyes";
                using(var stream=File.Create("tests/cloud-"+name+".png")) png.Save(stream);
            }
            BitmapSource frame=bitmap;
            if(i>0) frame=new CroppedBitmap(bitmap,region);
            gif.Frames.Add(BitmapFrame.Create(frame));
        }
        WriteGif(gif,"tests/cloud.gif",region);
        // Keep every transition at the normal speed, shortening only the steady portions.
        var preview=new GifBitmapEncoder();
        for(int i=0;i<450;i++) {
            double t=i/25.0;
            double seconds=t<6.5?t:t<14?t+2.9:t<16.2?t+5.6:t+12;
            seek(seconds);
            SampleWaves(t);
            var frame=new RenderTargetBitmap(2*width,2*height,192,192,PixelFormats.Pbgra32);
            frame.Render(bg);frame.Render(root);
            preview.Frames.Add(BitmapFrame.Create(i==0?(BitmapSource)frame:new CroppedBitmap(frame,region)));
        }
        cloudLoop.Remove(badge);
        WriteGif(preview,"tests/cloud-preview.gif",region);
    }
    void SampleWaves(double seconds) {
        double t=(seconds%WaveSeconds)/WaveSeconds;
        foreach(var wave in new[]{weekly.NearWave,weekly.FarWave,fiveHour.NearWave,fiveHour.FarWave}) {
            var transform=(TranslateTransform)wave.Shape.RenderTransform;
            transform.X=wave.motion.From.Value*(1-t)+wave.motion.To.Value*t;
        }
    }
    void Demo() {
        var root=Find<Grid>("Root");
        System.Windows.Documents.TextElement.SetFontFamily(root,window.FontFamily);
        System.Windows.Documents.TextElement.SetForeground(root,window.Foreground);
        window.Content=null;
        var gif=new GifBitmapEncoder();
        var layout=Find<Grid>("Layout");
        int width=(int)layout.Width+24,height=(int)layout.Height+24;
        for(int i=0;i<65;i++) {
            int time=i*40-400;
            if(time==0) reactionClock.Restart();
            if(time>=0) Animate(time);
            SampleWaves(i/25.0);
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            var bg=new DrawingVisual();
            using(var ctx=bg.RenderOpen())
                ctx.DrawRectangle(Ink("#F7EFFF"),null,new Rect(0,0,width,height));
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(bg);bitmap.Render(root);
            var meta=new BitmapMetadata("gif");
            meta.SetQuery("/grctlext/Delay",(ushort)4);
            gif.Frames.Add(BitmapFrame.Create(bitmap,null,meta,null));
        }
        WriteGif(gif,"tests/reaction.gif");
    }
    static void WriteGif(GifBitmapEncoder gif,string path,Int32Rect? region=null,byte delay=4) {
        using(var stream=new MemoryStream()) {
            gif.Save(stream);
            byte[] output=stream.ToArray();
            int offset=13+((output[10]&128)==0?0:3*(2<<(output[10]&7)));
            // WIC omits delay blocks for indexed frames. Supply one per image.
            var missing=new List<int>();
            int controls=0;
            bool hasControl=false;
            int index=0;
            for(int pos=offset;pos<output.Length && output[pos]!=59;) {
                if(output[pos]==33) {
                    if(output[pos+1]==249) {
                        output[pos+4]=delay;output[pos+5]=0;controls++;hasControl=true;
                        if(region.HasValue) output[pos+3]=4;
                    }
                    pos+=2;
                } else {
                    Check(output[pos]==44,"Invalid GIF block");
                    // Keep the static portrait from frame zero, then update just the cloud.
                    if(region.HasValue && index++>0) {
                        var r=region.Value;
                        output[pos+1]=(byte)r.X;output[pos+2]=(byte)(r.X>>8);
                        output[pos+3]=(byte)r.Y;output[pos+4]=(byte)(r.Y>>8);
                    }
                    if(!hasControl) missing.Add(pos);
                    hasControl=false;
                    int flags=output[pos+9];
                    pos+=11+((flags&128)==0?0:3*(2<<(flags&7)));
                }
                while(output[pos]!=0) pos+=1+output[pos];
                pos++;
            }
            Check(controls+missing.Count==gif.Frames.Count,"Missing GIF timing controls");
            using(var file=File.Create(path)) {
                output[4]=(byte)'9';
                file.Write(output,0,offset);
                byte[] loop={33,255,11,78,69,84,83,67,65,80,69,50,46,48,3,1,0,0,0};
                file.Write(loop,0,loop.Length);
                byte[] timing={33,249,4,0,delay,0,0,0};
                foreach(int pos in missing) {
                    file.Write(output,offset,pos-offset);
                    file.Write(timing,0,timing.Length);
                    offset=pos;
                }
                file.Write(output,offset,output.Length-offset);
            }
        }
    }
 }
}
