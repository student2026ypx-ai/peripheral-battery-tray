using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace PeripheralBattery {
    internal static partial class Releases {
        static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
        static readonly object logLock=new object();
        internal static volatile int Percent=-1;
        internal static string VersionLabel {get{return Local.ToString(3);}}
        static string LogFile(string root){return Path.Combine(root,"更新日志.txt");}
        internal static void Log(string msg,string directory=null){
            lock(logLock){
                try{
                    string file=LogFile(directory??Root);
                    if(File.Exists(file) && new FileInfo(file).Length>262144){
                        File.Copy(file,file+".old",true);File.WriteAllText(file,"",Encoding.UTF8);
                    }
                    File.AppendAllText(file,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  "+msg+Environment.NewLine,Encoding.UTF8);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        internal static void ShowLog(){
            string file=LogFile(Root);
            if(!File.Exists(file)){MessageBox.Show("还没有更新记录。","更新日志");return;}
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+file+"\""){UseShellExecute=false});
        }
        internal static bool Transient(Exception e){
            var web=e as WebException;
            if(web!=null){
                var resp=web.Response as HttpWebResponse;
                if(resp!=null){int code=(int)resp.StatusCode;return code==408 || (code>=500 && code<=599);}
                return web.Status==WebExceptionStatus.Timeout || web.Status==WebExceptionStatus.ConnectFailure ||
                    web.Status==WebExceptionStatus.NameResolutionFailure || web.Status==WebExceptionStatus.ProxyNameResolutionFailure ||
                    web.Status==WebExceptionStatus.ReceiveFailure || web.Status==WebExceptionStatus.SendFailure ||
                    web.Status==WebExceptionStatus.ConnectionClosed || web.Status==WebExceptionStatus.KeepAliveFailure;
            }
            return e is EndOfStreamException || e is IOException && e.InnerException is System.Net.Sockets.SocketException;
        }
        internal static string Reason(Exception e){
            var web=e as WebException;
            if(web!=null){
                var resp=web.Response as HttpWebResponse;
                if(resp!=null)return "GitHub 返回 HTTP "+(int)resp.StatusCode;
                if(web.Status==WebExceptionStatus.Timeout)return "网络超时";
                if(web.Status==WebExceptionStatus.NameResolutionFailure)return "无法解析 GitHub 域名";
                if(web.Status==WebExceptionStatus.TrustFailure || web.Status==WebExceptionStatus.SecureChannelFailure)return "安全连接验证失败";
                return "网络连接失败（"+web.Status+"）";
            }
            if(e is UnauthorizedAccessException)return "目录没有写入权限";
            if(e is EndOfStreamException)return "下载中断，文件长度不符";
            if(e is InvalidDataException)return e.Message.Length<48?e.Message:"更新包格式错误";
            if(e is IOException)return "文件被占用或写入失败（"+(e.HResult&65535)+"）";
            return "操作失败（"+e.GetType().Name+"）";
        }
        internal static byte[] WithRetries(Func<byte[]> request,Action<int> wait,Action<string> notify){
            for(int i=0;;i++){
                try{return request();}
                catch(Exception ex){
                    bool again=Transient(ex) && i<3;
                    string why=Reason(ex);
                    var web=ex as WebException;
                    if(web!=null && web.Response!=null)web.Response.Close();
                    if(!again)throw;
                    int seconds=2<<i;
                    notify(why+"，"+seconds+" 秒后重试（"+(i+1)+"/3）");
                    wait(seconds*1000);
                }
            }
        }
        static byte[] RequestBytes(string url,int limit,bool package){
            return WithRetries(delegate{
                Percent=package?0:-1;
                Status=package?"正在下载安装包":"正在检查 GitHub 发布记录…";
                var bytes=Fetch(url,limit,package);
                if(package && bytes.Length!=limit)throw new EndOfStreamException();
                return bytes;
            },System.Threading.Thread.Sleep,msg=>{Percent=-1;Status=msg;Log(msg);});
        }
        internal static int Progress(long received,int total){return (int)Math.Min(100,100L*received/total);}
        static string RetryFile(string dir){return Path.Combine(dir,"更新复查.txt");}
        internal static DateTime ReadRetry(string dir){
            try{
                long ticks;
                string file=RetryFile(dir);
                if(File.Exists(file) && new FileInfo(file).Length<64 && long.TryParse(File.ReadAllText(file),out ticks) &&
                   ticks>0 && ticks<=DateTime.UtcNow.AddDays(1).Ticks)return new DateTime(ticks,DateTimeKind.Utc);
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return DateTime.MinValue;
        }
        internal static void SetRetry(DateTime at,string dir=null){
            if(dir==null)retry=at;
            try{TrayContext.WriteSnapshot(RetryFile(dir??Root),at.Ticks.ToString());}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static bool ShouldCheck(Preferences p,DateTime when,DateTime now){
            return p.Daily && (when==DateTime.MinValue?p.Due:now>=when);
        }
        internal static int RetryMinutes(Exception e){return Transient(e)?15:60;}
        static void Failure(string stage,Exception e){
            Percent=-1;
            string msg=stage+"失败："+Reason(e);
            if(Preferences.Current.Daily){
                int mins=RetryMinutes(e);
                SetRetry(DateTime.UtcNow.AddMinutes(mins));msg+="，"+mins+" 分钟后复查";
            }
            Status=msg;Log(msg);
        }
        // v2.0 had no backup manifest. Trust only the exact six files from the published release.
        static readonly string[] PreviousHashes={
            "1F9D07A1C7C008B11B1AF2181CE11D145CEA14DE064C6BD672B698F1B110948B",
            "CDAB75581924256B39831514AA4CFC65212EC6C3C79ADED4FE4F5E45341F3913",
            "85C28108DA79BE8F29B28DC8698E1BD915AC5837D0E12E3D040618EB8CD0448B",
            "517F998F9414DF53D06E6E00EE9C846D20C0C69FE32D5A5F3516E6730BF67E38",
            "C9BD34E4ED031FDE0543D4A643AA90B34230A972BA29A4BFE9C50808228A73D7",
            "ABF2C4B8A39B9CCD3E15206B02F4EE2278D2135EC0679FE7E4A32B0636759FE2"
        };
        internal static void VerifyPrevious(string source,string output){
            for(int i=0;i<Files.Length;i++){
                string path=Path.Combine(source,Files[i]);
                if(!File.Exists(path) || new FileInfo(path).Length>8388608)throw new InvalidDataException("备份不完整");
                byte[] bytes=File.ReadAllBytes(path);
                if(!String.Equals(Hash(bytes),PreviousHashes[i],StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("备份校验失败");
                if(output!=null)File.WriteAllBytes(Path.Combine(output,Files[i]),bytes);
            }
        }
        internal static string FindPrevious(string root){
            foreach(var folder in new DirectoryInfo(root).GetDirectories(".update-*").OrderByDescending(f=>f.LastWriteTimeUtc)){
                string backup=Path.Combine(folder.FullName,"backup");
                if(!Directory.Exists(backup))continue;
                try{VerifyPrevious(backup,null);return backup;}
                catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
            }
            throw new InvalidDataException("没有完整且校验通过的 v2.0 正式版备份");
        }
        internal static string StagePrevious(string root){
            string backup=FindPrevious(root);
            var dir=Directory.CreateDirectory(Path.Combine(root,".update-"+Guid.NewGuid().ToString("N")));
            var source=Directory.CreateDirectory(Path.Combine(dir.FullName,"previous"));
            VerifyPrevious(backup,source.FullName);
            return dir.FullName;
        }
        internal static async void Rollback(){
            if(Busy)return;
            if(!MonitorHost.Current.CanInstall){Status="请先退出独立监测程序";return;}
            if(MessageBox.Show("回退到 v2.0 正式版并重启？保留设备设置，关闭自动安装以免再次升级。","回退确认",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            Busy=true;Status="正在验证 v2.0 备份…";
            try{
                string dir=await Task.Run(()=>StagePrevious(Root));
                if(!MonitorHost.Current.CanInstall)throw new IOException();
                var p=Preferences.Current;
                if(p.AutoInstall){p.AutoInstall=false;try{p.Save();}catch{p.AutoInstall=true;throw;}}
                SetRetry(DateTime.MinValue);
                LaunchHelper(dir,"--restore-release previous 2.0.0.0");
            }catch(Exception e){Status="回退失败："+Reason(e);Log(Status);Busy=false;}
        }
        static void LaunchHelper(string dir,string command){
            string helper=Path.Combine(dir,"apply.exe");
            File.Copy(Application.ExecutablePath,helper);
            string[] parts=command.Split(' ');
            string args=parts[0]+" "+Process.GetCurrentProcess().Id+" "+parts[1]+" "+parts[2];
            using(var job=Process.Start(new ProcessStartInfo(helper,args){UseShellExecute=false,WorkingDirectory=dir})){
                if(job==null)throw new IOException();
            }
            MonitorHost.Current.Shutdown();
        }
    }
}

