using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PeripheralBattery {
    internal sealed class MonitorSettings {
        internal readonly int DeviceIndex;
        internal readonly string Kind, Label, StatusPath;
        readonly InputBatteryMonitor input;
        internal int RefreshSeconds {get{return Kind=="headset"?15:10;}}
        internal MonitorSettings(int index) {
            DeviceIndex=index;
            Kind=PanelReadings.Kinds[index];Label=PanelReadings.Labels[index];
            StatusPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Label+"电量状态.json");
            if(Kind!="headset")input=new InputBatteryMonitor(Kind);
        }
        internal BatteryState ReadBattery(bool force) {
            return input==null?BluetoothHeadsetBattery.Read(force):input.Read(force);
        }
        internal static bool SameOffline(BatteryState a,BatteryState b) {
            return a!=null && b!=null && a.DeviceKey==null && b.DeviceKey==null &&
                !a.Percent.HasValue && !b.Percent.HasValue && a.Charging==null && b.Charging==null &&
                a.Kind==b.Kind && a.Detail==b.Detail && a.Connection==b.Connection &&
                (a.Name==b.Name || (a.Kind=="headset" && a.Detail=="耳机未连接"));
        }
    }

    // One UI loop owns the icons. Each monitor keeps its own worker, refresh event and single-instance guard.
    sealed class MonitorHost : ApplicationContext {
        internal static MonitorHost Current;
        internal bool Full=false;
        internal bool Owns(int i){return active.Keys.Any(t=>t.Index==i);}
        internal void Stop(int i){var t=active.Keys.FirstOrDefault(x=>x.Index==i);if(t!=null)t.ExitThread();}
        internal bool CanInstall {get{return Full && Enumerable.Range(0,3).All(i=>Owns(i)||!BatteryRefresh.IsRunning(PanelReadings.Kinds[i]));}}
        internal void Shutdown(){foreach(var t in active.Keys.ToArray())t.ExitThread();}
        readonly Dictionary<TrayContext,Mutex> active=new Dictionary<TrayContext,Mutex>();
        internal bool HasMonitors {get{return active.Count!=0;}}
        internal void Add(int index) {
            var settings=new MonitorSettings(index);
            bool created;
            var guard=new Mutex(false,@"Local\PeripheralBatteryTray.Instance."+settings.Kind,out created);
            if(!created){guard.Dispose();BatteryRefresh.Request(settings.Kind);return;}
            try {
                var tray=new TrayContext(settings);
                active.Add(tray,guard);
                tray.ThreadExit+=delegate {
                    active.Remove(tray);
                    guard.Dispose();
                    tray.Dispose();
                    if(!HasMonitors)ExitThread();
                };
            } catch {guard.Dispose();throw;}
        }
    }

    static class Launcher {
    static void Log(string message) {
        try {
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"启动记录.txt");
            if(File.Exists(path)&&new FileInfo(path).Length>32768)File.WriteAllText(path,"",Encoding.UTF8);
            File.AppendAllText(path,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+message+Environment.NewLine,Encoding.UTF8);
        } catch(IOException){}catch(UnauthorizedAccessException){}
    }

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread] static int Main(string[] args) {
            if(args.Length==4 && (args[0]=="--apply-release" || args[0]=="--restore-release"))return Releases.Apply(args);
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try {
                bool enable=Array.IndexOf(args,"--enable-autostart")>=0;
                if(enable || Array.IndexOf(args,"--disable-autostart")>=0) {
                    Startup.Enabled=enable;
                    return 0;
                }
                using(var host=new MonitorHost()) {
                    MonitorHost.Current=host;
#if ALL_APP
                    host.Full=true;
                    for(int i=0;i<3;i++)if(Preferences.Current.Monitors(i))host.Add(i);
#elif KEYBOARD_APP
                    host.Add(1);
#elif HEADSET_APP
                    host.Add(2);
#else
                    host.Add(0);
#endif
                    if(host.HasMonitors) {
                        Log("v"+Releases.VersionLabel+" 已启动，进程 "+System.Diagnostics.Process.GetCurrentProcess().Id);
                        if(host.Full)Releases.Start();
                        Application.Run(host);
                    }
                }
                return 0;
            } catch(Exception error) {
                Log("启动失败 "+error);
                if(Array.IndexOf(args,"--startup")<0) MessageBox.Show(error.Message,"键鼠电量");
                return 1;
            }
        }
    }
}




