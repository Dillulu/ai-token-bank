using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

// Only compiled into the demo. No index refresh, provider calls or desktop capture.
static class Demo {
    static bool Flag(string name){return Environment.GetCommandLineArgs().Contains("--"+name);}
    static string owned;
    public static void Cleanup(){
        try{CleanupOwned();}
        catch(IOException){}
        catch(UnauthorizedAccessException){}
    }
    static void CleanupOwned(){
        string path=owned;
        owned=null;
        if(String.IsNullOrEmpty(path)||!Directory.Exists(path))return;
        if(!String.Equals(Path.GetDirectoryName(path),Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase)
            ||!Path.GetFileName(path).StartsWith("TokenBankDemo-",StringComparison.Ordinal)||!Store.SafePath(path))return;
        foreach(string name in new[]{"sample.png","window.json","errors.log","antigravity-limits.json","claude-limits.json"}){
            string file=Path.Combine(path,name);
            if(Store.SafePath(file)&&File.Exists(file))File.Delete(file);
        }
        if(!Directory.EnumerateFileSystemEntries(path).Any())Directory.Delete(path);
    }
    public static void Isolate(){
        Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("en-US");
        Store.Dir=Store.Home=Path.Combine(Path.GetTempPath(),"TokenBankDemo-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Store.Dir);owned=Store.Dir;
        Identity.Current=null;
        Identity.Known.Clear();
    }
    public static string Backdrop(){
        string file=Path.Combine(Store.Dir,"sample.png");
        using(var image=new Bitmap(1280,720))
        using(var g=Graphics.FromImage(image))
        using(var wash=new LinearGradientBrush(new Rectangle(0,0,1280,720),Color.FromArgb(23,29,63),Color.FromArgb(123,54,122),28)){
            g.FillRectangle(wash,0,0,1280,720);
            for(int i=0;i<6;i++)using(var brush=new SolidBrush(Color.FromArgb(75,228,56+i*19,63+i*18)))
                g.FillEllipse(brush,800+i*31,-400,460,700+i*54);
            if(Flag("light"))g.Clear(Color.White);
            if(Flag("dark"))g.Clear(Color.Black);
            image.Save(file,ImageFormat.Png);
        }
        return file;
    }
    static Meter Window(int minutes,int used,int offset){
        var now=DateTime.UtcNow;
        return new Meter{Seen=(Flag("expired")?now.AddHours(-1):now).Ticks,Minutes=minutes,Used=used,
            Reset=(Flag("expired")?now.AddMinutes(-5):now.AddMinutes(offset)).Ticks};
    }
    static Limits Report(string key,int i){
        return new Limits{Key=key,Name=key,Short=Window(300,i==1?100:17+i*6,50+i*9),
            Week=Window(10080,i==2?0:12+i*4,1350+i*123)};
    }
    public static Index Create(){
        var ix=new Index();
        if(Flag("empty"))return ix;
        var random=new Random(83);
        for(int i=0;i<10;i++){
            string name=i<7?"Codex":i==7?"Antigravity":i==8?"OpenCode":"Claude Code";
            string id="sample-"+i;
            var s=new Session{Kind=name,Id=id,Backend=i==8?"local":null};
            ix.Files[id]=s;
            if(i<7){
                ix.Accounts.Add(id);
                s.Account=id;
                var active=i==(Flag("switch")?3:0);
                if(active)Identity.Current=id;
                Identity.Known[id]=new Profile{Key=id,Current=active,Space=i%2==0?"Workspace":"Personal",
                    Plan=i%2==0?"Team":"Plus",Label=i==0?"alex@example.com":i==3?"long.test.address.for.layout@example.org":"sample"+i+"@example.org",
                    Report=Flag("missing")?null:Report("Sample",i)};
            }
            for(int d=120;d>=0;d--){
                long n=random.Next(800,65000)*(1+(d%7)/2);
                var row=new Hour{At=DateTime.Today.AddDays(-d).AddHours(d==0?0:d%24).Ticks,
                    Model=d%11==0?"provider/long-model-name-with-a-version-2026-12-01":"demo-model-"+(d%11),Fresh=n,Read=n*3,Output=n/7,Think=n/20};
                if(i==9){s.Note(row.At);s.Claude[d.ToString()]=row;}
                else s.Record(row.At,row,row.Model);
            }
        }
        if(!Flag("missing")){
            Store.Save("antigravity-limits.json",new[]{Report("Antigravity Gemini",3),Report("Antigravity Claude",4)});
            Store.Save("claude-limits.json",new[]{Report("Claude Code",1)});
        }
        return ix;
    }
    public static bool RenderRequested(){
        if(!Flag("render"))return false;
        var target=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"previews");
        if(!Store.SafePath(target))throw new IOException("Invalid preview directory");
        Directory.CreateDirectory(target);
        var face=new Face{A=new Stats(Create(),"All time"),S=new Settings(),Loading=false,Checked=DateTime.Now};
        face.S.StaticRefraction=!Flag("live");
        face.Lens.TestPath=Backdrop();
        if(face.S.StaticRefraction)face.Lens.Refresh();
        try{
            Action<string> save=delegate(string name){
                string file=Path.Combine(target,name+".png");
                if(!Store.SafePath(file))throw new IOException("Invalid preview path");
                using(var b=face.Render())b.Save(file,ImageFormat.Png);
            };
            save("compact");
            if(Flag("design")){
                face.Hover=face.A.Chart.Count/2;
                save("scrub");
                face.Hover=-1;
                face.Hot=face.Press=40;
                save("pressed");
                face.Hot=face.Press=-1;
                face.S.HideEmails=true;save("private");face.S.HideEmails=false;
                face.HighContrast=true;save("contrast");face.HighContrast=false;
                face.Scale=2;save("compact-2x");face.Scale=1;
                var original=face.A;
                face.A=new Stats(new Index(),"Today"){All=new Count{Fresh=735},Missing=false};
                face.Prior=original;
                for(int i=0;i<=5;i++){face.Phase=i/5f;save("digits-"+i);}
                face.A=original;face.Prior=null;
            }
            face.S.Big=true;
            for(int tab=0;tab<6;tab++){face.S.Tab=tab;save(Face.Tabs[tab]);}
            face.S.Solid=true;save("solid");face.S.Solid=false;
            face.Source=1;save("browse");
            if(Flag("design")){
                face.BrowseDirection=1;
                for(int i=0;i<=4;i++){face.Phase=i/4f;save("account-"+i);}
                face.BrowseDirection=0;
            }
            face.SelectSource("Antigravity");
            face.FromProvider=0;
            for(int i=0;i<=4;i++){face.Phase=i/4f;save("motion-"+i);}
        }finally{face.Lens.Dispose();}
        return true;
    }
}
