using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PeripheralBattery {
    internal static class Releases {
        const string Repo="student2026ypx-ai/peripheral-battery-tray";
        internal const string Web="https://github.com/"+Repo+"/releases";
        const string Api="https://api.github.com/repos/"+Repo+"/releases?per_page=30";
        static readonly string[] Files={"键鼠电量.exe","鼠标电量.exe","键盘电量.exe","耳机电量.exe","使用说明.txt","兼容清单.md"};
        static readonly Version Local=typeof(Releases).Assembly.GetName().Version;
        internal sealed class Asset {public string name{get;set;} public string digest{get;set;} public string browser_download_url{get;set;} public int size{get;set;}}
        internal sealed class Release {public string tag_name{get;set;} public bool draft{get;set;} public bool prerelease{get;set;} public Asset[] assets{get;set;}}
        internal sealed class Candidate {internal Version Version;internal string Tag,Hash,Url;internal int Size;}
        internal static Candidate Select(string json,bool preview){
            Candidate best=null;
            var list=new JavaScriptSerializer{MaxJsonLength=4194304}.Deserialize<Release[]>(json);
            if(list==null)throw new InvalidDataException();
            foreach(var r in list){
                if(r==null || r.draft || (!preview && r.prerelease) || !Regex.IsMatch(r.tag_name??"",@"^v\d{1,4}\.\d{1,4}(\.\d{1,4})?$"))continue;
                Version v;
                if(!Version.TryParse(r.tag_name.Substring(1),out v))continue;
                v=new Version(v.Major,v.Minor,Math.Max(0,v.Build),0);
                if(v<=Local || (best!=null && v<=best.Version))continue;
                string name="PeripheralBatteryTray-"+r.tag_name+"-Windows-x64.zip";
                string url=Web+"/download/"+r.tag_name+"/"+name;
                var a=(r.assets??new Asset[0]).FirstOrDefault(x=>x!=null && x.name==name && x.browser_download_url==url);
                if(a==null || a.size<=0 || a.size>16777216 || !Regex.IsMatch(a.digest??"",@"^sha256:[a-fA-F0-9]{64}$"))continue;
                best=new Candidate{Tag=r.tag_name,Version=v,Hash=a.digest.Substring(7),Size=a.size,Url=url};
            }
            return best;
        }
        static byte[] Fetch(string url,int limit){
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            for(int i=0;i<5;i++){
                var uri=new Uri(url);
                if(uri.Scheme!="https" || !uri.IsDefaultPort || !(uri.Host=="api.github.com" || uri.Host=="github.com" || uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("下载来源异常");
                var req=(HttpWebRequest)WebRequest.Create(uri);
                req.UserAgent="PeripheralBatteryTray/2.0";req.Timeout=18000;req.ReadWriteTimeout=15000;req.AllowAutoRedirect=false;
                using(var resp=(HttpWebResponse)req.GetResponse()){
                    if((int)resp.StatusCode>=300 && (int)resp.StatusCode<400){url=new Uri(uri,resp.Headers["Location"]).AbsoluteUri;continue;}
                    if(resp.StatusCode!=HttpStatusCode.OK || resp.ContentLength>limit)throw new InvalidDataException();
                    using(var stream=resp.GetResponseStream())using(var mem=new MemoryStream()){
                        byte[] buf=new byte[32768];int n;
                        while((n=stream.Read(buf,0,buf.Length))>0){
                            if(mem.Length+n>limit)throw new InvalidDataException();
                            mem.Write(buf,0,n);
                        }
                        return mem.ToArray();
                    }
                }
            }
            throw new InvalidDataException();
        }
        internal static Candidate Query(bool preview){return Select(System.Text.Encoding.UTF8.GetString(Fetch(Api,4194304)),preview);}
        static readonly Timer schedule=new Timer{Interval=30000};
        static DateTime retry;
        static Candidate next;
        internal static string Status="更新检查";
        internal static bool Busy;
        internal static bool Available {get{return next!=null;}}
        internal static void Reset(){next=null;Status="更新渠道已切换";}
        internal static void Start(){
            schedule.Tick+=delegate{schedule.Interval=1800000;if(Preferences.Current.Due && DateTime.UtcNow>=retry)Check(false);};
            schedule.Start();
        }
        internal static async void Check(bool manual){
            if(Busy)return;
            Busy=true;next=null;Status="正在检查 GitHub 发布记录…";
            var p=Preferences.Current;
            try{
                bool preview=p.Preview;
                next=await Task.Run(()=>Query(preview));
                p.LastCheck=DateTime.UtcNow.Ticks;p.Save();
                Status=next==null?"未发现更高的可用版本":"发现新版本  "+next.Tag;
            }catch(Exception){retry=DateTime.UtcNow.AddHours(2);Status="检查失败，请检查网络或设置目录权限后重试";next=null;}
            finally{Busy=false;}
            if(next!=null && !manual){
                if(p.AutoInstall && MonitorHost.Current.CanInstall)Install(false);
                else if(MessageBox.Show("发现 "+next.Tag+"，是否下载并安装？工具将自动重启。","键鼠电量",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)Install(false);
            }
        }
        internal static string Hash(byte[] data){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
        }
        internal static void Extract(byte[] data,string hash,Version expected,string folder){
            if(!String.Equals(hash,Hash(data),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("SHA-256 不匹配");
            using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
                if(zip.Entries.Count>12)throw new InvalidDataException();
                foreach(string file in Files){
                    var e=zip.Entries.SingleOrDefault(x=>x.FullName=="键鼠耳机电量/"+file || x.FullName==file);
                    if(e==null || e.Length<=0 || e.Length>8388608)throw new InvalidDataException("更新包不完整");
                    string path=Path.Combine(folder,file);
                    using(var src=e.Open())using(var dst=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
                        byte[] buf=new byte[32768];int n;
                        while((n=src.Read(buf,0,buf.Length))>0){if(dst.Length+n>e.Length)throw new InvalidDataException();dst.Write(buf,0,n);}
                        if(dst.Length!=e.Length)throw new InvalidDataException();
                    }
                    if(file.EndsWith(".exe")){
                        var ver=FileVersionInfo.GetVersionInfo(path);
                        if(ver.ProductName!="键鼠电量" || new Version(ver.FileVersion)!=expected || ver.OriginalFilename!=file)throw new InvalidDataException("版本或产品不匹配");
                        System.Reflection.AssemblyName.GetAssemblyName(path);
                    }
                }
            }
        }
        internal static async void Install(bool ask){
            if(Busy || next==null)return;
            if(!MonitorHost.Current.CanInstall){Status="请退出独立监测程序，再用主程序更新";return;}
            if(ask && MessageBox.Show("安装 "+next.Tag+" 后将自动重启工具，保留设备设置。是否继续？","更新确认",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            Busy=true;Status="正在下载并验证更新包…";
            try{
                var item=next;
                string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".update-"+Guid.NewGuid().ToString("N"));
                await Task.Run(()=>{
                    var data=Fetch(item.Url,item.Size);
                    if(data.Length!=item.Size)throw new InvalidDataException();
                    Directory.CreateDirectory(dir);
                    Extract(data,item.Hash,item.Version,dir);
                    File.WriteAllBytes(Path.Combine(dir,"release.zip"),data);
                });
                if(!MonitorHost.Current.CanInstall)throw new IOException();
                string helper=Path.Combine(dir,"apply.exe");
                File.Copy(Application.ExecutablePath,helper);
                var job=Process.Start(new ProcessStartInfo(helper,"--apply-release "+Process.GetCurrentProcess().Id+" "+item.Hash+" "+item.Version){UseShellExecute=false,WorkingDirectory=dir});
                if(job==null)throw new IOException();
                MonitorHost.Current.Shutdown();
            }catch(Exception){Status="更新未完成，请检查网络、校验值和目录权限";Busy=false;}
        }
        internal static void ReplaceFiles(string target,string source,string backup,Action verify){
            Directory.CreateDirectory(backup);
            var done=new List<string>();
            try{
                foreach(string f in Files){
                    string path=Path.Combine(target,f);
                    if(File.Exists(path))File.Replace(Path.Combine(source,f),path,Path.Combine(backup,f));
                    else File.Move(Path.Combine(source,f),path);
                    done.Add(f);
                }
                verify();
            }catch{
                done.Reverse();
                foreach(string f in done){
                    string old=Path.Combine(backup,f),path=Path.Combine(target,f);
                    if(File.Exists(old))File.Copy(old,path,true);else File.Delete(path);
                }
                throw;
            }
        }
        static Process Launch(string root){
            return Process.Start(new ProcessStartInfo(Path.Combine(root,Files[0]),"--startup"){UseShellExecute=false,WorkingDirectory=root});
        }
        internal static int Apply(string[] args){
            var dir=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            if(!Regex.IsMatch(dir.Name,@"^\.update-[0-9a-f]{32}$") || Path.GetFileName(Application.ExecutablePath)!="apply.exe")return 2;
            string root=dir.Parent.FullName;
            try{
                int pid=int.Parse(args[1]);
                try{using(var old=Process.GetProcessById(pid)){if(!old.WaitForExit(20000))throw new IOException();}}catch(ArgumentException){}
                var version=new Version(args[3]);if(version<=Local)throw new InvalidDataException();
                string clean=Directory.CreateDirectory(Path.Combine(dir.FullName,"verified")).FullName;
                Extract(File.ReadAllBytes(Path.Combine(dir.FullName,"release.zip")),args[2],version,clean);
                if(PanelReadings.Kinds.Any(BatteryRefresh.IsRunning))throw new IOException();
                ReplaceFiles(root,clean,Path.Combine(dir.FullName,"backup"),delegate{
                    using(var app=Launch(root)){
                        if(app.WaitForExit(4500))throw new IOException();
                        if(!PanelReadings.Kinds.Any(BatteryRefresh.IsRunning)){
                            app.Kill();app.WaitForExit();throw new IOException();
                        }
                    }
                });
                return 0;
            }catch(Exception){
                try{if(!PanelReadings.Kinds.Any(BatteryRefresh.IsRunning))Launch(root);}catch{}
                MessageBox.Show("更新失败，请检查程序目录和备份文件。","键鼠电量");
                return 1;
            }
        }
    }
}


