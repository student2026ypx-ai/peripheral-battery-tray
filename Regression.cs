using System;
using System.IO;
using PeripheralBattery;
class Regression {
 static int count;
 static void Check(bool ok,string what){if(!ok)throw new Exception(what); Console.WriteLine(++count+" pass "+what);}
 static void Compatibility(LowBatteryAlerts alerts){
    Func<byte,byte,byte,BatteryState> pair=(l,r,c)=>BluetoothHeadsetFrames.ParseFastPair(new byte[]{3,3,0,3,l,r,c});
    var s=pair(12,208,65);
    s.DeviceKey="earbuds";s.Kind="headset";
    bool fired=false;
    alerts.Observe(s,r=>{fired=true;return true;});
    Check(s.Percent==12 && s.Charging==false && fired,"unplugged low ear still alerts");
    Check(pair(208,12,65).Charging==false,"other ear lower");
    Check(pair(140,12,65).Charging==false,"equal levels mixed charge");
    Check(pair(140,140,65).Charging==true,"both charging");
    Check(pair(255,140,65).Charging==true,"invalid left ignored");
    Check(pair(12,80,193).Charging==false,"case charging only");
    Check(pair(255,127,65)==null,"case only");
    Check(BluetoothHeadsetFrames.ParseFastPair(new byte[]{3,3,0,1,140}).Charging==true,"single ear");
    Check(PeripheralControls.SupportsMouseDpi("Logitech G PRO X SUPERLIGHT") && PeripheralControls.SupportsMouseDpi("G PRO X SUPERLIGHT"),"Logitech aliases");
    Check(!PeripheralControls.SupportsMouseDpi("G PRO X SUPERLIGHTfake"),"reject invalid suffix");
    Check(BluetoothHeadsetProtocols.IsListed("小明的 AirPods 4") && BluetoothHeadsetProtocols.IsListed("Tom’s AirPods Pro 3 (AB12)"),"owner prefix");
    Check(!BluetoothHeadsetProtocols.IsListed("小明的 AirPods 40") && !BluetoothHeadsetProtocols.IsListed("fakeAirPods 4"),"reject unlisted");
    var x=new BatteryState{Kind="mouse",DeviceKey="A",Percent=12,ReceiverKey="rx",Estimated=true};
    var y=new BatteryState{Kind="mouse",DeviceKey="B",Percent=70,Charging=true};
    Check(BatteryReader.Select("mouse",new[]{x,y},"A")==x,"retain selected mouse");
    Check(BatteryReader.Select("mouse",new[]{x,y},null)==y,"initial selection");
    var v=new DeviceView();v.Record(x);
    var wait=new BatteryState{Kind="mouse",DeviceKey="rx",ReceiverKey="rx",ReceiverOnly=true};
    Check(BatteryReader.Select("mouse",new[]{wait,y},"rx")==y,"valid reading beats missing");
    v.Record(wait);v.Record(wait);
    Check(v.Stale && v.DisplayPercent==12 && v.LastEstimated && !v.State.Percent.HasValue,"same receiver history");
    v.Record(x);Check(!v.Stale,"recover after wake");
    v.Record(new BatteryState{Kind="mouse",ReceiverKey="rx2",DeviceKey="rx2",ReceiverOnly=true});
    Check(!v.DisplayPercent.HasValue,"different receiver");
    var m=new InputBatteryMonitor("mouse");
    foreach(int t in new[]{10,30,60,120,120})Check(m.NextInterval(true).TotalSeconds==t,"retry "+t);
    Check(m.NextInterval(false).TotalSeconds==120 && m.NextInterval(true).TotalSeconds==10,"retry reset");
    var d=new CachedDevice{kind="headset",name="Test",deviceKey="a",charging=true,stale=true,lastPercent=45,lastSeen=DateTime.Now.AddHours(-1).ToString("o"),checkedAt=DateTime.Now.ToString("o")};
    var p=PanelReadings.Present(d,"耳机",true);
    Check(p.Charging && !p.Percent.HasValue && p.Detail.Contains("充电中"),"fresh charging only");
    d.checkedAt=d.lastSeen;
    Check(!PanelReadings.Present(d,"耳机",true).Charging,"expired charging");
 }
 static void Main(){
 int ticks=0, scans=0;
 var inventory=new InputInventory(()=>{scans++;return new System.Collections.Generic.List<HidInfo>();},()=>ticks);
 inventory.Read(true);ticks=100;inventory.Read(true);Check(scans==1,"coalesce simultaneous starts");
 ticks=10000;inventory.Read(false);ticks=29999;inventory.Read(false);Check(scans==1,"idle cache");
 ticks=30000;inventory.Read(false);Check(scans==2,"refresh deadline");
 ticks=31500;inventory.Read(true);Check(scans==3,"device arrival");
 ticks=int.MaxValue-100;inventory.Read(true);ticks=int.MinValue+100;inventory.Read(false);Check(scans==4,"clock wrap");
 var a=new BatteryState{Kind="headset",Name="Offline"};
 var b=new BatteryState{Kind="headset",Name="Offline"};
 Check(MonitorSettings.SameOffline(a,b),"skip unchanged disconnected device");
 b.DeviceKey="connected";Check(!MonitorSettings.SameOffline(a,b),"reconnect");
 b.DeviceKey=null;b.Detail="error";Check(!MonitorSettings.SameOffline(a,b),"error transition");
 Check(new MonitorSettings(0).RefreshSeconds==10 && new MonitorSettings(2).RefreshSeconds==15,"check intervals");
 a.Name="耳机";b.Name="Recent name";a.Detail=b.Detail="耳机未连接";
 Check(MonitorSettings.SameOffline(a,b),"cached headset name");
 string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"battery-"+Guid.NewGuid())).FullName;
 var p=new PanelReadings(dir,k=>true);
 string f=Path.Combine(dir,"鼠标电量状态.json");
 string json="{\"devices\":[{\"kind\":\"mouse\",\"deviceKey\":\"A\",\"name\":\"demo\",\"percent\":53,\"charging\":true,\"lastSeen\":\"TIME\"}]}";
 string fresh=json.Replace("TIME",DateTime.Now.AddSeconds(-130).ToString("o"));
 TrayContext.WriteSnapshot(f,fresh);
 var r=p.Read(0);Check(r.Percent==53&&r.Charging&&!r.Stale,"USB cache");
 foreach(string bad in new[]{"{","null","{\"devices\":[null]}",new string('x',65537),fresh.Replace(":53,",":99999999999,"),fresh.Replace(":53,",":\"oops\","),fresh.Replace(":53,",":-1,"),fresh.Replace(":53,",":101,"),fresh.Replace("true","[]")}){
 TrayContext.WriteSnapshot(f,bad);
 Check(PanelReadings.ReadSnapshot(f,"mouse")==null && p.Read(0).Percent==53,"reject invalid and retain good");
 }
 foreach(string t in new[]{DateTime.Now.AddDays(-1).ToString("o"),"bad",DateTime.Now.AddSeconds(-181).ToString("o"),DateTime.Now.AddDays(1).ToString("o")}){
 TrayContext.WriteSnapshot(f,json.Replace("TIME",t));r=p.Read(0);
 Check(r.Stale&&!r.Charging&&r.DeviceKey==null&&r.Percent==53&&r.Band==BatteryBand.Unknown,"expired");
 }
 TrayContext.WriteSnapshot(f,fresh);Check(p.Read(0).Charging&&!File.Exists(f+".tmp"),"recover");
 Check(new PanelReadings(dir,k=>false).Read(0).Stale,"stopped");
 var v=new DeviceView();v.Record(new BatteryState{Kind="mouse",DeviceKey="A",Percent=45,CheckedAt=DateTime.Now.AddMinutes(-4)});Check(v.Stale&&v.Expired,"tray expired");
 v.Record(new BatteryState{Kind="mouse",DeviceKey="B"});Check(!v.DisplayPercent.HasValue,"switch");
 string path=Path.Combine(dir,"alerts.txt");var alerts=new LowBatteryAlerts(path);
 int calls=0;
 Action<int,bool> send=(n,c)=>alerts.Observe(new BatteryState{DeviceKey="demo",Percent=n,Charging=c},s=>{calls++;return true;});
 foreach(int n in new[]{19,19,20,19,8})send(n,true);Check(calls==0,"charging");
 foreach(int n in new[]{20,19,20,24,19,10})send(n,false);Check(calls==1,"hysteresis");
 alerts=new LowBatteryAlerts(path);send(15,false);Check(calls==1,"restart");
 send(9,false);send(5,false);Check(calls==2,"critical");
 alerts=new LowBatteryAlerts(path);send(4,false);Check(calls==2,"critical restart");
 send(25,true);send(7,false);send(17,false);Check(calls==3,"reset and direct critical");
 alerts.Observe(new BatteryState{DeviceKey="other",Percent=2,CheckedAt=DateTime.Now.AddHours(-1)},s=>{calls++;return true;});Check(calls==3,"old alert");
 Compatibility(alerts);
 UpgradeTests.Run(Check,dir);
 File.Delete(f);File.Delete(path);Directory.Delete(dir);
 }
}



