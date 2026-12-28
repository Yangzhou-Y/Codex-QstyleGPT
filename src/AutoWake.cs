using System;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Reflection;
using System.Security.Principal;

namespace Mist {
    // The packaged desktop app keeps the same AppUserModelID across updates,
    // including the change from Codex.exe to ChatGPT.exe.
    static class AutoWake {
        const string Source="Qstyle.MistQuota.AutoWake";
        const string Channel="Microsoft-Windows-AppModel-Runtime/Admin";
        internal const string Subscription=
            "<QueryList><Query Id=\"0\" Path=\""+Channel+"\"><Select Path=\""+Channel+"\">"+
            "*[System[Provider[@Name='Microsoft-Windows-AppModel-Runtime'] and EventID=201] and "+
            "EventData[Data[@Name='ApplicationName']='OpenAI.Codex_2p2nqsd0c76g0!App' and "+
            "Data[@Name='Message']='[LaunchProcess]']]</Select></Query></QueryList>";

        // The app launch is logged by Windows, so the event's user is SYSTEM.
        // Ignore launches belonging to another signed-in session.
        internal static bool ShouldWake(string processId,Func<bool> hasLocalWindow) {
            int pid;
            if(!int.TryParse(processId,out pid) || pid<=0) return false;
            try {
                using(var host=Process.GetProcessById(pid))
                using(var self=Process.GetCurrentProcess())
                    return host.SessionId==self.SessionId;
            } catch(ArgumentException) {}
            catch(InvalidOperationException) {}
            catch(System.ComponentModel.Win32Exception) {}
            // A repeated launch can hand off to the first instance and exit
            // before Task Scheduler starts us. Require a local desktop window.
            return hasLocalWindow();
        }
        internal static bool HasLocalWindow() {
            int session;
            using(var self=Process.GetCurrentProcess()) session=self.SessionId;
            foreach(string name in new[]{"ChatGPT","Codex"}) {
                bool found=false;
                foreach(var process in Process.GetProcessesByName(name)) using(process) {
                    try {
                        if(found || process.SessionId!=session || process.MainWindowHandle==IntPtr.Zero) continue;
                        string path=process.MainModule.FileName;
                        found=path.IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0 &&
                            path.EndsWith(@"\app\"+name+".exe",StringComparison.OrdinalIgnoreCase);
                    } catch(InvalidOperationException) {}
                    catch(System.ComponentModel.Win32Exception) {}
                }
                if(found) return true;
            }
            return false;
        }

        static dynamic Find(dynamic folder,string name) {
            dynamic task;
            try {task=folder.GetTask(name);}
            catch(FileNotFoundException) {return null;}
            if(task.Definition.RegistrationInfo.Source!=Source)
                throw new InvalidOperationException("已有同名任务，雾羽未更改它。");
            return task;
        }

        internal static bool Configure(string mode) {
            if(mode!="status" && mode!="on" && mode!="off" && mode!="refresh")
                throw new ArgumentException("请使用 --auto-wake on、off 或 status。");
            string sid,author;
            using(var user=WindowsIdentity.GetCurrent()) {
                sid=user.User.Value;
                author=user.Name;
            }
            string name="MistQuota - Codex ("+sid+")";
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            dynamic folder=service.GetFolder(@"\");
            dynamic task=Find(folder,name);
            bool enabled=task!=null && task.Enabled;
            if(mode=="status" || (mode=="refresh" && !enabled)) return enabled;
            if(mode=="off") {
                if(task!=null) folder.DeleteTask(name,0);
                return false;
            }
            using(var log=new EventLogConfiguration(Channel))
                if(!log.IsEnabled) throw new InvalidOperationException("Windows 的应用启动日志未启用。");

            const int InteractiveToken=3, EventTrigger=0, ExecAction=0, Create=2, Update=4;
            dynamic definition=service.NewTask(0);
            definition.RegistrationInfo.Source=Source;
            definition.RegistrationInfo.Author=author;
            definition.RegistrationInfo.Description="启动 Codex 桌面应用时唤醒雾羽，可在雾羽托盘菜单关闭。";
            definition.Principal.UserId=sid;
            definition.Principal.LogonType=InteractiveToken;
            definition.Principal.RunLevel=0;
            definition.Settings.ExecutionTimeLimit="PT0S";
            // Allow a second invocation to signal an already running, hidden widget.
            definition.Settings.MultipleInstances=0;
            definition.Settings.DisallowStartIfOnBatteries=false;
            definition.Settings.StopIfGoingOnBatteries=false;
            dynamic trigger=definition.Triggers.Create(EventTrigger);
            trigger.Subscription=Subscription;
            trigger.ValueQueries.Create("CodexPid","Event/EventData/Data[@Name='ProcessID']");
            dynamic action=definition.Actions.Create(ExecAction);
            string exe=Assembly.GetExecutingAssembly().Location;
            action.Path=exe;
            action.WorkingDirectory=Path.GetDirectoryName(exe);
            action.Arguments="--codex-start $(CodexPid)";
            dynamic saved=folder.RegisterTaskDefinition(name,definition,task==null?Create:Update,sid,null,InteractiveToken,null);
            return saved.Enabled;
        }
    }
}
