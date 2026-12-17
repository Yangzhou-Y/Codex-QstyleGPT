using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Mist {
    // The scheduled web check verifies the announcement text. Only structured
    // fields cross into the widget. Never run commands or open links from a post.
    class ResetNotice {
        public string Scope {get;set;}
        public string Source {get;set;}
        public long At {get;set;}

        internal static bool Official(string link) {
            Uri uri;
            if(string.IsNullOrWhiteSpace(link) || link.Length>1024 ||
                !Uri.TryCreate(link,UriKind.Absolute,out uri) || uri.Scheme!="https" ||
                !uri.IsDefaultPort || uri.UserInfo!="" || uri.Query!="" || uri.AbsolutePath=="/") return false;
            switch(uri.IdnHost.ToLowerInvariant()) {
                case "openai.com": case "www.openai.com": case "help.openai.com":
                case "developers.openai.com": case "status.openai.com": return true;
                case "learn.chatgpt.com":return uri.AbsolutePath.StartsWith("/docs/",StringComparison.Ordinal);
                case "x.com": case "twitter.com":
                    return Regex.IsMatch(uri.AbsolutePath,@"^/(OpenAI|OpenAIDevs|ChatGPT)/status/[0-9]+/?$",
                        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
                default:return false;
            }
        }
        internal bool Valid(long now) {
            return At>now && At<253402214400L && Official(Source) &&
                (Scope=="codex" || Scope=="chatgpt" || Scope=="both" || Scope=="cancel");
        }
        internal static ResetNotice Parse(string scope,string when,string link,long now) {
            DateTimeOffset stamp;
            if(!Regex.IsMatch(when,@"^\d{4}-\d\d-\d\dT\d\d:\d\d(:\d\d)?(Z|[+-]\d\d:\d\d)$") ||
               !DateTimeOffset.TryParse(when,CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp))
                throw new QueryError("请输入带时区的 ISO 8601 时间");
            var item=new ResetNotice{Scope=scope,At=stamp.ToUnixTimeSeconds(),Source=link};
            if(!item.Valid(now)) throw new QueryError("请核对公告来源、适用范围和未来重置时间");
            return item;
        }
        internal string Summary() {
            string time=DateTimeOffset.FromUnixTimeSeconds(At).ToOffset(TimeSpan.FromHours(8))
                .ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);
            if(Scope=="cancel") return "北京时间 "+time+" 的原重置安排已撤销。";
            var target=Scope=="both"?"ChatGPT 和 Codex":Scope=="codex"?"Codex":"ChatGPT";
            return target+" 预计于北京时间 "+time+" 统一重置额度。适用范围请见官方公告。";
        }
    }

    class ResetNews {
        internal static readonly ResetNews Local=new ResetNews(Preferences.Folder);
        readonly string FileName;
        internal ResetNews(string folder) { FileName=Path.Combine(folder,"reset-news.json"); }
        internal static string Register(List<ResetNotice> items,ResetNotice item) {
            var old=items.Find(n=>n.At==item.At);
            if(old!=null && old.Scope==item.Scope) return "unchanged";
            if(old==null && item.Scope=="cancel") return "unknown";
            if(old!=null) items.Remove(old);
            items.Add(item);
            return old==null?"added":"updated";
        }
        string Store(Func<List<ResetNotice>,long,string> edit,bool background=false) {
            using(var gate=new Mutex(false,@"Local\MistQuota.ResetNews")) {
                try {
                    if(!gate.WaitOne(background?0:500)) throw new IOException();
                } catch(AbandonedMutexException) {}
                try {
                    var json=new JavaScriptSerializer();
                    var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    var items=File.Exists(FileName)?
                        json.Deserialize<List<ResetNotice>>(File.ReadAllText(FileName)):new List<ResetNotice>();
                    if(items==null) throw new IOException();
                    var before=json.Serialize(items);
                    items.RemoveAll(n=>n==null || !n.Valid(now));
                    var result=edit(items,now);
                    var after=json.Serialize(items);
                    if(before!=after) {
                        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
                        var tmp=FileName+".tmp";
                        File.WriteAllText(tmp,after);
                        if(File.Exists(FileName)) File.Replace(tmp,FileName,null);
                        else File.Move(tmp,FileName);
                        lastRead=null;
                    }
                    return result;
                } finally {gate.ReleaseMutex();}
            }
        }
        internal string Command(string[] args) {
            if(args.Length!=1 && args.Length!=4) throw new QueryError("--reset-news [codex|chatgpt|both|cancel ISO8601 URL]");
            return Store((items,now)=>{
                if(args.Length==1) return items.Count==0?"none":string.Join(Environment.NewLine,
                    items.OrderBy(n=>n.At).Select(n=>n.Summary()+" "+n.Source));
                return Register(items,ResetNotice.Parse(args[1],args[2],args[3],now));
            });
        }
        DateTime? lastRead;
        ResetNotice[] upcoming=new ResetNotice[0];
        internal ResetNotice Next(long now) {
            // The writer atomically replaces this file. Read it once per change,
            // not on every frame or every tick of the countdown.
            var stamp=File.GetLastWriteTimeUtc(FileName);
            if(stamp!=lastRead) {
                Store((items,utc)=>{
                    upcoming=items.Where(n=>n.Scope!="cancel").OrderBy(n=>n.At).ToArray();
                    return "";
                },true);
                lastRead=stamp;
            }
            return upcoming.FirstOrDefault(n=>n.At>now);
        }
    }
    partial class Companion {
        long lastNoticeSecond;
        ResetNotice upcomingReset;
        void CheckResetNews() {
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if(now==lastNoticeSecond) return;
            lastNoticeSecond=now;
            try {
                upcomingReset=ResetNews.Local.Next(now);
            } catch(Exception ex) {
                // A busy file must not freeze the clock or keep an expired event visible.
                System.Diagnostics.Trace.WriteLine(ex.GetType().Name);
            }
            ShowCountdown(upcomingReset,now);
        }
        void ShowCountdown(ResetNotice notice,long now) {
            var cloud=Find<Viewbox>("ResetCloud");
            long remaining=notice==null || notice.Scope=="cancel"?0:notice.At-now;
            if(remaining>0) {
                var span=TimeSpan.FromSeconds(remaining);
                Find<TextBlock>("ResetClock").Text=(span.Days>0?span.Days+"天 ":"")+
                    span.ToString(@"hh\:mm\:ss",CultureInfo.InvariantCulture);
            }
            var state=remaining>0?Visibility.Visible:Visibility.Collapsed;
            if(cloud.Visibility==state) return;
            cloud.Visibility=state;
            if(remaining<=0) Find<TextBlock>("ResetClock").Text="";
            Render();
        }
    }
}
