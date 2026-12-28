using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Mist {
    public class Preferences {
        public bool Follow=true;
        public double Size=142, X=.97, Y=.82;
        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MistQuota");
        static string FilePath { get { return Path.Combine(Folder,"settings.json"); } }
        public static Preferences Read() {
            try {
                var p = new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(FilePath));
                p.Size = Math.Max(90,Math.Min(p.Size,230));
                p.X = Math.Max(0,Math.Min(1,p.X));
                p.Y = Math.Max(0,Math.Min(1,p.Y));
                return p;
            } catch { return new Preferences(); }
        }
        public bool Save() {
            try {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(FilePath,new JavaScriptSerializer().Serialize(this));
                return true;
            } catch { return false; }
        }
    }
    class Meter {
        public string Title;
        public double Remaining;
        public decimal WindowMinutes;
        public bool Weekly { get { return WindowMinutes==10080; } }
        public DateTime? Reset;
        public string Percent {
            get { return Math.Round(Remaining,MidpointRounding.AwayFromZero).ToString("0",CultureInfo.InvariantCulture)+"%"; }
        }
        public bool Expired { get { return Reset.HasValue && Reset.Value <= DateTime.Now; } }
    }
    class Snapshot {
        public readonly List<Meter> Windows = new List<Meter>();
        public DateTime Time = DateTime.Now;
        public bool Recent {
            get {
                var age=DateTime.Now-Time;
                return age>=TimeSpan.FromSeconds(-5) && age<TimeSpan.FromHours(1);
            }
        }
        public bool Expired { get { return Windows.Exists(w=>w.Expired); } }
        public Meter Week { get { return Windows.Find(w=>w.Weekly && !w.Expired); } }
        public Meter FiveHour { get { return Windows.Find(w=>w.WindowMinutes==300 && !w.Expired); } }
        public string Summary() {
            var lines = new List<string>();
            foreach(var w in Windows)
                lines.Add(w.Title+"剩余 "+(w.Expired ? "待更新" : w.Percent)+(w.Reset.HasValue ? "  重置 "+w.Reset.Value.ToString("yyyy-MM-dd HH:mm") : ""));
            lines.Add("查询时间 "+Time.ToString("yyyy-MM-dd HH:mm zzz"));
            return string.Join(Environment.NewLine,lines);
        }
    }
    class QueryError : Exception {
        public readonly bool Temporary;
        public QueryError(string text,bool temporary=false) : base(text) {Temporary=temporary;}
    }

    static class Data {
        static object Get(object item, string name) {
            var map = item as Map;
            object value;
            return map!=null && map.TryGetValue(name,out value) ? value : null;
        }
        static bool Number(object raw,out decimal value) {
            return decimal.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),
                NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out value);
        }
        static void AddMeter(Snapshot s,object window,string label) {
            decimal used, duration, stamp;
            if (!Number(Get(window,"usedPercent"),out used) || used<0 || used>100) return;
            var w = new Meter{Remaining=(double)(100-used),Title=label+"额度"};
            if(Number(Get(window,"windowDurationMins"),out duration) && duration>0) {
                w.WindowMinutes=duration;
                string period=w.Weekly ? "周" : duration==1440 ? "日" :
                   duration%1440==0 ? duration/1440+" 天" : duration%60==0 ? duration/60+" 小时" : duration+" 分钟";
                w.Title=(duration==10080 || duration==1440 ? "每" : "")+period+"额度";
            }
            if(Number(Get(window,"resetsAt"),out stamp) && stamp>0 && stamp<253402214400M)
                w.Reset=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds((double)stamp).ToLocalTime();
            s.Windows.Add(w);
        }
        public static Snapshot ParseLimits(object result) {
            object limits=Get(Get(result,"rateLimitsByLimitId"),"codex") ?? Get(result,"rateLimits");
            string id=Get(limits,"limitId") as string;
            if(!string.IsNullOrEmpty(id) && id!="codex") throw new QueryError("没有 Codex 额度数据");
            var s = new Snapshot();
            AddMeter(s,Get(limits,"primary"),"主");
            AddMeter(s,Get(limits,"secondary"),"次");
            if(s.Windows.Count==0) throw new QueryError("账号暂未提供额度");
            return s;
        }
        static string Cli() {
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string installed=Path.Combine(local,@"Programs\OpenAI\Codex\bin\codex.exe");
            if(File.Exists(installed)) return installed;
            foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
                string d=dir.Trim().Trim('"');
                if(!Regex.IsMatch(d,@"^[a-zA-Z]:\\")) continue;
                string path=Path.Combine(d,"codex.exe");
                if(File.Exists(path)) return path;
            }
            throw new QueryError("请先安装 Codex CLI");
        }
        // Use Codex's authenticated read-only RPC. No conversation or model turn is started.
        public static async Task<Snapshot> Quota() {
            using(var client=new QuotaReader()) return await client.Read();
        }
        // Desktop launchers can omit proxy variables. Respect process overrides.
        internal static Dictionary<string,string> ProxySettings() {
            var result=new Dictionary<string,string>();
            var names=new[]{"HTTPS_PROXY","ALL_PROXY","NO_PROXY"};
            foreach(string name in names)
                result[name]=Environment.GetEnvironmentVariable(name);
            if(string.IsNullOrWhiteSpace(result["HTTPS_PROXY"]) && string.IsNullOrWhiteSpace(result["ALL_PROXY"])) {
                foreach(string name in names)
                    if(string.IsNullOrWhiteSpace(result[name]))
                        result[name]=Environment.GetEnvironmentVariable(name,EnvironmentVariableTarget.User);
            }
            return result;
        }
        // One request at a time. Reuse the initialized stdio channel while the pet is visible.
        public sealed class QuotaReader : IDisposable {
            Process server;
            int sequence;
            static Process Start() {
                var info=new ProcessStartInfo(Cli(),"app-server --stdio") {
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                    RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,
                    WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                };
                foreach(var pair in ProxySettings())
                    if(!string.IsNullOrWhiteSpace(pair.Value)) info.EnvironmentVariables[pair.Key]=pair.Value;
                return Process.Start(info);
            }
            public async Task<Snapshot> Read() {
                try {
                    if(server==null || server.HasExited) {
                        Dispose();
                        server=Start();
                        server.BeginErrorReadLine();
                        sequence=0;
                    }
                    var read=Exchange(server);
                    if(await Task.WhenAny(read,Task.Delay(20000))!=read) throw new QueryError("查询超时，请稍后刷新",true);
                    return await read;
                } catch {
                    Dispose();
                    throw;
                }
            }
            public void Dispose() {
                var p=System.Threading.Interlocked.Exchange(ref server,null);
                if(p==null) return;
                try {p.StandardInput.Close();} catch {}
                Task.Run(delegate {
                    using(p) {
                        try { if(!p.WaitForExit(1600)) p.Kill(); } catch {}
                    }
                });
            }
            async Task<object> Response(Process p,int id) {
                var json=new JavaScriptSerializer();
                string line;
                while((line=await p.StandardOutput.ReadLineAsync())!=null) {
                    var message=json.DeserializeObject(line);
                    if(!id.Equals(Get(message,"id"))) continue;
                    var error=Get(message,"error");
                    if(error!=null) {
                        var reason=Convert.ToString(Get(error,"message")).ToLowerInvariant();
                        if(TemporaryError(reason))
                            throw new QueryError("网络连接失败，正在重试",true);
                        throw new QueryError("请检查 Codex 登录和网络");
                    }
                    return Get(message,"result");
                }
                throw new QueryError("Codex 未返回额度",true);
            }
            internal static bool TemporaryError(string reason) {
                if(reason.Contains("401") || reason.Contains("403") || reason.Contains("unauthorized") ||
                   reason.Contains("not logged in") || reason.Contains("forbidden")) return false;
                return reason.Contains("error sending request") || reason.Contains("timed out") ||
                    reason.Contains("timeout") || reason.Contains("connection reset") ||
                    reason.Contains("connection refused") || reason.Contains("error decoding response body") ||
                    Regex.IsMatch(reason,@"\b(408|429|500|502|503|504)\b");
            }
            async Task<Snapshot> Exchange(Process p) {
                if(sequence==0) {
                    p.StandardInput.WriteLine(@"{""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""mist_quota"",""title"":""Mist Quota"",""version"":"""+Releases.Current+@"""}}}");
                    await Response(p,++sequence);
                    p.StandardInput.WriteLine(@"{""method"":""initialized""}");
                }
                int id=++sequence;
                p.StandardInput.WriteLine(@"{""id"":"+id+@",""method"":""account/rateLimits/read""}");
                return ParseLimits(await Response(p,id));
            }
        }
        public static string Message(Exception e) {
            return e is QueryError ? e.Message : "暂时无法读取，请稍后重试";
        }
    }
}
