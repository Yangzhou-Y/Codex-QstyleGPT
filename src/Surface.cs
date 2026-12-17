using System;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace Mist {
 partial class Companion {
    const uint OwnerWindow=4, PreviousWindow=3;
    const int ExTopmost=8;
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref System.Drawing.Point point);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);

    // Chromium can paint above a layered WS_CHILD even while it receives input.
    // Use a non-activating owned surface, directly above the editor in z-order.
    bool AttachedTo(IntPtr host) {
        return host!=IntPtr.Zero && window.IsVisible && GetWindow(widgetHandle,OwnerWindow)==host;
    }
    void HideSurface() {
        if(window.IsVisible) window.Hide();
        if(IsWindow(widgetHandle) && GetWindow(widgetHandle,OwnerWindow)==target && target!=IntPtr.Zero)
            new WindowInteropHelper(window).Owner=IntPtr.Zero;
    }
    bool ShowSurface(IntPtr host) {
        bool standalone=host==IntPtr.Zero;
        if(!standalone && AttachedTo(host)) {
            AlignLayer(host);
            return true;
        }
        if(standalone && window.IsVisible && window.Topmost) return true;
        if(!standalone && !IsWindow(host)) return false;
        if(window.IsVisible) window.Hide();
        try {
            var helper=new WindowInteropHelper(window);
            if(!standalone) window.Topmost=false;
            helper.Owner=host;
            if(standalone) window.Topmost=true;
            Render();Position();
            window.Show();
            if(!standalone) {
                if(!AttachedTo(host)) { HideSurface();return false; }
                AlignLayer(host);
            }
        } catch(System.ComponentModel.Win32Exception) {
            HideSurface();
            return false;
        }
        return true;
    }
    void AlignLayer(IntPtr host) {
        const uint NoSize=1,NoMove=2,NoActivate=16,NoOwnerZOrder=0x200;
        const uint flags=NoSize|NoMove|NoActivate|NoOwnerZOrder;
        if((GetWindowLong(widgetHandle,-20)&ExTopmost)!=0 && (GetWindowLong(host,-20)&ExTopmost)==0)
            SetWindowPos(widgetHandle,new IntPtr(-2),0,0,0,0,flags);
        IntPtr above=GetWindow(host,PreviousWindow);
        if(above==widgetHandle) return;
        // Inserting after a topmost window can promote the overlay. HWND_TOP
        // instead positions it at the top of its own, ordinary window band.
        if(above!=IntPtr.Zero && (GetWindowLong(above,-20)&ExTopmost)!=0)
            above=IntPtr.Zero;
        SetWindowPos(widgetHandle,above,0,0,0,0,flags);
    }
 }
}
