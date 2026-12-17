using System;
using System.Windows;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Mist {
 partial class Companion {
    // Notifications run out of process, on the WPF thread that installed the hook.
    const uint ForegroundEvent=3, LocationEvent=0x800B, SkipOwnProcess=2;
    delegate void WindowEvent(IntPtr hook,uint code,IntPtr hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")]
    static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WindowEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder name,int capacity);
    delegate bool WindowVisitor(IntPtr hwnd,IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor,IntPtr state);

    static int WindowPid(IntPtr hwnd) {
        int pid;
        return GetWindowThreadProcessId(hwnd,out pid)==0 ? 0 : pid;
    }
    static IntPtr VisibleOwner(IntPtr hwnd) {
        const uint GW_OWNER=4;
        // Nested pickers can have a different process, and some frameworks add a hidden owner.
        IntPtr root=hwnd;
        for(int depth=0;depth<16;depth++) {
            hwnd=GetWindow(hwnd,GW_OWNER);
            if(hwnd==IntPtr.Zero) break;
            if(IsWindowVisible(hwnd)) root=hwnd;
        }
        return root;
    }
    static bool IsFrame(IntPtr hwnd) {
        const int ToolWindow=0x80,DialogFrame=1,NoActivate=0x08000000;
        if(!IsWindowVisible(hwnd) || (GetWindowLong(hwnd,-20)&(ToolWindow|DialogFrame|NoActivate))!=0) return false;
        var name=new System.Text.StringBuilder(128);
        if(GetClassName(hwnd,name,name.Capacity)==0 || name.ToString()=="#32770") return false;
        const int MinMaxBoxes=0x30000;
        return (GetWindowLong(hwnd,-16)&MinMaxBoxes)!=0 || name.ToString()=="Chrome_WidgetWin_1";
    }
    IntPtr PreviousOrMainFrame(int pid) {
        // A native picker can be unowned. Only reuse a frame from this Codex process.
        if(target!=IntPtr.Zero && WindowPid(target)==pid && IsFrame(target)) return target;
        IntPtr found=IntPtr.Zero;
        EnumWindows(delegate(IntPtr h,IntPtr state) {
            if(WindowPid(h)!=pid || !IsFrame(h) || IsIconic(h) || VisibleOwner(h)!=h) return true;
            found=h;
            return false;
        },IntPtr.Zero);
        return found;
    }
    int targetPid;
    DateTime nextDiscovery;
    bool UseFrame(IntPtr frame,int pid) {
        if(frame==IntPtr.Zero || !ReadHostBounds(frame)) return false;
        target=frame;
        targetPid=pid;
        return true;
    }
    bool SelectHost(IntPtr foreground) {
        // Foreground selects between Codex windows. Other applications never
        // replace the anchor or detach its native movement notification.
        if(foreground!=IntPtr.Zero && WindowPid(foreground)!=own) {
            IntPtr root=VisibleOwner(foreground);
            int pid=WindowPid(root);
            if(IsCodexProcess(pid) && UseFrame(IsFrame(root)?root:PreviousOrMainFrame(pid),pid))
                return true;
        }
        if(target!=IntPtr.Zero && WindowPid(target)==targetPid && IsFrame(target) && ReadHostBounds()) return true;
        // The widget may have been launched while Codex was already in the background.
        if(DateTime.UtcNow<nextDiscovery) return false;
        nextDiscovery=DateTime.UtcNow.AddSeconds(1);
        bool found=false;
        EnumWindows(delegate(IntPtr h,IntPtr state) {
            if(!IsFrame(h) || IsIconic(h) || VisibleOwner(h)!=h) return true;
            var name=new System.Text.StringBuilder(128);
            GetClassName(h,name,name.Capacity);
            if(name.ToString()!="Chrome_WidgetWin_1") return true;
            int pid=WindowPid(h);
            found=IsCodexProcess(pid) && UseFrame(h,pid);
            return !found;
        },IntPtr.Zero);
        return found;
    }

    IntPtr widgetHandle, focusHook, locationHook, watched;
    WindowEvent onWindowEvent;
    bool movingQueued, focusQueued, shuttingDown;

    readonly DispatcherTimer fallback=new DispatcherTimer(DispatcherPriority.Render) {
        Interval=TimeSpan.FromMilliseconds(16)
    };
    void StartFollowing(IntPtr handle) {
        widgetHandle=handle;
        onWindowEvent=HandleEvent;
        focusHook=SetWinEventHook(ForegroundEvent,ForegroundEvent,IntPtr.Zero,onWindowEvent,0,0,SkipOwnProcess);
        fallback.Tick+=delegate { TrackMove(); };
    }
    void Watch(IntPtr host) {
        if(host==watched) return;
        fallback.Stop();
        if(locationHook!=IntPtr.Zero) UnhookWinEvent(locationHook);
        locationHook=IntPtr.Zero;
        watched=host;
        if(host==IntPtr.Zero) return;
        int pid;
        uint thread=GetWindowThreadProcessId(host,out pid);
        if(thread!=0 && pid!=0)
            locationHook=SetWinEventHook(LocationEvent,LocationEvent,IntPtr.Zero,onWindowEvent,(uint)pid,thread,SkipOwnProcess);
        if(locationHook==IntPtr.Zero) fallback.Start();
    }
    void StopFollowing() {
        shuttingDown=true;
        Watch(IntPtr.Zero);
        if(focusHook!=IntPtr.Zero) UnhookWinEvent(focusHook);
        focusHook=IntPtr.Zero;
    }
    void HandleEvent(IntPtr hook,uint code,IntPtr hwnd,int obj,int child,uint thread,uint time) {
        if(shuttingDown || !prefs.Follow || paused) return;
        if(code==ForegroundEvent) {
            if(focusQueued) return;
            focusQueued=true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate {
                focusQueued=false;
                if(!shuttingDown) Tick();
            }));
        } else if(hwnd==watched && obj==0 && child==0 && !movingQueued) {
            // Coalesce bursts and sample the latest rect, never replay old coordinates.
            movingQueued=true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(delegate {
                movingQueued=false;
                TrackMove();
            }));
        }
    }
    void TrackMove() {
        if(shuttingDown || !prefs.Follow || paused || holding || !AttachedTo(watched)) return;
        if(!ReadHostBounds()) HideSurface();
        else Position(false);
    }
    void MoveWidget(double left,double top) {
        // One native move in screen pixels prevents diagonal tearing and fractional-DPI drift.
        if(widgetHandle!=IntPtr.Zero && window.IsVisible) {
            int x=(int)Math.Round(left*dpi),y=(int)Math.Round(top*dpi);
            Box current;
            if(GetWindowRect(widgetHandle,out current) && current.Left==x && current.Top==y) return;
            const uint NoSize=1,NoZOrder=4,NoActivate=16,NoOwnerZOrder=0x200;
            if(SetWindowPos(widgetHandle,IntPtr.Zero,x,y,0,0,NoSize|NoZOrder|NoActivate|NoOwnerZOrder)) return;
        }
        if(window.Left!=left) window.Left=left;
        if(window.Top!=top) window.Top=top;
    }
 }
}
