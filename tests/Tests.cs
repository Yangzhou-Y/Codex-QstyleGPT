using System;
using System.Windows;
using System.Web.Script.Serialization;

namespace Mist {
 class Tests {
    static int count;
    static object Json(string s) { return new JavaScriptSerializer().DeserializeObject(s.Replace('\'','"')); }
    static void Assert(bool ok) { count++; if(!ok) throw new Exception("Failed check "+count); }
    static void Reject(Action action) {
        try {action();} catch(QueryError) {Assert(true); return;}
        Assert(false);
    }
    static void TestWake() {
        using(var current=System.Diagnostics.Process.GetCurrentProcess())
            Assert(AutoWake.ShouldWake(current.Id.ToString(),()=>false));
        foreach(string invalid in new[]{null,"","0","-2","$(CodexPid)","--query"})
            Assert(!AutoWake.ShouldWake(invalid,()=>true));
        Assert(!AutoWake.ShouldWake("2147483647",()=>false));
        Assert(AutoWake.ShouldWake("2147483647",()=>true));
        Assert(AutoWake.Subscription.Contains("OpenAI.Codex_2p2nqsd0c76g0!App") &&
            AutoWake.Subscription.Contains("EventID=201") && AutoWake.Subscription.Contains("[LaunchProcess]"));
        try {AutoWake.Configure("unknown");}
        catch(ArgumentException) {Assert(true); return;}
        Assert(false);
    }
    static void TestUpdates() {
        var old=new Version(1,9,9);
        var next=new Version(1,10,0);
        string page="https://github.com/Yangzhou-Y/Codex-QstyleGPT/releases/tag/v";
        Assert(Releases.ReadTag(page+"1.10.0")==next && next>old && Releases.Page(next)==page+"1.10.0");
        foreach(var bad in new[]{null,"",page+"1.10",page+"2.0.0-beta.1",page+"2.0.0.1",page+"02.0.0",
            page+"3.0.0?source=test",page+"3.0.0/../../other",page.Replace("github.com","github.com.other.org")+"2.0.0",
            page.Replace("Yangzhou-Y","other")+"2.0.0",page.Replace("https:","http:")+"2.0.0"}) {
            try {Releases.ReadTag(bad);Assert(false);}
            catch(System.IO.InvalidDataException) {Assert(true);}
        }
        Assert(Releases.HasPackage(302,"https://release-assets.githubusercontent.com/asset",null));
        Assert(Releases.HasPackage(200,null,"application/zip"));
        Assert(!Releases.HasPackage(200,null,"text/html"));
        Assert(!Releases.HasPackage(302,"https://release-assets.githubusercontent.com.other.org/asset",null));
        Assert(!Releases.HasPackage(404,null,"application/octet-stream"));
        Assert(Releases.GitHubProxy("http://localhost:8888","localhost, .github.com:443")==null);
        Assert(Releases.GitHubProxy("http://localhost:8888","example.org") is System.Net.WebProxy);
        var now=DateTime.UtcNow;
        string dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try {
            var state=new UpdateState(dir,old);
            Assert(state.Begin(now,false) && !state.Begin(now,true) && state.Checking);
            state.Complete(now,null);
            Assert(!state.Checking && !state.Notify && state.Status.Contains("失败") && !state.Begin(now.AddMinutes(59),false));
            Assert(state.Begin(now.AddHours(1),false));
            state.Complete(now.AddHours(1),old);
            Assert(!state.Notify && !state.Begin(now.AddHours(12),false));
            Assert(state.Begin(now.AddHours(13),false));
            state.Complete(now.AddHours(13),new Version(1,8,1));
            Assert(!state.Notify && state.Available==null && state.Begin(now.AddHours(13),true));
            state.Complete(now.AddHours(13),old);
            Assert(state.Status.Contains("已是最新") && !state.Notify);
            state.Complete(now,next);
            Assert(state.Notify);
            state.Complete(now,null);
            Assert(state.Notify && state.Available==next);
            state.Acknowledge();
            Assert(!state.Notify && state.Available==next);
            var restart=new UpdateState(dir,old);
            restart.Complete(now,next);
            Assert(!restart.Notify && restart.Available==next);
            restart.Complete(now,new Version(1,10,1));
            Assert(restart.Notify);
            restart.Complete(now,old);
            Assert(!restart.Notify && restart.Available==null);
        } finally {
            if(System.IO.Directory.Exists(dir)) {
                System.IO.File.Delete(System.IO.Path.Combine(dir,"seen-release.txt"));
                System.IO.Directory.Delete(dir);
            }
        }
        Console.WriteLine("Release checks: trusted version, asset, timeouts, retries, acknowledgement and restart passed.");
    }
    static void TestNews() {
        string link="https://learn.chatgpt.com/docs/changelog";
        var now=DateTimeOffset.UtcNow;
        long stamp=now.ToUnixTimeSeconds();
        string future=now.AddDays(1).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        foreach(var url in new[]{"https://community.openai.com/t/123","http://openai.com/news",
            "https://x.com/example/status/123","https://help.openai.com.fake.org/a",
            "https://openai.com@fake.org/example","https://x.com/OpenAI","https://status.openai.com/"})
            Reject(()=>ResetNotice.Parse("codex",future,url,stamp));
        Reject(()=>ResetNotice.Parse("codex",future.TrimEnd('Z'),link,stamp));
        Reject(()=>ResetNotice.Parse("weekly",future,link,stamp));
        Reject(()=>ResetNotice.Parse("both","2020-01-01T01:00Z",link,stamp));
        Assert(ResetNotice.Parse("both","2030-12-31T22:00Z",link,0).Summary().Contains("2031-01-01 06:00"));
        var folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        var news=new ResetNews(folder);
        try {
            var args=new[]{"--reset-news","codex",future,link};
            Assert(news.Command(args)=="added");
            args[2]=now.AddDays(1).ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd'T'HH:mm:sszzz");
            args[3]="https://x.com/OpenAIDevs/status/12345678";
            Assert(news.Command(args)=="unchanged");
            var first=news.Next(stamp);
            Assert(first!=null && first.Scope=="codex" && first.At==stamp+86400);
            var widget=new ResetNews(folder);
            Assert(widget.Next(stamp).At==first.At);
            Assert(news.Next(first.At)==null);
            string later=now.AddDays(2).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            Assert(news.Command(new[]{"--reset-news","both",later,link})=="added");
            Assert(news.Next(stamp).At==first.At && news.Next(first.At).At==stamp+172800);
            args[1]="cancel";
            Assert(news.Command(args)=="updated");
            Assert(news.Command(args)=="unchanged" && news.Next(stamp).Scope=="both");
            Assert(widget.Next(stamp).Scope=="both");
            Assert(news.Command(new[]{"--reset-news","cancel",later,link})=="updated");
            Assert(news.Next(stamp)==null && widget.Next(stamp)==null && new ResetNews(folder).Next(stamp)==null);
            Console.WriteLine("Reset schedule: source, time zone, restart, next event, expiry and cancellation passed.");
        } finally {
            if(System.IO.Directory.Exists(folder)) {
                System.IO.File.Delete(System.IO.Path.Combine(folder,"reset-news.json"));
                System.IO.File.Delete(System.IO.Path.Combine(folder,"reset-news.json.tmp"));
                System.IO.Directory.Delete(folder);
            }
        }
    }
    [STAThread]
    public static int Main(string[] args) {
        try {
            if(args.Length==0) {TestNews();TestWake();TestUpdates();}
            if(args.Length>0 && args[0]=="--live-release") {
                Console.WriteLine(Releases.Page(Releases.Latest(new Version(0,0,0))));
                return 0;
            }
            var one=Data.ParseLimits(Json(@"{'rateLimits':{'primary':{'windowDurationMins':10080,'usedPercent':1}}}"));
            Assert(one.Week.Percent=="99%" && one.Windows.Count==1);
            var fractional=Data.ParseLimits(Json(@"{'rateLimits':{
                'primary':{'windowDurationMins':300,'usedPercent':87.5},
                'secondary':{'windowDurationMins':10080,'usedPercent':37.51}}}"));
            Assert(fractional.FiveHour.Percent=="13%" && fractional.FiveHour.Remaining==12.5);
            Assert(fractional.Week.Percent=="62%" && fractional.Summary().Contains("62%") &&
                fractional.Summary().Contains("13%"));
            Assert(new Meter{Remaining=.4}.Percent=="0%" && new Meter{Remaining=99.9}.Percent=="100%");
            var two=Data.ParseLimits(Json(@"{'rateLimits':{'limitId':'other'},'rateLimitsByLimitId':{'codex':{
                'primary':{'windowDurationMins':300,'usedPercent':16},
                'secondary':{'windowDurationMins':10080,'usedPercent':38}}}}"));
            Assert(two.Windows.Count==2 && two.Windows[0].Percent=="84%" && two.Week.Percent=="62%");
            Assert(one.FiveHour==null && two.FiveHour==two.Windows[0]);
            var reversed=Data.ParseLimits(Json(@"{'rateLimits':{
                'primary':{'windowDurationMins':10080,'usedPercent':11},
                'secondary':{'windowDurationMins':300,'usedPercent':100}}}"));
            Assert(reversed.FiveHour.Percent=="0%" && reversed.Week.Percent=="89%");
            Assert(Data.ParseLimits(Json(@"{'rateLimits':{'primary':{'usedPercent':16},
                'secondary':{'windowDurationMins':240,'usedPercent':1}}}")).FiveHour==null);
            Assert(Data.ParseLimits(Json(@"{'rateLimits':{'primary':{'windowDurationMins':300,
                'usedPercent':15,'resetsAt':100}}}")).FiveHour==null);
            Assert(Data.ParseLimits(Json(@"{'rateLimits':{'primary':{'windowDurationMins':300,
                'usedPercent':0}}}")).FiveHour.Percent=="100%");
            Assert(Data.ParseLimits(Json(@"{'rateLimits':{'primary':{'usedPercent':100,'resetsAt':100}}}")).Expired);
            Reject(()=>Data.ParseLimits(Json(@"{'rateLimits':{'credits':{'unlimited':true}}}")));
            Reject(()=>Data.ParseLimits(null));
            Assert(Data.QuotaReader.TemporaryError("error sending request for url") &&
                Data.QuotaReader.TemporaryError("http 503") && Data.QuotaReader.TemporaryError("429 too many requests"));
            Assert(!Data.QuotaReader.TemporaryError("401 unauthorized") &&
                !Data.QuotaReader.TemporaryError("403 forbidden") && !Data.QuotaReader.TemporaryError("login required"));
            Reject(()=>Data.ParseLimits(Json(@"{'rateLimits':{'primary':{'usedPercent':101}}}")));
            Reject(()=>Data.ParseLimits(Json(@"{'rateLimits':{'limitId':'other','primary':{'usedPercent':90}}}")));
            var p=new JavaScriptSerializer().Deserialize<Preferences>(
                "{\"Size\":152,\"X\":0.42,\"NoClickPopup\":false,\"Wallet\":true}");
            Assert(p.Follow && p.Size==152 && p.X==.42);
            var saved=(System.Collections.IDictionary)Json(new JavaScriptSerializer().Serialize(p));
            Assert(saved.Count==4 && saved.Contains("Follow") && saved.Contains("Size") &&
                saved.Contains("X") && saved.Contains("Y"));
            if(args.Length>0 && args[0]=="--live-weekly") {
                using(var client=new Data.QuotaReader()) {
                    var first=client.Read().GetAwaiter().GetResult();
                    Console.WriteLine("Initial Codex read, weekly window available: "+(first.Week!=null));
                    System.Threading.Thread.Sleep(15000);
                    var second=client.Read().GetAwaiter().GetResult();
                    Assert(second.Time>first.Time);
                    Console.WriteLine("Second read over the same channel, weekly window available: "+(second.Week!=null));
                }
                return 0;
            }
            new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            if(args.Length>0 && args[0]=="--surface") { new Companion().TestFollow(); return 0; }
            if(args.Length>0 && args[0]=="--background") {new Companion().TestBackgroundStartup();return 0;}
            if(args.Length>0 && args[0]=="--host") return Companion.MockHost();
            one.Windows[0].Reset=DateTime.Today.AddDays(6).AddHours(13).AddMinutes(24);
            two.Windows[0].Reset=DateTime.Now.AddHours(2);
            two.Windows[1].Reset=DateTime.Today.AddDays(4).AddHours(15);
            new Companion().TestUpdateCloud(two);
            if(args.Length>0 && args[0]=="--updates") {TestUpdates();return 0;}
            new Companion().TestPetMenu(two);
            if(args.Length>0 && args[0]=="--menu") return 0;
            new Companion().TestLookClicks(two);
            new Companion().TestLooks(two);
            if(args.Length>0 && args[0]=="--looks") return 0;
            new Companion().TestResetCloud(two);
            if(args.Length>0 && args[0]=="--reset-cloud") return 0;
            new Companion().Preview("tests/weekly.png",two,new Preferences{Size=162});
            new Companion().TestCloudStates(one,two);
            new Companion().CloudDemo(two);
            new Companion().TestQuotaOutage();
            new Companion().TestReaction(one);
            new Companion().TestFollow();
            Console.WriteLine("Passed "+count+" checks and rendered WPF previews.");
            return 0;
        } catch(Exception e) {Console.WriteLine(e);return 1;}
    }
 }
}
