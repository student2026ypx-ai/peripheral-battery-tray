using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using PeripheralBattery;
using System.Web.Script.Serialization;
class UpgradeTests {
 internal static void Run(Action<bool,string> test,string dir){
    int attempts=0;
    var delays=new System.Collections.Generic.List<int>();
    var messages=new System.Collections.Generic.List<string>();
    var timeout=new System.Net.WebException("test",System.Net.WebExceptionStatus.Timeout);
    var request=Releases.WithRetries(()=>{if(++attempts<4)throw timeout;return new byte[]{42};},delays.Add,messages.Add);
    test(attempts==4 && request[0]==42 && delays.SequenceEqual(new[]{2000,4000,8000}),"three delayed retries recover");
    test(messages.Count==3 && messages[2].Contains("3/3") && messages[0].Contains("超时"),"retry reason and count");
    attempts=0;
    try{Releases.WithRetries(()=>{attempts++;throw new EndOfStreamException();},x=>{},m=>{});}catch(EndOfStreamException){}
    test(attempts==4,"truncated stream retry cap");
    attempts=0;
    try{Releases.WithRetries(()=>{attempts++;throw new InvalidDataException();},x=>{},m=>{});}catch(InvalidDataException){}
    test(attempts==1,"no retry for integrity failure");
    test(!Releases.Transient(new UnauthorizedAccessException()) && !Releases.Transient(new System.Net.WebException("test",System.Net.WebExceptionStatus.TrustFailure)),"no retry for permission or certificate failure");
    test(Releases.Progress(0,500)==0 && Releases.Progress(123,500)==24 && Releases.Progress(500,500)==100,"progress values");
    test(Releases.RetryMinutes(timeout)==15 && Releases.RetryMinutes(new InvalidDataException())==60,"retry policy");
    var now=DateTime.UtcNow;
    var plan=new Preferences{Daily=true,LastCheck=now.Ticks};
    Releases.SetRetry(now.AddMinutes(15),dir);
    var when=Releases.ReadRetry(dir);
    test(when==now.AddMinutes(15) && !Releases.ShouldCheck(plan,when,now.AddMinutes(14)) && Releases.ShouldCheck(plan,when,now.AddMinutes(15)),"persisted recheck overrides daily check");
    plan.Daily=false;
    test(!Releases.ShouldCheck(plan,when,now.AddHours(1)),"respect disabled schedule");
    Releases.SetRetry(DateTime.MinValue,dir);
    test(Releases.ReadRetry(dir)==DateTime.MinValue,"reset retry");
    File.Delete(Path.Combine(dir,"更新复查.txt"));
    Releases.Log("test event",dir);
    test(File.ReadAllText(Path.Combine(dir,"更新日志.txt")).Contains("test event"),"write diagnostic log");
    File.Delete(Path.Combine(dir,"更新日志.txt"));
    bool refused=false;
    try{Releases.FindPrevious(dir);}catch(InvalidDataException){refused=true;}
    test(refused,"reject missing backup");
    string damaged=Directory.CreateDirectory(Path.Combine(dir,".update-abc","backup")).FullName;
    File.WriteAllText(Path.Combine(damaged,"键鼠电量.exe"),"corrupt");
    refused=false;
    try{Releases.FindPrevious(dir);}catch(InvalidDataException){refused=true;}
    test(refused,"reject corrupt backup");
    File.Delete(Path.Combine(damaged,"键鼠电量.exe"));Directory.Delete(damaged);Directory.Delete(Path.GetDirectoryName(damaged));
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
    Releases.Extract(data,Releases.Hash(data),new Version(2,0,2,0),from);
    test(Directory.GetFiles(from).Length==6 && !File.Exists(Path.Combine(dir,"forbidden")),"verified local zip with allowed files only");
    foreach(string f in files)File.Delete(Path.Combine(from,f));
    File.Delete(zip);Directory.Delete(from);
 }
}


