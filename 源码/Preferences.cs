using System;
using System.IO;
using System.Web.Script.Serialization;
namespace PeripheralBattery {
    public class Preferences {
        public int Enabled {get;set;}
        public int Alerts {get;set;}
        public bool Daily {get;set;}
        public bool Preview {get;set;}
        public bool AutoInstall {get;set;}
        public long LastCheck {get;set;}
        public Preferences(){ Enabled=Alerts=7; Daily=true; }
        internal static readonly string PathName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"偏好设置.json");
        internal static Preferences Current=Load(PathName);
        internal static Preferences Load(string path){
            try{
                if(File.Exists(path) && new FileInfo(path).Length<4096){
                    var p=new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(path));
                    if(p!=null && p.Enabled>=1 && p.Enabled<=7 && p.Alerts>=0 && p.Alerts<=7){
                        if(p.LastCheck<0 || p.LastCheck>DateTime.UtcNow.Ticks)p.LastCheck=0;
                        if(!p.Daily)p.AutoInstall=false;
                        return p;
                    }
                }
            }catch(Exception){}
            return new Preferences();
        }
        internal void Save(){TrayContext.WriteSnapshot(PathName,new JavaScriptSerializer().Serialize(this));}
        internal bool Monitors(int i){return (Enabled & (1<<i))!=0;}
        internal bool Warns(int i){return (Alerts & (1<<i))!=0;}
        internal bool Due {get{return Daily && DateTime.UtcNow.Ticks-LastCheck>=TimeSpan.TicksPerDay;}}
    }
}
