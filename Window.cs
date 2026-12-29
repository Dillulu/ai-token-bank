using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer=System.Windows.Forms.Timer;

class MenuSkin : ToolStripProfessionalRenderer {
    public MenuSkin(){RoundedEdges=false;}
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Color.FromArgb(28,28,32));}
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
        if(e.Item.Selected)using(var b=new SolidBrush(Color.FromArgb(66,56,50)))e.Graphics.FillRectangle(b,3,1,e.Item.Width-6,e.Item.Height-2);
    }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){using(var p=new Pen(Color.FromArgb(72,70,70)))e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){using(var p=new Pen(Color.FromArgb(59,59,63)))e.Graphics.DrawLine(p,12,3,e.Item.Width-12,3);}
}
class Bank : Form {
    const int NOACTIVATE=16, NOMOVE=2,NOSIZE=1;
    static readonly bool login=Environment.GetCommandLineArgs().Contains("--login");
    static readonly uint TaskbarReady=RegisterWindowMessage("TaskbarCreated");
#if DEMO
    const string App="AI Token Bank Demo", Instance=@"Local\AI.Token.Bank.Demo";
    static readonly bool demo=true;
#else
    const string App="AI Token Bank", Instance=@"Local\AI.Token.Bank.1";
    static readonly bool demo=false;
#endif
    static readonly uint Wake=RegisterWindowMessage(demo?"TokenBank.Demo.Reveal":"TokenBank.Reveal.v1.local");
    [DllImport("user32.dll")] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,int flags);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref Point p,ref Size s,IntPtr src,ref Point origin,int key,ref Blend blend,int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt,int flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h,int type,out uint x,out uint y);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action,int param,out int result,int update);
    [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend{public byte op,flags,alpha,format;}
    protected override CreateParams CreateParams {get{var c=base.CreateParams;c.ExStyle|=0x80000|0x08000000|0x80;return c;}}
    protected override bool ShowWithoutActivation{get{return true;}}
    Settings s;
    Face face;
    Index ix;
    NotifyIcon tray;
    Icon icon;
    ContextMenuStrip actions,periods;
    readonly Timer poll=new Timer{Interval=60000},delay=new Timer{Interval=2500},motion=new Timer{Interval=15};
    readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
    bool busy,again,closing,drag,pressed,ready,animate=true;
    Point down,anchor;
    int hit=-1;
    Stopwatch elapsed=new Stopwatch();
    int transition;
    Bitmap still;
    readonly Font menuFont=new Font("Segoe UI",10);
    readonly ToolTip help=new ToolTip{ShowAlways=true,InitialDelay=500,ReshowDelay=300};
    string tooltip;
    ContextMenuStrip MenuBox(){
        return new ContextMenuStrip{ShowImageMargin=false,ForeColor=Color.WhiteSmoke,BackColor=Color.FromArgb(28,28,32),Renderer=new MenuSkin(),Font=menuFont,Padding=new Padding(4)};
    }
    static void Item(ContextMenuStrip menu,string name,Action action,bool tick=false){
        var t=new ToolStripMenuItem((tick?"✓   ":"     ")+name+"   "){ForeColor=tick?Color.FromArgb(255,153,92):Color.WhiteSmoke,Padding=new Padding(4,6,4,6)};
        t.Click+=delegate{action();};menu.Items.Add(t);
    }
    long feedStamp;
    bool starting;
    readonly Timer quotaTimer=new Timer();
    readonly QuotaRefresh quota=new QuotaRefresh();
    readonly HashSet<string> writes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    bool discover;
    readonly Stopwatch startup=Stopwatch.StartNew();
    long bootstrapMs;
    long StartupMs(){return bootstrapMs+startup.ElapsedMilliseconds;}
    long firstFrame=-1,cachedFrame=-1;
    bool recorded;
    void RecordStartup(){
        if(recorded||demo||starting)return;
        recorded=true;
        var timings=new {atUtc=DateTime.UtcNow.ToString("s"),login=login,firstPaintMs=firstFrame,cacheMs=cachedFrame,refreshMs=StartupMs()};
        ThreadPool.QueueUserWorkItem(delegate{try{Store.Save("startup.json",timings);}catch(Exception e){Store.Error(e);}});
    }
    void ArmQuotaTimer(){
        quotaTimer.Stop();
        quotaTimer.Interval=(int)Math.Max(1,Math.Min(300000,Math.Ceiling((quota.Due-DateTime.UtcNow).TotalMilliseconds)));
        quotaTimer.Start();
    }
    void CheckIdentity(bool force=false){
        if(demo)return;
        if(closing||starting||quota.Reading)return;
        long stamp=Identity.Changed();
        if(!force&&stamp==Identity.Stamp&&DateTime.UtcNow<quota.Due)return;
        quotaTimer.Stop();
        if(stamp!=Identity.Stamp){
            quota.Misses=0;
            if(Identity.Current!=null){Identity.Current=null;ReloadStats();PaintNow();}
        }
        Identity.Stamp=stamp;
        quota.Start(DateTime.UtcNow);
        ThreadPool.QueueUserWorkItem(delegate{
            List<Profile> profiles=null;
            try{profiles=Identity.Read();}catch{}
            Post(delegate{
                var active=profiles==null?null:profiles.FirstOrDefault(p=>p.Current);
                quota.Finish(DateTime.UtcNow,active==null?null:active.Report);
                if(Identity.Changed()!=stamp){CheckIdentity(true);return;}
                ArmQuotaTimer();
                if(profiles==null&&Identity.Current==null)return;
                Identity.Current=null;
                if(profiles!=null&&profiles.Count>0){
                    foreach(var p in profiles){
                        Profile old;
                        if(Identity.Known.TryGetValue(p.Key,out old))Identity.RetainVerified(p,old);
                        Identity.Known[p.Key]=p;
                        if(p.Current)Identity.Current=p.Key;
                    }
                    if(active!=null)try{Identity.Remember(Identity.Known);}catch(Exception e){Store.Error(e);}
                }
                ReloadStats();
                if(Visible&&!drag&&transition==0)PaintNow();
            });
        });
    }
    long FeedStamp(){
        try{return File.GetLastWriteTimeUtc(Path.Combine(Store.Dir,"antigravity-limits.json")).Ticks^File.GetLastWriteTimeUtc(Path.Combine(Store.Dir,"claude-limits.json")).Ticks;}catch{return 0;}
    }
    void ReloadStats(){
        SetHint(null);
        if(starting)return;
        face.A=new Stats(ix,s.Period);
        face.SelectSource(s.FollowLatest?null:s.SelectedQuota);
        feedStamp=FeedStamp();
    }
    void Choose(int index){
        if(index<0||index>=face.A.Rates.Count)return;
        face.Source=index;s.FollowLatest=face.Quota.Current;s.SelectedQuota=s.FollowLatest?null:face.Quota.Key;Save();
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    void CheckVisiblePanel(){
        if(demo)return;
        if(face.Syncing||!Visible)return;
        try{
            uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);
            using(var app=Process.GetProcessById((int)pid))
                if(app.ProcessName.Equals("Antigravity",StringComparison.OrdinalIgnoreCase))SyncPanel(true);
        }catch(ArgumentException){}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
    }
    void SyncPanel(){SyncPanel(false);}
    void SyncPanel(bool passive){
        if(closing)return;
        if(demo){face.SyncNote="Demo  ·  Sample quota";PaintNow();return;}
        if(face.Syncing)return;
        face.Syncing=true;if(!passive){face.SyncNote="Reading the Usage panel…";PaintNow();}
        ThreadPool.QueueUserWorkItem(delegate{
            int rc=4;
            try{
                var helper=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ProviderSync.exe");
                var psi=new ProcessStartInfo(helper,"antigravity"){CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory};
                using(var worker=Process.Start(psi)){
                    if(worker.WaitForExit(9000))rc=worker.ExitCode;
                    else if(!worker.HasExited)worker.Kill();
                }
            }catch(Exception e){Store.Error(e);}
            Post(delegate{
                face.Syncing=false;
                if(!passive||rc==0)face.SyncNote=rc==0?"Read from Settings › Usage":rc==3?"Use one Usage panel at a time":rc==4?"Reader unavailable":"Usage panel unavailable";
                if(rc==0)ReloadStats();
                if(Visible&&!drag&&transition==0)PaintNow();
            });
        });
    }
    void Setup(){
        if(demo)return;
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Providers.txt");
        try{if(File.Exists(path))Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
        catch(Exception e){Store.Error(e);}
    }
    void OpenData(){
        try{
            string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
            if(Path.IsPathRooted(exe)&&File.Exists(exe)&&Store.SafePath(Store.Dir))
                Process.Start(new ProcessStartInfo(exe,"\""+Store.Dir+"\""){UseShellExecute=false});
        }catch(Exception e){Store.Error(e);}
    }
    void TrayMenu(){
        while(actions.Items.Count>0){var old=actions.Items[0];actions.Items.RemoveAt(0);old.Dispose();}
        Item(actions,Visible?"Hide":"Show",Toggle);
        Item(actions,s.Big?"Compact view":"Expanded view",Expand);
        Item(actions,"Refresh now",()=>{CheckIdentity(true);RefreshNow();});
        Item(actions,"Sync Antigravity usage",SyncPanel);
        Item(actions,"Hide email addresses",()=>{SetHint(null);s.HideEmails=!s.HideEmails;Save();PaintNow();},s.HideEmails);
        Item(actions,"Follow current account",()=>{s.FollowLatest=true;s.SelectedQuota=null;ReloadStats();Save();PaintNow();},s.FollowLatest);
        actions.Items.Add(new ToolStripSeparator());
        Item(actions,"Desktop",()=>Pin(false),!s.Top);
        Item(actions,"Always on top",()=>Pin(true),s.Top);
        Item(actions,"Liquid Glass",()=>{s.Solid=!s.Solid;PrepareGlass();Save();PaintNow();},!s.Solid&&!face.HighContrast);
        if(!s.Solid&&!face.HighContrast)
            Item(actions,"Static wallpaper refraction",()=>{
                s.StaticRefraction=!s.StaticRefraction;
                PrepareGlass();Save();PaintNow();
            },s.StaticRefraction);
        Item(actions,"Move to top right",()=>{s.Placed=false;Place();Remember();});
        if(!demo)Item(actions,"Start with Windows",ToggleStartup,Startup.Enabled(Application.ExecutablePath));
        actions.Items.Add(new ToolStripSeparator());
        if(!demo)Item(actions,"Provider setup",Setup);
        Item(actions,"Open data folder",OpenData);
        Item(actions,"Quit",()=>Close());
    }
    void ToggleStartup(){
        try{
            string exe=Application.ExecutablePath;
            if(Startup.Enabled(exe))Startup.Disable(exe);
            else if(!Startup.Enable(exe))tray.ShowBalloonTip(3500,App,"Using standard Windows startup. Sign-in launch may be delayed.",ToolTipIcon.Info);
        }catch(Exception e){Store.Error(e);tray.ShowBalloonTip(3500,App,"Windows blocked the startup change.",ToolTipIcon.Warning);}
    }
    void Save(){try{Store.Save("window.json",s);}catch(Exception e){Store.Error(e);}}
    void Remember(){s.Placed=true;s.X=Left;s.Y=Top;s.Monitor=Screen.FromControl(this).DeviceName;Save();}
    void Stack(){
        SetWindowPos(Handle,new IntPtr(s.Top?-1:-2),0,0,0,0,NOACTIVATE|NOMOVE|NOSIZE);
        if(!s.Top)SetWindowPos(Handle,new IntPtr(1),0,0,0,0,NOACTIVATE|NOMOVE|NOSIZE);
    }
    void Pin(bool top){s.Top=top;Stack();Save();}
    void Toggle(){
        if(Visible){Hide();s.Hidden=true;}else{Show();s.Hidden=false;Place();Stack();}
        Save();
    }
    void Post(Action f){
        if(!closing&&IsHandleCreated)try{BeginInvoke((Action)delegate{if(!closing&&!IsDisposed)f();});}catch(InvalidOperationException){}
    }
    void LogChanged(string path,bool codex){
        if(writes.Count>=32)discover=true;
        if(!discover)writes.Add(path);
        // A Codex write can be the first sign that the desktop app started.
        if(codex&&quota.Misses>0&&Identity.Current==null&&DateTime.UtcNow-quota.LastAttempt>=TimeSpan.FromSeconds(12))CheckIdentity(true);
        Debounce();
    }
    void Rescan(){discover=true;Debounce();}
    void Watch(){
        if(demo)return;
        int ordinal=-1;
        foreach(string root in Index.Roots().Take(7)){
            int source=++ordinal;
            if(watchers.Any(w=>w.Path==root)||!Directory.Exists(root)||!Store.SafePath(root))continue;
            try{
                var w=new FileSystemWatcher(root,source>=2&&source<=5?"transcript.jsonl":"*.jsonl"){
                    IncludeSubdirectories=true,NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.FileName|NotifyFilters.Size};
                w.Changed+=delegate(object sender,FileSystemEventArgs e){Post(()=>LogChanged(e.FullPath,source<2));};
                w.Created+=delegate{Post(Rescan);};w.Deleted+=delegate{Post(Rescan);};w.Renamed+=delegate{Post(Rescan);};
                w.Error+=delegate{Post(Rescan);};w.EnableRaisingEvents=true;watchers.Add(w);
            }catch(Exception e){Store.Error(e);}
        }
    }
    void Debounce(){if(!delay.Enabled)delay.Start();}
    void RefreshNow(bool full=true){
        if(closing||starting)return;
        if(demo){face.Checked=DateTime.Now;ReloadStats();PaintNow();return;}
        CheckIdentity();
        if(busy){again=true;discover|=full;return;}
        string[] batch=full||discover?null:writes.ToArray();
        discover=false;writes.Clear();
        busy=true;face.Loading=true;delay.Stop();
        ThreadPool.QueueUserWorkItem(delegate{
            int changed=0;Index n=ix;
            bool activity=false;
            try{
                n=batch==null?ix.Refresh(out changed):ix.RefreshWrites(batch,out changed);
                activity=changed>0&&QuotaRefresh.UsageChanged(ix,n);
            }catch(Exception e){Store.Error(e);n.Errors++;}
            Post(delegate{
                if(activity&&quota.Activity(DateTime.UtcNow))ArmQuotaTimer();
                bool update=FeedStamp()!=feedStamp||changed!=0||n.Files.Count!=ix.Files.Count||n.Errors!=ix.Errors||face.Checked.Date!=DateTime.Today||face.Checked.Hour!=DateTime.Now.Hour;
                ix=n;busy=false;face.Loading=false;face.Checked=DateTime.Now;
                if(update){
                    ReloadStats();face.Hover=-1;
                }
                RecordStartup();
                if(Visible&&!drag&&transition==0&&(update||full||s.Big))PaintNow();
                if(again){again=false;Debounce();}
            });
        });
    }
    void LoadCached(){
        starting=true;
        ThreadPool.QueueUserWorkItem(delegate{
            var cached=Store.Load<Index>(Index.Cache);
            var known=Identity.Saved();
            Post(delegate{
                starting=false;
                Identity.Known=known;
                ix=cached.Files!=null&&cached.Accounts!=null&&cached.Version==6?cached:new Index();
                try{ReloadStats();}catch{ix=new Index();ReloadStats();}
                if(Visible&&!drag){
                    if(!login&&transition==0)Play(1);else PaintNow();
                }
                cachedFrame=StartupMs();
                Watch();
                RefreshNow();
            });
        });
    }
    Bank(){
        using(var process=Process.GetCurrentProcess()){
            bootstrapMs=Math.Max(0,(long)(DateTime.UtcNow-process.StartTime.ToUniversalTime()).TotalMilliseconds-startup.ElapsedMilliseconds);
        }
        Text=App;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
        if(!Store.SafePath(Store.Dir))throw new IOException("Unsafe data directory");
        Directory.CreateDirectory(Store.Dir);
        s=Store.Load<Settings>("window.json")??new Settings();
        s.Normalize();
#if DEMO
        ix=Demo.Create();
        s.Top=true;
#else
        ix=new Index();
        starting=true;
#endif
        face=new Face{S=s,A=demo?new Stats(ix,s.Period):new Stats(),Loading=starting,Checked=DateTime.Now};
        face.SelectSource(s.FollowLatest?null:s.SelectedQuota);feedStamp=FeedStamp();
#if DEMO
        face.Lens.TestPath=Demo.Backdrop();
#endif
        face.HighContrast=SystemInformation.HighContrast;
        face.Lens.AsyncOnly=true;
        int enabled;animate=SystemParametersInfo(0x1042,0,out enabled,0)&&enabled!=0&&!face.HighContrast;
        using(var b=face.Badge()){
            IntPtr raw=b.GetHicon();icon=(Icon)Icon.FromHandle(raw).Clone();DestroyIcon(raw);
        }
        Icon=icon;
        actions=MenuBox();actions.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){TrayMenu();e.Cancel=false;};
        tray=new NotifyIcon{Icon=icon,Text=App,ContextMenuStrip=actions};
        tray.MouseClick+=delegate(object obj,MouseEventArgs e){if(e.Button==MouseButtons.Left)Toggle();};
        quotaTimer.Tick+=delegate{quotaTimer.Stop();CheckIdentity(true);};
        poll.Tick+=delegate{CheckVisiblePanel();Watch();if(Visible)PrepareGlass();RefreshNow();};
        delay.Tick+=delegate{delay.Stop();RefreshNow(false);};
        motion.Tick+=delegate{Step();};
        Shown+=delegate{
            ready=true;
            if(s.Hidden)Hide();
            else{
                Place();Stack();firstFrame=StartupMs();
                if(demo&&!login)Play(1);
            }
            if(!demo)LoadCached();
            tray.Visible=true;
            poll.Start();
            try{
                if(!demo&&Directory.Exists(Identity.Home)&&Store.SafePath(Identity.Home)){
                    var identity=new FileSystemWatcher(Identity.Home,"auth.json"){NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.FileName};
                    identity.Changed+=delegate{Post(Debounce);};identity.Created+=delegate{Post(Debounce);};
                    identity.Renamed+=delegate{Post(Debounce);};identity.Deleted+=delegate{Post(Debounce);};
                    identity.EnableRaisingEvents=true;watchers.Add(identity);
                }
                var feed=new FileSystemWatcher(Store.Dir,"*-limits.json"){NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.FileName};
                feed.Changed+=delegate{Post(Debounce);};feed.Created+=delegate{Post(Debounce);};feed.Renamed+=delegate{Post(Debounce);};
                feed.EnableRaisingEvents=true;watchers.Add(feed);
            }catch(Exception e){Store.Error(e);}
            if(demo)RefreshNow();
            else if(!login)CheckVisiblePanel();
        };
        SystemEvents.DisplaySettingsChanged+=Display;
        SystemEvents.PowerModeChanged+=Power;
        SystemEvents.UserPreferenceChanged+=PreferenceChanged;
        SystemEvents.SessionEnding+=Ending;
    }
    void Ending(object sender,SessionEndingEventArgs args){Post(delegate{tray.Visible=false;});}
    void PreferenceChanged(object sender,UserPreferenceChangedEventArgs args){
        Post(delegate{
            face.HighContrast=SystemInformation.HighContrast;
            int enabled;animate=SystemParametersInfo(0x1042,0,out enabled,0)&&enabled!=0&&!face.HighContrast;
            StopMotion();PrepareGlass();PaintNow();
        });
    }
    void Display(object sender,EventArgs args){Post(Place);}
    void Power(object sender,PowerModeChangedEventArgs e){if(e.Mode==PowerModes.Resume)Post(delegate{Place();RefreshNow();});}
    static int Clamp(int x,int lo,int hi){return Math.Max(lo,Math.Min(x,hi));}
    // Prepare an independent pair of bitmaps. Never mutate the active GDI
    // objects on the worker or deliver an old result after the widget moves.
    int glassGeneration;
    readonly object glassLock=new object();
    Glass pendingGlass;
    void PrepareGlass(){
        int version=Interlocked.Increment(ref glassGeneration);
        if(closing)return;
        if(s.Solid||face.HighContrast||!s.StaticRefraction){
            if(face.Lens.HasWallpaper)face.Lens.Dispose();
            return;
        }
        float scale=face.Scale;
        string previous=face.Lens.PreparedStamp(scale);
        var next=new Glass{TestPath=face.Lens.TestPath,Origin=face.Lens.Origin,ScreenArea=face.Lens.ScreenArea};
        ThreadPool.QueueUserWorkItem(delegate{
            try{
                if(!next.Refresh(previous)){next.Dispose();return;}
                if(next.HasWallpaper){
                    next.Layer(Face.W,Face.Small,scale);
                    if(version!=Volatile.Read(ref glassGeneration)){next.Dispose();return;}
                    next.Layer(Face.W,Face.Large,scale);
                }
                next.AsyncOnly=true;
            }catch(Exception e){next.Dispose();Store.Error(e);return;}
            lock(glassLock){
                if(closing||version!=glassGeneration){next.Dispose();return;}
                if(pendingGlass!=null)pendingGlass.Dispose();
                pendingGlass=next;
            }
            Post(delegate{
                lock(glassLock){
                    if(pendingGlass!=next)return;
                    pendingGlass=null;
                    if(version!=glassGeneration){next.Dispose();return;}
                    face.Lens.Dispose();face.Lens=next;
                }
                if(Visible&&!drag)PaintNow();
            });
        });
    }
    void Fit(Screen screen){
        var r=screen.WorkingArea;
        uint x,y;
        float scale=GetDpiForMonitor(MonitorFromPoint(new Point(r.X+5,r.Y+5),2),0,out x,out y)==0?x/96f:1;
        face.Scale=Math.Min(scale,Math.Min(r.Width/(float)(Face.W+20),r.Height/(float)((s.Big?Face.Large:Face.Small)+20)));
    }
    void Place(){
        if(closing||drag)return;
        StopMotion();
        var sc=s.Placed?Screen.AllScreens.FirstOrDefault(m=>m.DeviceName==s.Monitor):null;
        bool found=sc!=null;if(!found)sc=Screen.PrimaryScreen;
        Fit(sc);face.Lens.ScreenArea=sc.Bounds;var a=sc.WorkingArea;float f=face.Scale;
        int w=(int)Math.Ceiling((Face.W+20)*f),h=(int)Math.Ceiling(((s.Big?Face.Large:Face.Small)+20)*f);
        var x=found?s.X:a.Right-w-(int)(18*f);var y=found?s.Y:a.Top+(int)(18*f);
        SetWindowPos(Handle,IntPtr.Zero,Clamp(x,a.Left,a.Right-w),Clamp(y,a.Top,a.Bottom-h),w,h,NOACTIVATE|4);
        face.Lens.Origin=new Point(Left+(int)(10*f),Top+(int)(10*f));PaintNow();PrepareGlass();
    }
    void Blit(Bitmap b,byte opacity=255){
        IntPtr mem=CreateCompatibleDC(IntPtr.Zero),hb=IntPtr.Zero,old=IntPtr.Zero;
        if(mem==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        var z=new Point();var origin=Location;var size=b.Size;var mode=new Blend{alpha=opacity,format=1};
        try{
            hb=b.GetHbitmap(Color.FromArgb(0));old=SelectObject(mem,hb);
            if(old==IntPtr.Zero||!UpdateLayeredWindow(Handle,IntPtr.Zero,ref origin,ref size,mem,ref z,0,ref mode,2))throw new System.ComponentModel.Win32Exception();
        }finally{if(old!=IntPtr.Zero)SelectObject(mem,old);if(hb!=IntPtr.Zero)DeleteObject(hb);DeleteDC(mem);}
    }
    void PaintNow(){if(!closing&&ready&&transition==0)using(var b=face.Render())Blit(b);}
    void StopMotion(){motion.Stop();if(still!=null){still.Dispose();still=null;}face.Reveal=face.Slide=face.Phase=1;face.FromProvider=-1;face.Flash=0;face.Prior=null;face.OldTab=-1;face.BrowseDirection=0;transition=0;}
    void Play(int what,int from=-1,Stats previous=null,int source=-1,int direction=0){
        if(closing)return;
        SetHint(null);StopMotion();if(!animate||!Visible){PaintNow();return;}
        face.OldTab=from;face.Prior=previous;face.FromProvider=source;
        face.BrowseDirection=direction;
        transition=what;
        if(what==3){
            bool old=s.Big;s.Big=true;
            try{still=face.Render();}catch(Exception ex){StopMotion();Store.Error(ex);return;}finally{s.Big=old;}
        }
        elapsed.Restart();motion.Start();Step();
    }
    void Step(){
        if(closing||transition==0){motion.Stop();return;}
        try{RenderStep();}catch(Exception e){StopMotion();Store.Error(e);}
    }
    void RenderStep(){
        float t=Math.Min(1,elapsed.ElapsedMilliseconds/(face.BrowseDirection!=0?240f:transition==1?630f:transition==4?480f:transition==5?355f:transition==2?510f:280f));
        if(t>=1){StopMotion();PaintNow();return;}
        float p=1-(float)Math.Pow(1-t,3.5);
        face.Phase=t;
        if(transition==1||transition>=4){
            if(transition==1)face.Reveal=.1f+.9f*p;
            else if(transition==4)face.Slide=p;
            else face.Slide=1-(float)(Math.Exp(-8*t)*Math.Cos(5*t));
            face.Flash=(float)Math.Sin(t*Math.PI);
            using(var b=face.Render())Blit(b,transition==1?(byte)(110+145*p):(byte)255);
        }else{
            if(transition==2){
                if(still!=null)still.Dispose();
                face.Flash=(float)Math.Sin(t*Math.PI);
                still=face.Render();
            }
            float part=transition==2?p:1-p;
            int h=(int)Math.Round((Face.Small+20+(Face.Large-Face.Small)*part)*face.Scale);
            using(var b=new Bitmap(still.Width,h,PixelFormat.Format32bppPArgb)){
                using(var g=Graphics.FromImage(b)){
                    using(var clip=new GraphicsPath()){
                        float pad=10*face.Scale,d=54*face.Scale;
                        clip.AddArc(pad,pad,d,d,180,90);
                        clip.AddArc(b.Width-pad-d,pad,d,d,270,90);
                        clip.AddArc(b.Width-pad-d,h-pad-d,d,d,0,90);
                        clip.AddArc(pad,h-pad-d,d,d,90,90);clip.CloseFigure();
                        g.SmoothingMode=SmoothingMode.AntiAlias;
                        for(int i=9;i>=1;i--){
                            using(var edge=new Pen(Color.FromArgb(i>5?4:9,0,0,0),i*1.6f*face.Scale))g.DrawPath(edge,clip);
                        }
                        g.SetClip(clip);g.DrawImageUnscaled(still,0,0);
                        using(var band=new LinearGradientBrush(new PointF(0,h-pad-17*face.Scale),new PointF(0,h-pad+1),Color.FromArgb(0,255,255,255),Color.FromArgb(60,255,244,239)))
                            g.FillRectangle(band,0,h-pad-17*face.Scale,b.Width,17*face.Scale);
                        g.ResetClip();
                        using(var pen=new Pen(Color.FromArgb(88,255,255,255),face.Scale))g.DrawPath(pen,clip);
                    }
                }
                Blit(b);
            }
        }
    }
    void Expand(){Expand(-1);}
    void Expand(int source){
        StopMotion();s.Big=!s.Big;face.Hot=-1;face.Hover=-1;
        var sc=Screen.FromControl(this);float before=face.Scale;Fit(sc);
        if(before!=face.Scale){Remember();Place();Remember();return;}
        if(s.Big){
            var area=sc.WorkingArea;
            int bottom=area.Bottom-(int)Math.Ceiling((Face.Large+20)*face.Scale);
            int y=Clamp(Top,area.Top,bottom);
            if(Top!=y){Top=y;face.Lens.Origin=new Point(Left+(int)(10*face.Scale),Top+(int)(10*face.Scale));PrepareGlass();}
        }
        Play(s.Big?2:3,-1,null,source);Remember();
    }
    void Pick(string period){
        Stats was=face.A;s.Period=period;face.Page=0;face.Hover=-1;face.Hot=-1;ReloadStats();
        Save();Play(4,-1,was);
    }
    void Period(){
        if(periods!=null)periods.Dispose();periods=MenuBox();
        foreach(string label in new[]{"Today","7 days","30 days","All time"}){string captured=label;Item(periods,label,()=>Pick(captured),label==s.Period);}
        periods.Items.Add(new ToolStripSeparator());
        foreach(var m in face.A.Months.Take(6)){string captured=m.Name;Item(periods,captured,()=>Pick(captured),captured==s.Period);}
        periods.Show(PointToScreen(new Point((int)(330*face.Scale),(int)(56*face.Scale))),ToolStripDropDownDirection.BelowLeft);
    }
    internal static int ArrowTarget(int x,int y,bool limits,int page,int count,int perPage){
        if(limits){
            if(count<2||y<362||y>388)return -1;
            int dy=y-375;
            if((x-264)*(x-264)+dy*dy<=169)return 50;
            if((x-342)*(x-342)+dy*dy<=169)return 51;
        }else if(y>=577&&y<=604&&count>perPage){
            if(x>=126&&x<=156&&page>0)return 20;
            if(x>=220&&x<=250&&(page+1)*perPage<count)return 21;
        }
        return -1;
    }
    int Target(Point p){
        int x=(int)(p.X/face.Scale)-10,y=(int)(p.Y/face.Scale)-10;
        if(y>=15&&y<=45){
            if(x>=328&&x<=358)return 11;
            if(x>=321-(s.Period.Length>8?102:91)&&x<=321)return 10;
        }
        if(y>=138&&y<231&&x>=12&&x<=364)return 12;
        if(y>246&&y<300&&x>=14&&x<362&&face.A.Providers.Count>0)return 40+((x-14)*face.A.Providers.Count/348);
        if(y>=305&&y<=360&&x>=14&&x<362)return 13;
        if(s.Big){
            y-=71;
            if(y>=311&&y<=346&&x>=15&&x<361)return Face.Order[Clamp((x-17)/57,0,5)];
            if(s.Tab==5&&y>=362&&y<=388)return ArrowTarget(x,y,true,0,face.Peers().Length,1);
            if(s.Tab==5&&y>=567&&y<=596&&x>=262&&x<=353&&face.Quota!=null){
                if(face.Quota.Provider=="Codex"&&!face.Quota.Current&&face.A.Rates.Any(q=>q.Current))return 53;
                if(face.Quota.Provider=="Antigravity"||face.Quota.Provider=="Claude Code")return 52;
            }
            if(s.Tab!=0&&s.Tab!=5&&y>=576)return ArrowTarget(x,y,false,face.Page,face.Items.Count,face.PerPage);
            if(s.Tab==2&&y>=384&&y<576&&face.Page*4+(y-384)/48<face.Items.Count)return 30+(y-384)/48;
            if(s.Tab==4&&y>=384&&y<576&&face.Page*6+(y-384)/32<face.Items.Count)return 30+(y-384)/32;
        }
        return -1;
    }
    void SetHint(string value){
        if(closing||value==tooltip)return;
        if(tooltip!=null&&IsHandleCreated)help.Hide(this);
        tooltip=value;help.SetToolTip(this,value??"");
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(pressed){
            var cur=Cursor.Position;
            if((hit<0||(hit>=40&&hit<50))&&(drag||Math.Abs(cur.X-down.X)+Math.Abs(cur.Y-down.Y)>4)){
                drag=true;SetWindowPos(Handle,IntPtr.Zero,anchor.X+cur.X-down.X,anchor.Y+cur.Y-down.Y,0,0,NOACTIVATE|NOSIZE|4);
            }
            return;
        }
        int t=Target(e.Location),i=-1;
        Cursor=t==12?Cursors.Cross:t>=0?Cursors.Hand:Cursors.SizeAll;
        if(t==12)i=Clamp((int)Math.Round((e.X/face.Scale-33)*(face.A.Chart.Count-1)/330),0,face.A.Chart.Count-1);
        float mx=e.X/face.Scale-10,my=e.Y/face.Scale-10;
        SetHint(face.TooltipAt((int)mx,(int)my));
        bool shine=animate&&!s.Solid&&!face.HighContrast&&(Math.Abs(face.CursorX-mx)>10||Math.Abs(face.CursorY-my)>10);
        if(shine){face.CursorX=mx;face.CursorY=my;}
        if(t!=face.Hot||face.Hover!=i||shine){face.Hot=t;face.Hover=i;PaintNow();}
    }
    protected override void OnMouseLeave(EventArgs e){SetHint(null);face.CursorX=-1000;face.Hover=-1;face.Hot=-1;PaintNow();}
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        StopMotion();Capture=true;pressed=true;down=Cursor.Position;anchor=Location;hit=Target(e.Location);face.Press=hit;PaintNow();
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button==MouseButtons.Right){actions.Show(PointToScreen(e.Location));return;}
        if(!pressed)return;
        pressed=false;Capture=false;face.Press=-1;
        if(drag){drag=false;Remember();Place();Remember();return;}
        if(hit!=Target(e.Location)){PaintNow();return;}
        if(hit==10){PaintNow();Period();}
        else if(hit==11)Expand();
        else if(hit==53){
            s.FollowLatest=true;s.SelectedQuota=null;face.SelectSource(null);Save();Play(5,5);
        }
        else if(hit==52){
            if(face.Quota!=null&&face.Quota.Provider=="Antigravity")SyncPanel();else Setup();
        }
        else if(hit==50||hit==51){
            var peers=face.Peers();
            if(peers.Length>1){
                int slot=Array.IndexOf(peers,face.Source);
                int direction=hit==50?-1:1;
                Choose(peers[(slot+peers.Length+direction)%peers.Length]);Play(5,5,direction:direction);
            }
        }
        else if(hit==13||(hit>=40&&hit<50)){
            int old=s.Tab,source=face.ProviderSlot();s.Tab=5;face.Page=0;
            if(hit>=40&&hit-40<face.A.Providers.Count){
                string name=face.A.Providers[hit-40].Name;
                if(name=="Codex"){s.FollowLatest=true;s.SelectedQuota=null;face.SelectSource(null);Save();}
                else Choose(face.A.Rates.FindIndex(r=>r.Provider==name));
            }
            if(!s.Big)Expand(source);else{Save();Play(5,old,null,source);}
            if(face.Quota!=null&&face.Quota.Provider=="Antigravity")SyncPanel();
            if(face.Quota!=null&&face.Quota.Provider=="Codex"&&DateTime.UtcNow-quota.LastAttempt>TimeSpan.FromSeconds(30))CheckIdentity(true);
        }
        else if(hit>=0&&hit<=5){int old=s.Tab;s.Tab=hit;face.Page=0;Save();Play(5,old);}
        else if(hit==20||hit==21){
            int next=Clamp(face.Page+(hit==20?-1:1),0,(face.Items.Count-1)/face.PerPage);
            if(next!=face.Page){face.Page=next;Play(5,s.Tab);}
        }
        else if(hit>=30&&hit-30+face.Page*face.PerPage<face.Items.Count){string m=face.Items[hit-30+face.Page*face.PerPage].Name;
            if(s.Tab==2){
                int target=face.A.Rates.IndexOf(face.Items[hit-30+face.Page*face.PerPage].Account);
                if(target>=0){s.Tab=5;face.Page=0;Choose(target);Play(5,2);}
            }else{s.Tab=0;Pick(m);}}
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e){if(e.Button==MouseButtons.Left&&Target(e.Location)<0)Expand();}
    protected override void WndProc(ref Message m){
        if(ready&&TaskbarReady!=0&&m.Msg==TaskbarReady)Post(delegate{if(Visible){Place();Stack();}});
        if(ready && Wake!=0 && m.Msg==Wake){if(!Visible)Toggle();else{Place();Stack();}return;}
        if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
        if(m.Msg==0x112 && (m.WParam.ToInt32()&0xfff0)==0xf020)return;
        if(ready&&m.Msg==0x02E0){if(!drag)Post(Place);return;}
        base.WndProc(ref m);
        if(ready&&m.Msg==5&&m.WParam.ToInt64()==1&&!s.Hidden)Post(delegate{WindowState=FormWindowState.Normal;Stack();});
    }
    protected override void OnFormClosed(FormClosedEventArgs e){
        closing=true;SystemEvents.DisplaySettingsChanged-=Display;SystemEvents.PowerModeChanged-=Power;
        SystemEvents.UserPreferenceChanged-=PreferenceChanged;SystemEvents.SessionEnding-=Ending;
        Interlocked.Increment(ref glassGeneration);
        lock(glassLock){if(pendingGlass!=null)pendingGlass.Dispose();pendingGlass=null;}
        StopMotion();quotaTimer.Dispose();poll.Stop();delay.Stop();motion.Dispose();poll.Dispose();delay.Dispose();
        foreach(var w in watchers)w.Dispose();
        face.Lens.Dispose();tray.Visible=false;tray.Dispose();icon.Dispose();actions.Dispose();if(periods!=null)periods.Dispose();
        menuFont.Dispose();help.Dispose();
        base.OnFormClosed(e);
    }
    [STAThread]static void Main(){
#if DEMO
        if(Environment.GetCommandLineArgs().Contains("--render")){
            try{Demo.Isolate();Demo.RenderRequested();}
            catch{Environment.ExitCode=1;}
            finally{Demo.Cleanup();}
            return;
        }
#endif
        Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("en-US");
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e){Store.Error(e.Exception);};
        bool first;
        using(var mutex=new Mutex(true,Instance,out first)){
            if(!first){if(!login)PostMessage(new IntPtr(65535),Wake,IntPtr.Zero,IntPtr.Zero);return;}
            try{
#if DEMO
                Demo.Isolate();
#endif
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                using(var bank=new Bank())Application.Run(bank);
            }catch(Exception e){Store.Error(e);Environment.ExitCode=1;}
#if DEMO
            finally{Demo.Cleanup();}
#endif
        }
    }
}
