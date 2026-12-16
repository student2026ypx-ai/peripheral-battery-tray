using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;

namespace PeripheralBattery {
    sealed class Switch : CheckBox {
        internal Switch(){AutoSize=false;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            int h=Height-4, w=Width-4;
            using(var path=TrayDrawing.RoundedRect(2,2,w,h,h/2f))
            using(var b=new SolidBrush(!Enabled?Color.FromArgb(217,224,230):Checked?SettingsWindow.Blue:Color.FromArgb(151,167,185)))
                g.FillPath(b,path);
            g.FillEllipse(Brushes.White,Checked?Width-h+1:5,5,h-6,h-6);
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,ClientRectangle);
        }
    }
    internal sealed class SettingsWindow : Form {
        internal static readonly Color Blue=Color.FromArgb(37,91,209);
        static readonly Color Ink=Color.FromArgb(24,40,64),Muted=Color.FromArgb(84,103,128),Paper=Color.FromArgb(244,247,251);
        static SettingsWindow current;
        internal static void Open(int page){
            if(current==null || current.IsDisposed)current=new SettingsWindow();
            current.Page(page);current.Show();current.WindowState=FormWindowState.Normal;current.Activate();current.BringToFront();
        }
        readonly float scale;
        readonly List<Font> fonts=new List<Font>();
        readonly Panel[] pages=new Panel[3];
        readonly Button[] nav=new Button[3], refresh=new Button[3];
        readonly Label[] names=new Label[3],details=new Label[3],levels=new Label[3];
        readonly Switch[] monitors=new Switch[3],alerts=new Switch[3];
        readonly Timer clock=new Timer{Interval=1500};
        readonly PanelReadings readings=new PanelReadings(AppDomain.CurrentDomain.BaseDirectory,BatteryRefresh.IsRunning);
        readonly Preferences prefs=Preferences.Current;
        readonly MonitorHost host=MonitorHost.Current;
        Switch startup,daily,preview,auto;
        Label status,checkedTime;
        Button check,install,rollback;
        Panel progress,filled;
        bool syncing;
        int selected;
        int P(int x){return (int)Math.Round(x*scale);}
        Rectangle Box(int x,int y,int w,int h){return new Rectangle(P(x),P(y),P(w),P(h));}
        Font Face(int size,bool strong,string font="Microsoft YaHei UI"){
            var f=new Font(font,P(size),strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);fonts.Add(f);return f;
        }
        Label TextAt(Control c,string text,int x,int y,int w,int h,int size,bool bold,Color color){
            var l=new Label{Bounds=Box(x,y,w,h),Text=text,ForeColor=color,Font=Face(size,bold),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false};
            c.Controls.Add(l);return l;
        }
        Button ActionAt(Control c,string label,int x,int y,int w,int h,Action click,bool primary=false){
            var b=new Button{Text=label,Bounds=Box(x,y,w,h),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,BackColor=primary?Blue:Color.FromArgb(232,239,253),ForeColor=primary?Color.White:Blue,Font=Face(13,true)};
            b.FlatAppearance.BorderSize=0;Round(b,8);c.Controls.Add(b);b.Click+=delegate{Safe(click);};return b;
        }
        void Round(Control c,int r){using(var p=TrayDrawing.RoundedRect(0,0,c.Width,c.Height,P(r)))c.Region=new Region(p);}
        void Safe(Action fn){
            try{fn();}catch(Exception ex){MessageBox.Show(this,ex.Message,"操作未完成",MessageBoxButtons.OK,MessageBoxIcon.Information);}
            Sync();
        }
        Switch Toggle(Control c,string name,int x,int y,Action<bool> change){
            var t=new Switch{AccessibleName=name,Bounds=Box(x,y,44,26)};
            c.Controls.Add(t);t.CheckedChanged+=delegate{if(!syncing)Safe(()=>change(t.Checked));};return t;
        }
        Panel Card(Control c,int y,int h){
            var p=new Panel{Bounds=Box(28,y,520,h),BackColor=Color.White};Round(p,13);c.Controls.Add(p);return p;
        }
        Switch Row(Control c,int y,string title,string sub,Action<bool> change){
            var card=Card(c,y,78);
            TextAt(card,title,18,10,410,26,15,true,Ink);TextAt(card,sub,18,37,425,26,12,false,Muted);
            return Toggle(card,title,456,26,change);
        }
        void Save(Action change){
            int enabled=prefs.Enabled,notify=prefs.Alerts;bool d=prefs.Daily,p=prefs.Preview,a=prefs.AutoInstall;long last=prefs.LastCheck;
            try{change();prefs.Save();}
            catch{prefs.Enabled=enabled;prefs.Alerts=notify;prefs.Daily=d;prefs.Preview=p;prefs.AutoInstall=a;prefs.LastCheck=last;throw;}
        }
        void Manage(int i,bool on){
            if(!host.Full)throw new InvalidOperationException("请通过键鼠电量.exe 管理全部设备。");
            if(!on && !host.Owns(i))throw new InvalidOperationException("请先退出单独运行的设备程序。");
            if(!on && (prefs.Enabled==(1<<i) || Array.FindAll(new[]{0,1,2},host.Owns).Length<2))
                throw new InvalidOperationException("请至少保留一项监测。需要全部关闭时，右键图标选择“退出全部”。");
            if(on)host.Add(i);
            try{Save(()=>prefs.Enabled=on?prefs.Enabled|(1<<i):prefs.Enabled&~(1<<i));}
            catch{if(on && host.Owns(i))host.Stop(i);throw;}
            if(!on)host.Stop(i);
        }
        internal SettingsWindow(){
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            using(var g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((area.Width-36)/752f,(area.Height-82)/528f));
            AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(P(752),P(528));BackColor=Paper;Text="键鼠电量  ·  设置";
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;ShowIcon=false;
            var side=new Panel{BackColor=Color.FromArgb(23,39,67),Bounds=Box(0,0,176,528)};Controls.Add(side);
            var brand=new Panel{Bounds=Box(18,26,34,34),BackColor=Blue};Round(brand,9);side.Controls.Add(brand);
            brand.Paint+=delegate(object sender,PaintEventArgs e){e.Graphics.ScaleTransform(scale,scale);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                e.Graphics.FillPolygon(Brushes.White,new[]{new Point(19,5),new Point(9,19),new Point(16,19),new Point(14,29),new Point(25,14),new Point(18,14)});};
            TextAt(side,"键鼠电量",60,23,110,40,18,true,Color.White);
            string[] titles={"设备管理","通用设置","软件更新"};
            string[] subtitles={"按类别管理设备监测，修改后立即生效。","设置登录启动和各类设备的低电提醒。","从项目的 GitHub 发布页检查 Windows x64 安装包。"};
            for(int i=0;i<3;i++){
                int n=i;
                nav[i]=ActionAt(side,titles[i],14,98+52*i,148,42,()=>Page(n));
                nav[i].Font=Face(15,true);
                var page=pages[i]=new Panel{Bounds=Box(176,0,576,528),BackColor=Paper};Controls.Add(page);
                TextAt(page,titles[i],28,18,480,42,24,true,Ink);
                TextAt(page,subtitles[i],29,60,519,26,13,false,Muted);
            }
            TextAt(side,"Windows  x64",22,446,149,25,12,false,Color.FromArgb(162,183,212));
            TextAt(side,"版本  "+Releases.VersionLabel,22,471,139,26,14,true,Color.White);
            for(int i=0;i<3;i++){
                int n=i;string label=PanelReadings.Labels[i];
                var card=Card(pages[0],100+i*130,118);
                TextAt(card,label,18,10,100,24,13,true,Blue);
                names[i]=TextAt(card,"",18,36,331,32,17,true,Ink);
                details[i]=TextAt(card,"",18,72,325,28,12,false,Muted);
                levels[i]=TextAt(card,"",342,28,90,43,24,true,Ink);levels[i].TextAlign=ContentAlignment.MiddleRight;
                monitors[i]=Toggle(card,label+"监测",456,14,v=>Manage(n,v));
                refresh[i]=ActionAt(card,"刷新",438,70,62,30,()=>BatteryRefresh.Request(PanelReadings.Kinds[n]));
            }
            TextAt(pages[0],"关闭监测会移除对应图标，并停止查询该类设备。",30,489,510,26,12,false,Muted);
            startup=Row(pages[1],100,"登录后自动启动","登录 Windows 时自动显示已启用的设备。",v=>{Startup.Enabled=v;startupValue=Startup.Enabled;});
            TextAt(pages[1],"低电提醒",29,189,250,30,15,true,Ink);
            for(int i=0;i<3;i++){
                int n=i;
                alerts[i]=Row(pages[1],228+i*88,PanelReadings.Labels[i],"电量低于 20% 和 10% 时提醒，充电时静音。",v=>Save(()=>prefs.Alerts=v?prefs.Alerts|(1<<n):prefs.Alerts&~(1<<n)));
            }
            var info=Card(pages[2],100,121);
            status=TextAt(info,"",18,6,485,30,14,true,Ink);
            checkedTime=TextAt(info,"",18,39,480,24,12,false,Muted);
            check=ActionAt(info,"检查更新",15,76,91,33,()=>Releases.Check(true),true);
            install=ActionAt(info,"下载并安装",112,76,103,33,()=>Releases.Install(true));
            ActionAt(info,"发布记录",418,76,88,33,()=>Process.Start(Releases.Web));
            rollback=ActionAt(info,"回退版本",221,76,92,33,Releases.Rollback);
            ActionAt(info,"更新日志",319,76,93,33,Releases.ShowLog);
            progress=new Panel{Bounds=Box(18,63,484,6),BackColor=Color.FromArgb(224,232,247),Visible=false,AccessibleName="更新下载进度"};
            filled=new Panel{BackColor=Blue,Bounds=Box(0,0,0,6)};
            progress.Controls.Add(filled);
            info.Controls.Add(progress);
            daily=Row(pages[2],235,"每天检查更新","只在程序运行时检查。关闭后仍可手动检查。",v=>Save(()=>{prefs.Daily=v;if(!v)prefs.AutoInstall=false;}));
            preview=Row(pages[2],323,"接收预览版","包含仍在测试的版本。切换后请重新检查更新。",v=>{Save(()=>{prefs.Preview=v;prefs.LastCheck=0;});Releases.Reset();});
            auto=Row(pages[2],411,"自动安装","下载并校验新版后自动重启本工具。关闭时先询问。",v=>Save(()=>prefs.AutoInstall=v));
            if(host!=null && !host.Full)Text="键鼠电量 · 独立模式，请用主程序管理设备和更新";
            Activated+=delegate{startupValue=Startup.Enabled;Sync();};
            clock.Tick+=delegate{Sync();};clock.Start();Page(0);
        }
        bool startupValue;
        internal void Page(int n){
            selected=n;
            for(int i=0;i<3;i++){pages[i].Visible=i==n;nav[i].BackColor=i==n?Blue:Color.FromArgb(23,39,67);nav[i].ForeColor=i==n?Color.White:Color.FromArgb(192,207,229);}
            Sync();
        }
        void Sync(){
            if(syncing || IsDisposed)return;
            syncing=true;
            try{
                for(int i=0;i<3;i++){
                    alerts[i].Checked=prefs.Warns(i);
                    if(selected!=0)continue;
                    bool running=BatteryRefresh.IsRunning(PanelReadings.Kinds[i]);
                    var row=readings.Read(i);
                    names[i].Text=row.Name;details[i].Text=running?row.Detail:"监测已关闭";
                    levels[i].Text=running && row.Percent.HasValue?row.Percent+"%":"—";
                    levels[i].ForeColor=row.Band==BatteryBand.Green?Color.FromArgb(6,133,101):row.Band==BatteryBand.Red?Color.Firebrick:row.Band==BatteryBand.Yellow?Color.DarkGoldenrod:Muted;
                    monitors[i].Checked=running;monitors[i].Enabled=host!=null && host.Full && (!running||host.Owns(i));
                    refresh[i].Enabled=running;
                }
                startup.Checked=startupValue;daily.Checked=prefs.Daily;preview.Checked=prefs.Preview;auto.Checked=prefs.AutoInstall;
                bool main=host!=null && host.Full;
                auto.Enabled=main && prefs.Daily && !Releases.Busy;daily.Enabled=preview.Enabled=check.Enabled=main && !Releases.Busy;
                for(int i=0;i<3;i++)alerts[i].Enabled=main;
                status.Text=main?Releases.Status:"请打开键鼠电量.exe 管理更新";
                checkedTime.Text= "当前版本  "+Releases.VersionLabel+"    ·    "+(prefs.LastCheck==0?"尚未成功检查":"上次检查  "+new DateTime(prefs.LastCheck,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
                int pct=Releases.Percent;
                progress.Visible=pct>=0;
                filled.Width=(int)Math.Round(progress.Width*Math.Max(0,pct)/100.0);
                progress.AccessibleDescription=pct>=0?pct+"%":"";
                if(pct>=0)status.Text+="  "+pct+"%";
                check.BackColor=check.Enabled?Blue:Color.FromArgb(232,239,253);
                rollback.Enabled=main && !Releases.Busy;
                install.Enabled=main && Releases.Available && !Releases.Busy;
                clock.Interval=Releases.Busy?150:1500;
            }finally{syncing=false;}
        }
        protected override void Dispose(bool disposing){
            if(disposing){clock.Dispose();foreach(var f in fonts)f.Dispose();}
            base.Dispose(disposing);
        }
    }
}





