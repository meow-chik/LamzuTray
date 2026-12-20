using System;
using System.IO;
using System.Threading;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyInformationalVersion("1.0.0")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyProduct("LamzuTray")]
class MayaTray : ApplicationContext {
    static bool english=Preference("English",System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru"?0:1,0,1)==1;
    static string T(string ru,string en){return english?en:ru;}
    const string Latest="https://github.com/meow-chik/LamzuTray/releases/latest";
    bool automatic=Preference("CheckDaily",0,0,1)==1, checking, testing;
    DateTime nextCheck;
    static Version ReleaseVersion(Uri uri){
        const string prefix="/meow-chik/LamzuTray/releases/tag/v";
        Version v;
        if(uri.Scheme!="https" || uri.Host!="github.com" || !uri.AbsolutePath.StartsWith(prefix) ||
            !Version.TryParse(uri.AbsolutePath.Substring(prefix.Length),out v) || v.Build<0 || v.Revision>=0) return null;
        return v;
    }
    static Version LatestVersion(){
        var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(Latest);
        req.Method="HEAD";req.UserAgent="LamzuTray/1.0.0";req.Timeout=10000;
        req.AllowAutoRedirect=false;
        using(var response=(System.Net.HttpWebResponse)req.GetResponse()){
            string loc=response.Headers["Location"];
            if(string.IsNullOrEmpty(loc))return null;
            return ReleaseVersion(new Uri(new Uri(Latest),loc));
        }
    }
    async void CheckUpdates(bool manual){
        if(checking || testing || closed || (!manual && (!automatic || DateTime.UtcNow<nextCheck)))return;
        checking=true;
        nextCheck=DateTime.UtcNow.AddDays(1);
        Version version=null;
        try{
            Registry.SetValue(Prefs,"NextCheck",nextCheck.Ticks.ToString());
            version=await System.Threading.Tasks.Task.Run(()=>LatestVersion());
        } catch(Exception){} finally{checking=false;}
        if(closed || (!manual && !automatic))return;
        if(version==null){
            if(manual)MessageBox.Show(T("Не удалось проверить обновления на GitHub.","Could not check GitHub for updates."),"LamzuTray");
        }else if(version>new Version(1,0,0)){
            if(MessageBox.Show(T("Доступна версия ","New version: ")+version+T(". Открыть GitHub?",". Open GitHub?"),"LamzuTray",MessageBoxButtons.YesNo)==DialogResult.Yes){
                try{System.Diagnostics.Process.Start(Latest);}catch{MessageBox.Show(Latest);}
            }
        }else if(manual)MessageBox.Show(T("Установлена актуальная версия.","You’re up to date."),"LamzuTray");
    }

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid guid,string id,[Out] char[] list,int len,int flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string path,uint access,int share,IntPtr security,int mode,int flags,IntPtr template);
    [DllImport("hid.dll",SetLastError=true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_SetFeature(SafeFileHandle h,byte[] buf,int len);
    [DllImport("hid.dll",SetLastError=true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetFeature(SafeFileHandle h,[In,Out] byte[] buf,int len);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetPreparsedData(SafeFileHandle h,out IntPtr p);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p,[Out] ushort[] caps);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    static string diagnostic;
    static int Read(out bool charging) {
        charging=false;
        Guid g; HidD_GetHidGuid(out g);
        char[] list=new char[65536];
        diagnostic="No device";
        if(CM_Get_Device_Interface_ListW(ref g,null,list,list.Length,0)!=0) return -1;
        string[] paths=new string(list).ToLowerInvariant().Split('\0');
        foreach(string pid in new[]{"001c","001e"})
        foreach(string path in paths) {
            if(!path.StartsWith(@"\\?\hid#vid_373e&pid_"+pid+"&mi_02#")) continue;
            using(var h=CreateFile(path,0xc0000000,3,IntPtr.Zero,3,0,IntPtr.Zero)) {
                if(h.IsInvalid){diagnostic="Open "+Marshal.GetLastWin32Error(); continue;}
                IntPtr p;
                if(!HidD_GetPreparsedData(h,out p)) continue;
                ushort[] caps=new ushort[32];
                try { if(HidP_GetCaps(p,caps)!=0x110000) continue; }
                finally { HidD_FreePreparsedData(p); }
                diagnostic=(pid=="001e"?T("Приёмник 8K","8K receiver"):T("USB-кабель","USB cable"))+" · PID "+pid;
                if(caps[1]!=65535 || caps[0]!=0 || caps[4]!=65) continue;
                byte[] query=new byte[65]; query[3]=2; query[4]=2; query[6]=0x83;
                if(!HidD_SetFeature(h,query,65)){diagnostic+=" Set "+Marshal.GetLastWin32Error();continue;}
                for(int i=0;i<4;i++){
                    Thread.Sleep(35);
                    byte[] b=new byte[65];
                    if(!HidD_GetFeature(h,b,65)){diagnostic+=" Get "+Marshal.GetLastWin32Error();break;}
                    diagnostic+="\n"+BitConverter.ToString(b,0,12);
                    if(Offline(b) && i==3) return -2;
                    if(Valid(b)) {
                        charging=b[7]==1; return b[8];
                    }
                }
            }
        }
        return -1;
    }
    static bool Valid(byte[] b) {
        return b.Length>=9 && b[0]==0 && b[1]==0xa1 && b[2]==0 && b[3]==2 &&
               b[4]==2 && b[5]==0 && b[6]==0x83 && b[8]<=100;
    }
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly ToolStripLabel status=new ToolStripLabel(T("Подключение…","Connecting…"));
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    bool busy,closed,warned;
    string details=T("Идёт проверка…","Checking…");
    static Icon Draw(string s,Color color){
        using(Bitmap bmp=new Bitmap(64,64))
        using(Graphics g=Graphics.FromImage(bmp))
        using(GraphicsPath path=new GraphicsPath())
        using(Brush brush=new SolidBrush(color)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.FillEllipse(Brushes.Transparent,0,0,64,64);
            path.AddString(s,FontFamily.GenericSansSerif,(int)FontStyle.Bold,50,Point.Empty,StringFormat.GenericTypographic);
            RectangleF r=path.GetBounds();
            float k=Math.Min(59/r.Width,49/r.Height);
            using(Matrix m=new Matrix(k,0,0,k,32-k*(r.X+r.Width/2),32-k*(r.Y+r.Height/2))) path.Transform(m);
            using(Pen border=new Pen(Color.FromArgb(22,28,39),5)){
                border.LineJoin=LineJoin.Round; g.DrawPath(border,path);
            }
            g.FillPath(brush,path);
            IntPtr raw=bmp.GetHicon();
            try { using(Icon temp=Icon.FromHandle(raw)) return (Icon)temp.Clone(); }
            finally { DestroyIcon(raw); }
        }
    }
    static bool Offline(byte[] b){
        return b.Length>=9 && b[0]==0 && b[1]==0xa0 && b[2]==0 && b[3]==2 &&
               b[4]==2 && b[5]==0 && b[6]==0x83;
    }
    const string Prefs=@"HKEY_CURRENT_USER\Software\LamzuTray";
    int last=-1, seconds=30, threshold=15;
    string stamp;
    bool alerts=true, keep=true;
    static int Preference(string key,int fallback,int min,int max){
        try {
            int v=Convert.ToInt32(Registry.GetValue(Prefs,key,fallback)??fallback);
            if(v>=min && v<=max) return v;
        }catch{}
        return fallback;
    }
    int level=-1;
    bool plugged;
    Action refreshPanel;
    static Color mint=Color.FromArgb(108,235,196), muted=Color.FromArgb(164,179,194),
        field=Color.FromArgb(42,52,65);
    static Font Face(float px,bool bold=false){
        return new Font("Segoe UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    class Toggle:CheckBox {
        public Toggle(){BackColor=Color.FromArgb(17,23,31);SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw|ControlStyles.OptimizedDoubleBuffer,true);Cursor=Cursors.Hand;}
        protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
        public void VerifyPaint(){
            bool saved=Checked;
            using(var bmp=new Bitmap(Width,Height))
            using(var g=Graphics.FromImage(bmp)){
                for(int i=0;i<12;i++){
                    Checked=!Checked;
                    g.Clear(Color.Magenta);
                    OnPaint(new PaintEventArgs(g,ClientRectangle));
                    if(bmp.GetPixel(2,2).ToArgb()!=BackColor.ToArgb()) throw new Exception("Stale switch background");
                    Refresh();
                }
            }
            Checked=saved;
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            // Always erase reused buffer pixels before painting the switch and its label.
            g.Clear(BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int d=(int)(Height*.68),x=Width-2*d-3,y=(Height-d)/2;
            using(var b=new SolidBrush(Checked?mint:Color.SlateGray)){
                g.FillEllipse(b,x,y,d,d);g.FillRectangle(b,x+d/2,y,d,d);g.FillEllipse(b,x+d,y,d,d);
            }
            int pad=Math.Max(2,d/7);
            g.FillEllipse(Checked?Brushes.Black:Brushes.White,x+(Checked?d:0)+pad,y+pad,d-2*pad,d-2*pad);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x,Height),ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,ClientRectangle,ForeColor,BackColor);
        }
    }
    static Label Caption(Control parent,string text,int x,int y,int w,int h,float size,Color color,bool bold=false){
        var l=new Label{Text=text,Bounds=new Rectangle(x,y,w,h),AutoSize=false,Font=Face(size,bold),ForeColor=color,TextAlign=ContentAlignment.MiddleLeft};
        parent.Controls.Add(l);return l;
    }
    static Button Key(Control parent,string text,int x,int y,int w,int h,bool primary=false){
        var b=new Button{Text=text,Bounds=new Rectangle(x,y,w,h),BackColor=primary?mint:field,
            ForeColor=primary?Color.FromArgb(10,33,30):Color.White,Font=Face(15,true),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=0; parent.Controls.Add(b);return b;
    }
    class NumberBox:TextBox {
        public int Minimum,Maximum;
        int previous;
        public int Value {
            get {int v;return int.TryParse(Text,out v)?Math.Max(Minimum,Math.Min(Maximum,v)):previous;}
            set {previous=Math.Max(Minimum,Math.Min(Maximum,value));Text=previous.ToString();}
        }
        protected override void OnLeave(EventArgs e){Value=Value;base.OnLeave(e);}
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Up || e.KeyCode==Keys.Down){Value+=e.KeyCode==Keys.Up?1:-1;e.SuppressKeyPress=true;}
            base.OnKeyDown(e);
        }
    }
    static NumberBox Stepper(Control parent,int y,int v,int min,int max,string name){
        var minus=Key(parent,"−",322,y,34,34);

        var box=new NumberBox{Minimum=min,Maximum=max,Value=v,BackColor=field,ForeColor=Color.White,
            BorderStyle=BorderStyle.None,Font=Face(17,true),TextAlign=HorizontalAlignment.Center,
            AccessibleName=name,Location=new Point(356,y+5),Width=73,MaxLength=3};
        parent.Controls.Add(box);box.BringToFront();
        parent.Controls.Add(new Panel{BackColor=field,Bounds=new Rectangle(356,y,73,5)});
        parent.Controls.Add(new Panel{BackColor=field,Bounds=new Rectangle(356,y+28,73,6)});
        var plus=Key(parent,"+",429,y,34,34);
        minus.AccessibleName=T("Уменьшить — ","Decrease — ")+name;plus.AccessibleName=T("Увеличить — ","Increase — ")+name;
        minus.Click+=(s,e)=>box.Value--;plus.Click+=(s,e)=>box.Value++;
        return box;
    }
    Form Settings(float scale=1){
        var f=new Form{Text=T("LamzuTray   /   Настройки","LamzuTray   /   Settings"),Font=Face(15),AutoScaleMode=AutoScaleMode.None,
            ClientSize=new Size(496,550),StartPosition=FormStartPosition.CenterScreen,
            BackColor=Color.FromArgb(17,23,31),ForeColor=Color.White,ShowIcon=true,Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false};
        Caption(f,"MAYA X",26,19,250,39,28,Color.White,true);
        var state=Caption(f,"",28,59,314,26,14,muted);
        var percent=Caption(f,"",335,20,135,62,37,mint,true);
        percent.TextAlign=ContentAlignment.MiddleRight;
        var track=new Panel{Bounds=new Rectangle(30,99,436,6),BackColor=field};
        var bar=new Panel{Dock=DockStyle.Left,BackColor=mint};
        track.Controls.Add(bar);f.Controls.Add(track);
        refreshPanel=()=>{
            int shown=level==-2 && keep?last:level;
            percent.Text=shown<0?"—":shown+"%";
            state.Text=level==-2?T("Нет связи","Offline")+(shown<0?"":T("  ·  данные на ","  ·  last seen ")+stamp):
                level<0?T("Нет данных","No data"):(details.StartsWith("USB")?T("USB-кабель","USB cable"):T("Приёмник 8K","8K receiver"))+(plugged?T("  ·  Заряжается","  ·  Charging"):T("  ·  На связи","  ·  Connected"));
            bar.BackColor=percent.ForeColor=level<0?muted:plugged?Color.DeepSkyBlue:level<=threshold?Color.Salmon:level<=30?Color.Gold:mint;
            bar.Width=track.Width*Math.Max(0,shown)/100;
        };
        f.Disposed+=(s,e)=>refreshPanel=null;
        Caption(f,T("Интервал обновления, с","Refresh interval, seconds"),28,132,285,34,16,Color.White);
        Caption(f,T("Порог низкого заряда, %","Low battery threshold, %"),28,186,285,34,16,Color.White);
        var interval=Stepper(f,132,seconds,5,300,T("Интервал","Interval"));
        var low=Stepper(f,186,threshold,1,50,T("Порог","Threshold"));
        f.Controls.Add(new Panel{Bounds=new Rectangle(30,240,436,1),BackColor=field});
        var notify=new Toggle{Text=T("Уведомлять о низком заряде","Notify me when the battery is low"),Checked=alerts,Bounds=new Rectangle(28,255,438,34)};
        var cache=new Toggle{Text=T("Показывать последний заряд без связи","Show the last reading when offline"),Checked=keep,Bounds=new Rectangle(28,301,438,34)};
        f.Controls.AddRange(new Control[]{notify,cache});
        f.Controls.Add(new Panel{Bounds=new Rectangle(30,450,436,1),BackColor=field});
        var daily=new Toggle{Text=T("Искать обновления на GitHub раз в день","Check GitHub for updates daily"),Checked=automatic,Bounds=new Rectangle(28,347,438,34)};
        f.Controls.Add(daily);
        Caption(f,"Язык / Language",28,396,230,34,15,Color.White);
        bool desired=english;
        var lang=Key(f,desired?"English":"Русский",320,396,144,34);
        lang.Click+=(s,e)=>{desired=!desired;lang.Text=desired?"English":"Русский";};
        Caption(f,"v1.0.0",28,478,148,40,13,muted);
        var cancel=Key(f,T("Отмена","Cancel"),204,478,112,40);
        var ok=Key(f,T("Сохранить","Save"),328,478,138,40,true);
        cancel.DialogResult=DialogResult.Cancel;ok.DialogResult=DialogResult.OK;
        if(scale!=1){
            f.Scale(new SizeF(scale,scale));
            foreach(Control child in f.Controls) child.Font=Face(child.Font.Size*scale,child.Font.Bold);
        }
        refreshPanel();
        f.AcceptButton=ok; f.CancelButton=cancel;
        f.FormClosing+=(s,e)=>{
            if(f.DialogResult!=DialogResult.OK)return;
            automatic=daily.Checked;
            if(english!=desired){english=desired;LocalizeMenu();}
            seconds=(int)interval.Value;threshold=(int)low.Value;alerts=notify.Checked;keep=cache.Checked;
            try {
                Registry.SetValue(Prefs,"English",english?1:0);
                Registry.SetValue(Prefs,"CheckDaily",automatic?1:0);
                Registry.SetValue(Prefs,"Interval",seconds);
                Registry.SetValue(Prefs,"Low",threshold);
                Registry.SetValue(Prefs,"Alerts",alerts?1:0);
                Registry.SetValue(Prefs,"Cache",keep?1:0);
            } catch(Exception ex){MessageBox.Show(ex.Message,T("Не удалось сохранить настройки","Could not save settings"));}
            UpdateLevel();
        };
        return f;
    }
    void ShowLevel(int n,bool c){
        if(n>=0){last=n;stamp=DateTime.Now.ToString("HH:mm");}
        int shown=n>=0?n:(keep && n==-2?last:-1);
        string label=n==-2?T("Нет связи","Offline")+(shown<0?"":T(" · было "," · last ")+last+T("% в ","% at ")+stamp):
            n<0?T("Нет данных","No data"):n+"%"+(c?T(" · заряжается"," · charging"):"");
        level=n; plugged=c; if(refreshPanel!=null) refreshPanel();
        status.Text="MAYA X   "+label;
        tray.Text="Lamzu Maya X · "+label;
        Icon old=tray.Icon;
        tray.Icon=Draw(shown<0?"?":shown.ToString(),n<0?Color.LightGray:c?Color.DeepSkyBlue:
            n<=threshold?Color.Tomato:n<=30?Color.Gold:Color.SpringGreen);
        if(old!=null) old.Dispose();
        if(n>threshold || c) warned=false;
        if(alerts && !warned && !c && n>=0 && n<=threshold){
            warned=true;
            tray.ShowBalloonTip(5000,"Lamzu Maya X",T("Осталось ","Battery remaining: ")+n+T("%. Подключи кабель для зарядки.","%. Connect the charging cable."),ToolTipIcon.Warning);
        }
    }
    async void UpdateLevel(){
        if(busy || closed) return;
        busy=true;CheckUpdates(false);
        bool c=false;
        int n=-1;
        try { n=await System.Threading.Tasks.Task.Run(()=>Read(out c)); }
        catch(Exception ex){ diagnostic=ex.Message; }
        busy=false;
        if(closed) return;
        details=diagnostic;
        if(details=="Open 5") details=T("Windows отказала в доступе к мыши (код 5). Закрой другие программы управления мышью и повтори проверку.","Windows denied access (code 5). Close other mouse utilities and retry.");
        if(details=="No device") details=T("Приёмник или кабель Maya X не обнаружен.","MAYA X receiver or cable not found.");
        ShowLevel(n,c);
        timer.Interval=1000*(n<0?Math.Min(seconds,10):seconds);
    }
    void LocalizeMenu(){
        menu.Items[1].Text=T("Настройки…","Settings…");
        menu.Items[3].Text=T("Обновить","Refresh");
        menu.Items[4].Text=T("Запускать вместе с Windows","Start with Windows");
        menu.Items[5].Text=T("Проверить обновления","Check for updates");
        menu.Items[6].Text=T("Диагностика","Diagnostics");
        menu.Items[7].Text=T("Выход","Exit");
    }
    MayaTray(bool test=false){
        testing=test;
        try {
            long ticks;
            if(long.TryParse(Registry.GetValue(Prefs,"NextCheck","") as string,out ticks))
                nextCheck=new DateTime(ticks,DateTimeKind.Utc);
        }catch{}
        if(nextCheck>DateTime.UtcNow.AddDays(1))nextCheck=DateTime.MinValue;
        seconds=Preference("Interval",30,5,300);
        threshold=Preference("Low",15,1,50);
        alerts=Preference("Alerts",1,0,1)==1;
        keep=Preference("Cache",1,0,1)==1;
        menu.Items.Add(status);
        menu.Items.Add(T("Настройки…","Settings…"),null,(s,e)=>{using(var f=Settings()) f.ShowDialog();});
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T("Обновить","Refresh"),null,(s,e)=>UpdateLevel());
        var start=new ToolStripMenuItem(T("Запускать вместе с Windows","Start with Windows"));
        string command="\""+Application.ExecutablePath+"\"";
        try {start.Checked=command.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,"MayaTray",null));}
        catch {start.Enabled=false;}
        start.Click+=(s,e)=>{
            try {
                using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
                    if(start.Checked) key.DeleteValue("MayaTray",false);
                    else key.SetValue("MayaTray",command);
                    start.Checked=!start.Checked;
                }
            } catch(Exception ex){MessageBox.Show(ex.Message,T("Автозагрузка","Startup"));}
        };
        menu.Items.Add(start);
        menu.Items.Add(T("Проверить обновления","Check for updates"),null,(s,e)=>CheckUpdates(true));
        menu.Items.Add(T("Диагностика","Diagnostics"),null,(s,e)=>MessageBox.Show(status.Text+"\n\n"+details,"Lamzu Maya X"));
        menu.Items.Add(T("Выход","Exit"),null,(s,e)=>ExitThread());
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left) UpdateLevel();};
        ShowLevel(-1,false);
        tray.Visible=true;
        timer.Interval=100;
        timer.Tick+=(s,e)=>{timer.Interval=30000;UpdateLevel();};
        timer.Start();
    }
    protected override void ExitThreadCore(){
        closed=true;timer.Dispose();tray.Visible=false;
        Icon old=tray.Icon;tray.Dispose();old.Dispose();menu.Dispose();
        base.ExitThreadCore();
    }
    [STAThread] static void Main(string[] args){
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        if(args.Length>0 && args[0]=="--test"){
            byte[] sample={0,161,0,2,2,0,131,1,87};
            if(!Valid(sample)) throw new Exception();
            sample[8]=101;if(Valid(sample)) throw new Exception();
            sample[8]=0;sample[1]=4;if(Valid(sample)) throw new Exception();
            if(ReleaseVersion(new Uri(Latest.Replace("latest","tag/v1.1.0")))!=new Version(1,1,0)
                || ReleaseVersion(new Uri(Latest.Replace("latest","tag/v2.0.0-beta.1")))!=null)throw new Exception();
            foreach(bool en in new[]{true,false}){
            english=en;
            using(var app=new MayaTray(true)){
                app.seconds=30;app.threshold=15;app.alerts=app.keep=true;app.automatic=false;
                foreach(int value in new[]{0,15,30,87,100,-1}) app.ShowLevel(value,true);
                app.details=T("Приёмник 8K","8K receiver");app.ShowLevel(100,false);
                foreach(int pct in new[]{100,125,150}){
                    using(var f=app.Settings(pct/100f)){
                        f.ShowInTaskbar=false; f.StartPosition=FormStartPosition.Manual; f.Location=new Point(-5000,-5000); f.Show(); f.Update();
                        int tested=0;
                        foreach(Control item in f.Controls) if(item is Toggle){((Toggle)item).VerifyPaint();tested++;}
                        if(tested!=3) throw new Exception("Missing switches");
                        using(var bmp=new Bitmap(f.Width,f.Height)){
                            f.DrawToBitmap(bmp,new Rectangle(Point.Empty,f.Size));bmp.Save((en?"en":"ru")+pct+".png");
                        }
                    }
                }
                byte[] off={0,160,0,2,2,0,131,0,0,0,0,0};
                byte[] on={0,161,0,2,2,0,131,0,100,0,0,0};
                if(!Offline(off)||Valid(off)||!Valid(on)||Offline(on)) throw new Exception();
                app.last=-1;app.keep=true;app.ShowLevel(-2,false);
                if(app.status.Text.Contains("%")) throw new Exception();
                app.ShowLevel(on[8],false);app.ShowLevel(-2,false);
                if(!app.status.Text.Contains(T("было 100%","last 100%"))) throw new Exception();
                app.ShowLevel(95,false);
                if(!app.status.Text.Contains("95%")) throw new Exception();
                app.ExitThread();
            }
            }
            File.WriteAllText("checks3.txt","PASS: EN/RU, update URLs, 216 switch repaints, settings, parser, offline, cache, reconnect");return;
        }
        bool first;
        using(var mutex=new Mutex(true,@"Local\LamzuMayaTray373E",out first)){
            if(first) Application.Run(new MayaTray());
        }
    }
}
