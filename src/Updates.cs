using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Mist {
    static class Releases {
        const string Root="https://github.com/Yangzhou-Y/Codex-QstyleGPT/releases/";
        const string TagPrefix=Root+"tag/v";
        internal static readonly Version Current=new Version(
            Assembly.GetExecutingAssembly().GetName().Version.ToString(3));

        internal static string Page(Version version) {return TagPrefix+version.ToString(3);}

        internal static Version ReadTag(string location) {
            Version version;
            if(location==null || location.Length>TagPrefix.Length+17 ||
                !location.StartsWith(TagPrefix,StringComparison.Ordinal) ||
                !Version.TryParse(location.Substring(TagPrefix.Length),out version) ||
                version.Build<0 || version.Revision>=0 || Page(version)!=location)
                throw new InvalidDataException("未识别到雾羽正式版");
            return version;
        }

        // Desktop launchers can omit the user's proxy variables. Apply the
        // settings to this GitHub request only, without changing the process.
        internal static IWebProxy GitHubProxy(string proxy,string bypass) {
            foreach(var entry in (bypass??"").Split(',')) {
                string host=entry.Trim().ToLowerInvariant();
                if(host=="*") return null;
                if(host.EndsWith(":443")) host=host.Substring(0,host.Length-4);
                host=host.TrimStart('*','.');
                if(host=="github.com" || "github.com".EndsWith("."+host,StringComparison.Ordinal))
                    return null;
            }
            Uri uri;
            if(Uri.TryCreate(proxy,UriKind.Absolute,out uri) && uri.Scheme=="http" && uri.Host!="")
                return new WebProxy(uri);
            return WebRequest.DefaultWebProxy;
        }
        // Check only response headers. Never follow a redirect, fetch an archive,
        // or hand an untrusted URL to the browser.
        static HttpWebResponse Head(string url) {
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.Method="HEAD";
            request.AllowAutoRedirect=false;
            request.Timeout=request.ReadWriteTimeout=8000;
            request.UserAgent="MistQuota/"+Current;
            var env=Data.ProxySettings();
            request.Proxy=GitHubProxy(string.IsNullOrWhiteSpace(env["HTTPS_PROXY"])?env["ALL_PROXY"]:env["HTTPS_PROXY"],
                env["NO_PROXY"]);
            return (HttpWebResponse)request.GetResponse();
        }
        internal static bool HasPackage(int status,string location,string contentType) {
            if(status==200) return contentType=="application/zip" || contentType=="application/octet-stream";
            Uri uri;
            return (status==302 || status==307) && Uri.TryCreate(location,UriKind.Absolute,out uri)
                && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo==""
                && (uri.IdnHost=="release-assets.githubusercontent.com" || uri.IdnHost=="objects.githubusercontent.com");
        }
        internal static Version Latest(Version installed) {
            Version latest;
            using(var response=Head(Root+"latest")) {
                if(response.StatusCode!=HttpStatusCode.Found && response.StatusCode!=HttpStatusCode.TemporaryRedirect)
                    throw new InvalidDataException();
                latest=ReadTag(response.Headers[HttpResponseHeader.Location]);
            }
            if(latest>installed) {
                using(var response=Head(Root+"download/v"+latest+"/MistQuota-"+latest+"-win-x64.zip"))
                    if(!HasPackage((int)response.StatusCode,response.Headers[HttpResponseHeader.Location],
                        response.ContentType)) throw new InvalidDataException();
            }
            return latest;
        }
    }

    // Acknowledgement is per release, independent of the quota and reset clock.
    sealed class UpdateState {
        readonly string file;
        readonly Version installed;
        string acknowledged;
        DateTime next,started;
        bool interactive;
        internal Version Available {get; private set;}
        internal bool Checking {get; private set;}
        internal string Status {get; private set;}
        internal bool Notify { get {return Available!=null && Available.ToString()!=acknowledged;} }

        internal UpdateState(string folder,Version installed) {
            this.installed=installed;
            file=Path.Combine(folder,"seen-release.txt");
            try {if(File.Exists(file)) acknowledged=File.ReadAllText(file).Trim();}
            catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        internal bool Begin(DateTime now,bool manual) {
            if(Checking) {
                if(manual) {interactive=true;Status="正在检查…";}
                return false;
            }
            if(!manual && now>=started && now<next) return false;
            Checking=true;
            interactive=manual;
            started=now;
            Status=manual?"正在检查…":null;
            return true;
        }
        internal void Complete(DateTime now,Version latest) {
            Checking=false;
            next=now.AddHours(latest==null?1:12);
            Status=null;
            if(latest==null) {
                if(interactive) Status="检查失败，点击重试";
                return;
            }
            Available=latest>installed?latest:null;
            if(interactive && Available==null) Status="已是最新 · v"+installed;
        }
        internal void Acknowledge() {
            if(Available==null) return;
            acknowledged=Available.ToString();
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file,acknowledged);
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }

    partial class Companion {
        UpdateState updates=new UpdateState(Preferences.Folder,Releases.Current);
        bool resetActive;

        void CheckUpdates(bool manual) {
            if(!updates.Begin(DateTime.UtcNow,manual)) {
                if(manual) UpdateReleaseMenu();
                return;
            }
            UpdateReleaseMenu();
            FetchRelease();
        }
        async void FetchRelease() {
            Version latest=null;
            try {latest=await Task.Run(()=>Releases.Latest(Releases.Current));}
            catch(Exception ex) {Trace.WriteLine(ex.GetType().Name);}
            if(shuttingDown) return;
            updates.Complete(DateTime.UtcNow,latest);
            UpdateReleaseMenu();
            RefreshNotice();
        }
        void UpdateReleaseMenu() {
            if(menu==null) return;
            var item=(MenuItem)menu.FindName("CheckUpdate");
            item.Header=updates.Available==null?"检查更新":"查看更新";
            item.Tag=updates.Available==null?updates.Status:"v"+updates.Available+" · GitHub";
            item.StaysOpenOnClick=updates.Available==null;
            System.Windows.Automation.AutomationProperties.SetHelpText(item,(string)item.Tag??"");
        }
        void OpenRelease() {
            if(updates.Available==null) return;
            try {
                Process.Start(new ProcessStartInfo(Releases.Page(updates.Available)){UseShellExecute=true});
                DismissUpdate();
            } catch(System.ComponentModel.Win32Exception) {
                Find<TextBlock>("UpdateAction").Text="重试打开";
            }
        }
        void DismissUpdate() {
            updates.Acknowledge();
            RefreshNotice();
        }
        bool HandleNoticeClick(Visual pressed) {
            if(pressed==null || resetActive || !updates.Notify) return false;
            var notice=Find<Viewbox>("NoticeCloud");
            if(pressed!=notice && !notice.IsAncestorOf(pressed)) return false;
            var close=Find<Grid>("DismissUpdate");
            if(pressed==close || close.IsAncestorOf(pressed)) DismissUpdate();
            else OpenRelease();
            return true;
        }
        void RefreshNotice() {
            var cloud=Find<Viewbox>("NoticeCloud");
            bool update=!resetActive && updates.Notify;
            var content=Find<Grid>("UpdateContent");
            bool entering=update && content.Visibility!=Visibility.Visible;
            cloud.Visibility=resetActive || update?Visibility.Visible:Visibility.Collapsed;
            cloud.IsHitTestVisible=update;
            Find<Grid>("ResetContent").Visibility=resetActive?Visibility.Visible:Visibility.Collapsed;
            content.Visibility=update?Visibility.Visible:Visibility.Collapsed;
            string title=update?"新版本 v"+updates.Available:"官方全局重置倒计时";
            System.Windows.Automation.AutomationProperties.SetName(cloud,title);
            if(update) {
                Find<TextBlock>("UpdateVersion").Text="v"+updates.Available;
                Find<TextBlock>("UpdateAction").Text="查看更新";
            }
            if(entering) cloud.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(360)){FillBehavior=FillBehavior.Stop});
            else if(!update) cloud.BeginAnimation(UIElement.OpacityProperty,null);
            Render();
        }
    }
}
