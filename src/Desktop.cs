using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Text;
using System.IO;
using Forms=System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("雾羽 · Codex 额度")]
[assembly: System.Reflection.AssemblyVersion("1.20.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Mist {
 partial class Companion {
    [StructLayout(LayoutKind.Sequential)]
    struct Box { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box box);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Box box);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out System.Drawing.Point p);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);

    Rect area=SystemParameters.WorkArea;
    double dpi=1;
    bool holding,dragging,paused;
    Point start,origin;
    IntPtr target;
    int own=Process.GetCurrentProcess().Id, cachedPid;
    bool isHost;
    Forms.NotifyIcon tray;
    ContextMenu menu;
    readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
    readonly EventWaitHandle restore=new EventWaitHandle(false, EventResetMode.AutoReset,@"Local\MistQuota.Show");
    readonly EventWaitHandle stop=new EventWaitHandle(false, EventResetMode.AutoReset,@"Local\MistQuota.Quit");

    bool CanDisplay() {
        if (!prefs.Follow) {
            area=SystemParameters.WorkArea;
            return true;
        }
        return SelectHost(GetForegroundWindow());
    }
    bool IsCodexProcess(int pid) {
        if(pid<=0) return false;
        if(cachedPid!=pid) {
            isHost=false;
            cachedPid=pid;
            try {
                using(var process=Process.GetProcessById(pid)) {
                    string name=process.ProcessName.ToLowerInvariant();
                    if(name=="chatgpt" || name=="codex") {
                        string path=process.MainModule.FileName.ToLowerInvariant();
                        isHost=path.Contains(@"\openai.codex_") || path.Contains(@"\openai\codex\") || name=="codex";
                    }
                }
            } catch {}
        }
        return isHost;
    }
    bool ReadHostBounds() { return ReadHostBounds(target); }
    bool ReadHostBounds(IntPtr frame) {
        Box b;
        if(frame==IntPtr.Zero || !IsWindowVisible(frame) || IsIconic(frame) || !GetClientRect(frame,out b)
            || b.Right-b.Left<260*dpi || b.Bottom-b.Top<180*dpi) return false;
        var origin=new System.Drawing.Point();
        if(!ClientToScreen(frame,ref origin)) return false;
        area=new Rect(origin.X/dpi,origin.Y/dpi,b.Right/dpi,b.Bottom/dpi);
        return true;
    }
    Rect FitLayout() {
        var bounds=Find<Grid>("Layout");
        double scale=Math.Min(1,Math.Min((area.Width-16)/bounds.Width,(area.Height-16)/bounds.Height));
        if(bounds.LayoutTransform.Value.M11!=scale) bounds.LayoutTransform=new ScaleTransform(scale,scale);
        // Keep the saved portrait anchor when the countdown appears.
        double size=prefs.Size;
        double x=area.Left+12+size/2+prefs.X*Math.Max(0,area.Width-size-24);
        double y=area.Top+size+42+prefs.Y*Math.Max(0,area.Height-size-42);
        double right=x+scale*size/2;
        double bottom=y-12+scale*(bounds.Height-topInset-size-5)/2;
        double w=scale*bounds.Width,h=scale*bounds.Height;
        right=Math.Max(area.Left+w+8,Math.Min(area.Right-8,right));
        bottom=Math.Max(area.Top+h+8,Math.Min(area.Bottom-8,bottom));
        return new Rect(right-w,bottom-h,w,h);
    }
    void Position(bool layout=true) {
        var rect=FitLayout();
        MoveWidget(rect.Right+12-window.Width,rect.Bottom+12-window.Height);
        if(layout) visualRoot.UpdateLayout();
    }
    Point CursorPoint() {
        System.Drawing.Point p; GetCursorPos(out p);
        return new Point(p.X/dpi,p.Y/dpi);
    }
    void AttachInput() {
        var surface=Find<Grid>("Layout");
        Visual pressed=null;
        surface.MouseLeftButtonDown+=(o,e)=>{
            // Capture routes button-up to Layout, so remember the original hit.
            pressed=e.OriginalSource as Visual;
            start=CursorPoint();dragging=false;
            // Drag from the displayed position even when clamped to a window edge.
            var rect=FitLayout();
            double scale=Find<Grid>("Layout").LayoutTransform.Value.M11;
            double centerX=rect.Right-prefs.Size*scale/2;
            origin=new Point((centerX-area.Left-12-prefs.Size/2)/Math.Max(1,area.Width-prefs.Size-24),
                (rect.Top+(rect.Height+topInset*scale)/2-area.Top-prefs.Size/2-27.5)/Math.Max(1,area.Height-prefs.Size-42));
            holding=surface.CaptureMouse(); e.Handled=true;
        };
        surface.MouseMove+=(o,e)=>{
            if(!holding) return;
            Vector d=CursorPoint()-start;
            if(!dragging && d.Length<4) return;
            dragging=true;
            double m=Math.Max(prefs.Size+24,Find<Grid>("Pet").ActualWidth+12);
            prefs.X=Math.Min(1,Math.Max(0,origin.X+d.X/Math.Max(1,area.Width-m)));
            prefs.Y=Math.Min(1,Math.Max(0,origin.Y+d.Y/Math.Max(1,area.Height-prefs.Size-42)));
            Position();
        };
        surface.LostMouseCapture+=delegate { holding=false; };
        surface.MouseLeftButtonUp+=(o,e)=>{
            if(!holding) return;
            surface.ReleaseMouseCapture();
            if(dragging) { ResetClicks();prefs.Save(); }
            else ClickSurface(pressed);
        };
        surface.MouseWheel+=(o,e)=>{ ResetClicks();Resize(prefs.Size+Math.Sign(e.Delta)*10);e.Handled=true; };
        using(var markup=Resource("PetMenu.xaml")) menu=(ContextMenu)XamlReader.Load(markup);
        visualRoot.ContextMenu=menu;
        visualRoot.ContextMenuOpening+=delegate { UpdateMenuStatus(); };
        menu.Opened+=delegate { ResetClicks(); };
        ((MenuItem)menu.FindName("RefreshQuota")).Click+=delegate { Fetch(); };
        ((MenuItem)menu.FindName("ChangeLook")).Click+=delegate { SwitchLook(); };
        ((MenuItem)menu.FindName("CheckUpdate")).Click+=delegate {
            if(updates.Available!=null) OpenRelease();
            else CheckUpdates(true);
        };
        ((MenuItem)menu.FindName("HidePet")).Click+=delegate { paused=true;HideSurface(); };
        ((MenuItem)menu.FindName("ExitPet")).Click+=delegate { window.Close(); };
    }
    void ClickSurface(Visual pressed) {
        var pet=Find<Grid>("Pet");
        if(pressed!=null && (pressed==pet || pet.IsAncestorOf(pressed))) {
            PortraitClick(lookClock.ElapsedMilliseconds,lookRandom.Next(100));
            return;
        }
        ResetClicks();
        if(HandleNoticeClick(pressed)) return;
        if(pressed!=null && (pressed==badge || badge.IsAncestorOf(pressed))) {
            RevealQuota();
            if(!UsableQuota || (sample.Week==null && sample.FiveHour==null)) Fetch();
        }
    }
    void UpdateMenuStatus() {
        var refresh=(MenuItem)menu.FindName("RefreshQuota");
        string status=warning==null?null:QuotaStatus();
        refresh.Tag=status;
        System.Windows.Automation.AutomationProperties.SetHelpText(refresh,status??"");
        UpdateReleaseMenu();
    }
    void Resize(double size) {
        prefs.Size=Math.Max(90,Math.Min(230,size));prefs.Save();Render();Position();
    }
    void ShowPet() {
        paused=false;
        Tick();
    }
    Forms.ContextMenuStrip TrayMenu() {
        var list=new Forms.ContextMenuStrip();
        list.Items.Add("显示雾羽",null,delegate{ShowPet();});
        var standalone=new Forms.ToolStripMenuItem("独立显示在桌面") {
            CheckOnClick=true,Checked=!prefs.Follow
        };
        standalone.Click+=delegate {
            prefs.Follow=!standalone.Checked;
            prefs.Save();
            ShowPet();
        };
        list.Items.Add(standalone);
        var wake=new Forms.ToolStripMenuItem("随 Codex 自动唤醒");
        list.Opening+=delegate {
            try {
                wake.Checked=AutoWake.Configure("status");
                wake.ToolTipText="";
            } catch(Exception ex) {
                wake.Checked=false;
                wake.ToolTipText=ex.Message;
            }
        };
        wake.Click+=delegate {
            try { wake.Checked=AutoWake.Configure(wake.Checked?"off":"on"); }
            catch(Exception ex) {
                Forms.MessageBox.Show("无法更改自动唤醒设置。\n"+ex.Message,"雾羽",
                    Forms.MessageBoxButtons.OK,Forms.MessageBoxIcon.Warning);
            }
        };
        list.Items.Add(wake);
        list.Items.Add("退出雾羽",null,delegate{window.Close();});
        return list;
    }
    void Tray() {
        tray=new Forms.NotifyIcon{Text="雾羽 · Codex 额度"};
        using(var image=new System.Drawing.Bitmap(Resource("mist.png")))
        using(var small=new System.Drawing.Bitmap(image,32,32)) {
            IntPtr h=small.GetHicon();
            tray.Icon=(System.Drawing.Icon)System.Drawing.Icon.FromHandle(h).Clone();
            DestroyIcon(h);
        }
        tray.ContextMenuStrip=TrayMenu();
        tray.DoubleClick+=delegate{ShowPet();};
        tray.Visible=true;
    }
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    void Tick() {
        if(shuttingDown) return;
        if(stop.WaitOne(0)) {window.Close();return;}
        CheckResetNews();
        UpdateLook(lookClock.ElapsedMilliseconds);
        if(DateTime.Now>=nextExpiry) Render();
        else if(badge.IsVisible) {
            var now=DateTime.UtcNow;
            weekly.UpdateCountdown(now);
            fiveHour.UpdateCountdown(now);
        }
        if(restore.WaitOne(0)) paused=false;
        if(holding || menu.IsOpen) return;
        if(paused || !CanDisplay()) {
            Watch(IntPtr.Zero);
            if(!busy && (DateTime.Now-lastAttempt).TotalSeconds>60) reader.Dispose();
            HideSurface();
            return;
        }
        IntPtr host=prefs.Follow?target:IntPtr.Zero;
        Watch(host);
        if(!ShowSurface(host)) return;
        if(DateTime.Now>=nextCheck || DateTime.Now<lastAttempt) Fetch();
        CheckUpdates(false);
        Position();
    }
    public void Run() {
        UpdateLook(0);
        lookClock.Start();
        var handle=new WindowInteropHelper(window).EnsureHandle();
        // WS_EX_NOACTIVATE and WS_EX_TOOLWINDOW keep keyboard focus in the editor.
        SetWindowLong(handle,-20,GetWindowLong(handle,-20)|0x08000080);
        dpi=HwndSource.FromHwnd(handle).CompositionTarget.TransformToDevice.M11;
        StartFollowing(handle);
        AttachInput();Tray();
        timer.Tick+=delegate {Tick();};
        window.Closed+=delegate{
            StopFollowing();reader.Dispose();
            FinishChange();CancelReaction();
            timer.Stop();tray.Visible=false;tray.Icon.Dispose();tray.Dispose();
            restore.Dispose();stop.Dispose();Application.Current.Shutdown();
        };
        timer.Start();
        // The first asynchronous checks must resume on the WPF dispatcher.
        window.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(Tick));
        Application.Current.Run();
    }
 }
 class Program {
    [STAThread]
    public static int Main(string[] args) {
        if(args.Length==1 && args[0]=="--check-update") {
            try {
                var latest=Releases.Latest(Releases.Current);
                Print("当前 v"+Releases.Current+"，最新正式版 v"+latest+
                    (latest>Releases.Current?" "+Releases.Page(latest):""));
                return 0;
            } catch(Exception) {Print("无法确认雾羽最新版本，请稍后重试。");return 1;}
        }
        if(args.Length==2 && args[0]=="--auto-wake") {
            try {Print(AutoWake.Configure(args[1])?"enabled":"disabled");return 0;}
            catch(Exception ex) {Print(ex.Message);return 1;}
        }
        if(args.Length==2 && args[0]=="--codex-start") {
            if(!AutoWake.ShouldWake(args[1],AutoWake.HasLocalWindow)) return 0;
            args=new string[0];
        }
        if(args.Length>0 && args[0]=="--reset-news") {
            try {Print(ResetNews.Local.Command(args));return 0;}
            catch(Exception ex) {Print(Data.Message(ex));return 1;}
        }
        if(args.Length>0 && !(args.Length==1 && (args[0]=="--quit" || args[0]=="--query"))) {
            Print("MistQuota.exe [--query | --quit | --reset-news | --auto-wake on|off|status | --check-update]");
            return 2;
        }
        if (args.Length>0 && args[0]=="--query") {
            try {
                Snapshot snapshot=Data.Quota().GetAwaiter().GetResult();
                Print(snapshot.Summary()); return 0;
            } catch(Exception e) {Print(Data.Message(e));return 1;}
        }
        if (args.Length>0 && args[0]=="--quit") {Signal("Quit");return 0;}
        bool first;
        using(var guard=new Mutex(true,@"Local\MistQuota.Widget",out first)) {
            if(!first) {Signal("Show");return 0;}
            new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            new Companion().Run();
            GC.KeepAlive(guard);
        }
        return 0;
    }
    static void Signal(string name) {
        EventWaitHandle ev;
        if(EventWaitHandle.TryOpenExisting(@"Local\MistQuota."+name,out ev)) using(ev) ev.Set();
    }
    static void Print(string message) {
        using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false))) output.WriteLine(message);
    }
 }
}
