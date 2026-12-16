using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using PeripheralBattery;
using System.Web.Script.Serialization;
class UpgradeTests {
 internal static void Run(Action<bool,string> test,string dir){
    string path=Path.Combine(dir,"testprefs.json");
    var prefs=Preferences.Load(path);
    test(prefs.Enabled==7 && prefs.Alerts==7 && !prefs.Preview && !prefs.AutoInstall && prefs.Due,"defaults");
    prefs.Enabled=5;prefs.Alerts=2;prefs.LastCheck=DateTime.UtcNow.Ticks;
    File.WriteAllText(path,new JavaScriptSerializer().Serialize(prefs));
    prefs=Preferences.Load(path);
    test(!prefs.Monitors(1) && prefs.Warns(1) && !prefs.Due,"prefs persisted");
    File.WriteAllText(path,"{\"Enabled\":0}");
    test(Preferences.Load(path).Enabled==7,"reject invisible configuration");
    File.Delete(path);
    string hash=new string('a',64);
    var candidate=new Releases.Release{tag_name="v2.1",assets=new[]{new Releases.Asset{name="PeripheralBatteryTray-v2.1-Windows-x64.zip",digest="sha256:"+hash,size=3000,browser_download_url=Releases.Web+"/download/v2.1/PeripheralBatteryTray-v2.1-Windows-x64.zip"}}};
    Func<string> json=()=>new JavaScriptSerializer().Serialize(new[]{candidate});
    test(Releases.Select(json(),false).Version==new Version(2,1,0,0),"stable");
    candidate.prerelease=true;
    test(Releases.Select(json(),false)==null && Releases.Select(json(),true)!=null,"preview opt in");
    candidate.draft=true;
    test(Releases.Select(json(),true)==null,"reject draft");
    candidate.draft=false;
    test(Releases.Select(json().Replace("v2.1","v1.19"),true)==null && Releases.Select(json().Replace("v2.1","v2.0"),true)==null,"no downgrade");
    test(Releases.Select(json().Replace("github.com","example.org"),true)==null,"reject other host");
    test(Releases.Select(json().Replace("sha256:",""),true)==null,"reject missing digest");
    var files=new[]{"键鼠电量.exe","键盘电量.exe","鼠标电量.exe","耳机电量.exe","使用说明.txt","兼容清单.md"};
    string from=Directory.CreateDirectory(Path.Combine(dir,"new")).FullName;
    string to=Directory.CreateDirectory(Path.Combine(dir,"installed")).FullName;
    string backup=Path.Combine(dir,"backup");
    foreach(string f in files){File.WriteAllText(Path.Combine(from,f),"new");File.WriteAllText(Path.Combine(to,f),"old");}
    try{Releases.ReplaceFiles(to,from,backup,()=>{throw new IOException();});}catch(IOException){}
    test(files.All(f=>File.ReadAllText(Path.Combine(to,f))=="old"),"rollback after start failure");
    foreach(string f in files)File.WriteAllText(Path.Combine(from,f),"new");
    Releases.ReplaceFiles(to,from,backup,()=>{});
    test(files.All(f=>File.ReadAllText(Path.Combine(to,f))=="new" && File.ReadAllText(Path.Combine(backup,f))=="old"),"replace with backup");
    foreach(string f in files){File.Delete(Path.Combine(to,f));File.Delete(Path.Combine(backup,f));}
    Directory.Delete(backup);Directory.Delete(to);
    byte[] data=new byte[]{1,2,3};bool failed=false;
    try{Releases.Extract(data,hash,new Version(2,0),from);}catch(InvalidDataException){failed=true;}
    test(failed,"digest mismatch");
    string zip=Path.Combine(dir,"test.zip");
    using(var archive=ZipFile.Open(zip,ZipArchiveMode.Create)){
        foreach(string f in files)archive.CreateEntryFromFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,f),"键鼠耳机电量/"+f);
        archive.CreateEntry("../forbidden");
    }
    data=File.ReadAllBytes(zip);
    Releases.Extract(data,Releases.Hash(data),new Version(2,0,0,0),from);
    test(Directory.GetFiles(from).Length==6 && !File.Exists(Path.Combine(dir,"forbidden")),"verified local zip with allowed files only");
    foreach(string f in files)File.Delete(Path.Combine(from,f));
    File.Delete(zip);Directory.Delete(from);
 }
}
