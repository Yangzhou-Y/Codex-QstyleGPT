using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.IO;
using System.Threading.Tasks;

namespace Mist {
 partial class Companion {
    Preferences prefs = Preferences.Read();
    Window window;
    Grid visualRoot;
    Snapshot sample;
    bool busy;
    int networkFailures;
    string warning;
    DateTime nextExpiry=DateTime.MaxValue;
    DateTime lastAttempt = DateTime.MinValue, nextCheck = DateTime.MinValue;
    static Brush Ink(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
    T Find<T>(string name) where T:class { return window.FindName(name) as T; }
    static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
    public Companion() {
        using(var markup=Resource("Widget.xaml")) window=(Window)XamlReader.Load(markup);
        visualRoot=Find<Grid>("Root");
        System.Windows.Documents.TextElement.SetFontFamily(visualRoot,window.FontFamily);
        System.Windows.Documents.TextElement.SetForeground(visualRoot,window.Foreground);
        TextOptions.SetTextFormattingMode(visualRoot,TextFormattingMode.Display);
        visualRoot.UseLayoutRounding=true;
        PrepareArt();
        PrepareCloud();
        Render();
    }
    bool UsableQuota {
        get {
            return sample!=null && sample.Recent && (warning==null || networkFailures>0);
        }
    }
    string QuotaStatus() {
        return UsableQuota && (sample.Week!=null || sample.FiveHour!=null) ?
            "上次更新 "+sample.Time.ToString("HH:mm:ss") : warning;
    }
    double topInset;
    void Render() {
        var layout=Find<Grid>("Layout");
        var pet=Find<Grid>("Pet");
        var notice=Find<Viewbox>("NoticeCloud");
        double size=prefs.Size;
        pet.Width=pet.Height=size;
        badge.Width=badge.Height=Math.Max(43,Math.Min(64,Math.Round(size*.37)));
        double right=Math.Ceiling(size*.85);
        double above=Math.Max(badge.Height+size*.11,size*.24+badge.Height/2);
        double baseHeight=Math.Max(size+5,2*Math.Ceiling(above));
        layout.Width=Math.Max(size,right+badge.Width);
        topInset=0;
        if(notice.Visibility==Visibility.Visible) {
            notice.Width=Math.Max(resetActive?126:152,Math.Min(184,Math.Round(size*.98)));
            notice.Height=Math.Ceiling(notice.Width*86/184);
            double inset=Math.Max(0,Math.Round((size-notice.Width)/2));
            notice.Margin=new Thickness(0,0,inset,0);
            layout.Width=Math.Max(layout.Width,notice.Width+inset);
            topInset=notice.Height+4;
        }
        layout.Height=baseHeight+topInset;
        pet.Margin=new Thickness(0,topInset+3,0,2);
        badge.Margin=new Thickness(0,topInset+Math.Round(baseHeight/2-above),right,0);

        var current=UsableQuota?sample:null;
        var week=current==null?null:current.Week;
        var five=current==null?null:current.FiveHour;
        UpdateCloud(week,five);
        if(menu!=null && menu.IsOpen) UpdateMenuStatus();
        // Expire an individual period even while a network request is pending.
        nextExpiry=current==null?DateTime.MaxValue:current.Time.AddHours(1);
        if(week!=null && week.Reset<nextExpiry) nextExpiry=week.Reset.Value;
        if(five!=null && five.Reset<nextExpiry) nextExpiry=five.Reset.Value;
    }
    readonly Data.QuotaReader reader=new Data.QuotaReader();
    void QuotaFailure(Exception ex) {
        warning=Data.Message(ex);
        var failure=ex as QueryError;
        networkFailures=failure!=null && failure.Temporary ? Math.Min(4,networkFailures+1) : 0;
        if(!UsableQuota || (sample.Week==null && sample.FiveHour==null))
            sample=null;
    }
    async void Fetch() {
        if(busy || (DateTime.Now>=lastAttempt && (DateTime.Now-lastAttempt).TotalSeconds<3)) return;
        busy=true;
        lastAttempt=DateTime.Now;
        if(sample==null || sample.Expired || warning!=null) Render();
        try {
            sample=await Task.Run(()=>reader.Read());
            warning=null;networkFailures=0;
        } catch(Exception ex) {
            QuotaFailure(ex);
        }
        busy=false;
        if(shuttingDown) return;
        int retry=networkFailures==1?5:networkFailures==2?15:networkFailures==3?30:60;
        nextCheck=warning==null?lastAttempt.AddSeconds(15):DateTime.Now.AddSeconds(retry);
        if(sample!=null) foreach(var w in sample.Windows)
            if(w.Reset.HasValue && !w.Expired && w.Reset.Value<nextCheck) nextCheck=w.Reset.Value;
        Render();Position();
    }
    public void Preview(string path,Snapshot data,Preferences settings=null) {
        prefs=settings??new Preferences();sample=data;
        Render();
        var stack=Find<Grid>("Layout");
        var root=Find<Grid>("Root");
        System.Windows.Documents.TextElement.SetFontFamily(root,window.FontFamily);System.Windows.Documents.TextElement.SetForeground(root,window.Foreground);
        window.Content=null;
        double width=stack.Width+24,height=stack.Height+24;
        root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
        var png=new RenderTargetBitmap((int)width*2,(int)height*2,192,192,PixelFormats.Pbgra32);
        png.Render(root);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(png));
        using(var stream=File.Create(path)) encoder.Save(stream);
    }
 }
}
