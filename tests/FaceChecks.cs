using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;

// Render only synthetic counters. No provider connections or desktop capture.
static class FaceChecks {
    static void Check(bool ok,string label){
        if(!ok)throw new InvalidOperationException("Face regression: "+label);
    }
    static void CheckGlass(){
        var view=new Face{S=new Settings(),A=new Stats(new Index(),"All time"),Loading=false};
        using(view.Lens){
            view.Lens.TestPath=Demo.Backdrop();
            Check(view.Lens.Refresh(),"load synthetic static wallpaper");
            foreach(float scale in new[]{1f,1.25f,1.5f,2f}){
                view.Scale=scale;
                foreach(bool big in new[]{false,true}){
                    view.S.Big=big;
                    using(var frame=view.Render()){
                        int x=(int)((Face.Pad+10)*scale),y=(int)((Face.Pad+110)*scale);
                        int alpha=frame.GetPixel(x,y).A;
                        Check(alpha>=140&&alpha<=195,"live glass must transmit the actual background");
                        Check(frame.GetPixel(0,0).A==0,"transparent outer corner");
                        using(var background=new Bitmap(frame.Width,frame.Height))
                        using(var g=Graphics.FromImage(background)){
                            g.Clear(Color.Red);g.DrawImageUnscaled(frame,0,0);
                            var first=background.GetPixel(x,y);
                            g.Clear(Color.Blue);g.DrawImageUnscaled(frame,0,0);
                            var second=background.GetPixel(x,y);
                            Check(first.R-second.R>=60&&second.B-first.B>=60,"same frame follows moving desktop");
                        }
                    }
                }
            }
            view.Scale=1;
            view.S.StaticRefraction=true;
            using(var frame=view.Render())Check(frame.GetPixel(20,120).A>225,"static refraction opt-in");
            view.S.StaticRefraction=false;
            using(var frame=view.Render())Check(frame.GetPixel(20,120).A<=195,"ignore cached lens on toggle");
            view.S.StaticRefraction=true;view.Lens.TestPath=Path.Combine(Store.Dir,"missing.png");
            Check(view.Lens.Refresh()&&!view.Lens.HasWallpaper,"drop missing wallpaper");
            using(var frame=view.Render())Check(frame.GetPixel(20,120).A<=195,"missing image falls back to live");
            view.S.Solid=true;
            using(var frame=view.Render())Check(frame.GetPixel(20,120).A==255,"solid glass off");
            view.S.Solid=false;view.S.StaticRefraction=false;view.HighContrast=true;
            using(var frame=view.Render())Check(frame.GetPixel(20,120).A==255,"high contrast stays opaque");
        }
    }
    public static void RunSuite(){
        string home=Store.Home,dir=Store.Dir;
        var culture=Thread.CurrentThread.CurrentCulture;
        try{
            Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("en-US");
            Store.Home=Store.Dir=Path.Combine(Path.GetTempPath(),"TokenBank-Face-"+Guid.NewGuid().ToString("N"));
            Check(Face.Short(-1)=="0"&&Face.Short(0)=="0","negative and zero");
            Check(Face.Short(999949)=="999.9K"&&Face.Short(999950)=="1M"&&Face.Short(999999)=="1M","thousands rounding");
            Check(Face.Short(999999999)=="1.00B"&&Face.Short(999999999999)=="1T"&&Face.Short(1500000000000)=="1.5T","millions to trillions");
            Check(Face.BarWidth(330,1,1.0176f)==330&&Face.BarWidth(191,1.2,1)==191,"spring overshoot");
            Check(Face.BarWidth(191,1e-10,1)==0&&Face.BarWidth(32,-1,1)==0,"tiny and negative bars");
            for(int i=0;i<=100;i++){
                float t=i*.01f;
                float grow=Face.UnitExtent(25,275,t),shrink=Face.UnitExtent(275,25,t);
                Check(grow>=24.999f&&grow<=275.001f&&shrink>=24.999f&&shrink<=275.001f,"counter unit bounded");
                if(t>=.17f)Check(grow==275,"unit clears incoming digits");
                if(t<=.38f)Check(shrink==275,"unit clears outgoing digits");
            }
            Demo.Isolate();
            try{CheckGlass();}finally{Demo.Cleanup();}
            Store.Home=Store.Dir=Path.Combine(Path.GetTempPath(),"TokenBank-Face-"+Guid.NewGuid().ToString("N"));
            var view=new Face{
                S=new Settings{Period=null,Big=true,Tab=1,Solid=true},
                A=new Stats(new Index(),"All time"),Checked=DateTime.Now,Loading=false
            };
            using(view.Lens){
                var a=view.A;
                a.Providers.Clear();a.Rates.Clear();a.Accounts.Clear();
                a.Missing=false;
                a.Models.Add(new Group("dominant","100%",500000000));
                const string name="anthropic/claude-opus-4-5-20251101-long-test-version";
                a.Models.Add(new Group(name,"<0.1%",500));
                a.All=new Count{Fresh=500000000};
                view.Phase=.055001f;
                using(var frame=view.Render())Check(frame.Width==Face.W+2*Face.Pad&&view.S.Period=="All time","entry with tiny model");
                view.Phase=1;
                a.Models[1].Amount=1;a.All=new Count{Read=10000000000};
                Check(view.TooltipAt(64,71+432)==name,"full model name");
                var seen=DateTime.UtcNow.AddDays(-1);
                var pair=new Limits{Key="Codex 1",Name="Codex  /  Account 1",Current=true,Plan="Team",
                    Email="a.very.long.synthetic.address.for.layout@example.org",
                    Week=new Meter{Minutes=10080,Seen=seen.Ticks,Reset=seen.AddDays(6).Ticks,Used=99.999999999}};
                a.Rates.Add(pair);
                a.Accounts.Add(new Group("Account 1","1 session",1){Account=pair});
                a.Recent.Add(new Group("Codex","Dec 23  18:00",1){Account=pair});
                a.Errors=1;
                Check(view.TooltipAt(148,30)!=null,"error dot hint");
                Check(view.TooltipAt(70,318)==pair.Email,"quota label");
                a.Streak=1111;
                a.Chart.Clear();
                a.Chart.Add(new Group("Dec 20","",-8));a.Chart.Add(new Group("Dec 21","",0));
                view.Hover=1;
                foreach(float scale in new[]{1f,1.25f,2f}){
                    view.Scale=scale;
                    foreach(int tab in new[]{1,2,3,5,0}){
                        view.S.Tab=tab;
                        view.S.HideEmails=true;
                        int row=71+(tab==2?401:tab==3?400:365);
                        if(tab==2||tab==3||tab==5)Check(view.TooltipAt(65,row)=="Account 1","private account tooltip");
                        Check(view.TooltipAt(65,318)=="Account 1","private quota tooltip");
                        view.S.HideEmails=false;
                        view.Slide=tab==0?1.0176f:1;
                        using(var frame=view.Render()){
                            Check(frame.Height==Math.Ceiling((Face.Large+2*Face.Pad)*scale),"DPI rendering");
                            if(tab==0&&scale==1){
                                int y=Face.Pad+71+397;
                                Check(frame.GetPixel(Face.Pad+350,y).B>200&&frame.GetPixel(Face.Pad+356,y).B<100,"cache bar clipped to rail");
                                Check(frame.GetPixel(Face.Pad+120,Face.Pad+209).R<70,"empty sparkline");
                            }
                        }
                    }
                }
                view.Scale=1;view.S.Solid=false;view.HighContrast=true;
                using(var frame=view.Render())Check(!view.S.Solid,"contrast override does not change preferences");
                view.S.Tab=5;view.S.HideEmails=true;
                a.Chart[0].Amount=1;
                foreach(int direction in new[]{-1,1}){
                    view.BrowseDirection=direction;
                    foreach(float t in new[]{0f,.15f,.45f,1f}){
                        view.Phase=t;view.Hover=t==1?0:1;
                        using(var frame=view.Render())Check(frame.Width==Face.W+2*Face.Pad,"account motion and chart focus");
                        Check(view.TooltipAt(60,436)=="Account 1","private account during motion");
                    }
                }
            }
        }finally{
            Store.Home=home;Store.Dir=dir;Thread.CurrentThread.CurrentCulture=culture;
        }
        Console.WriteLine("PASS widget rendering, quotas, rounding, tooltips and high contrast");
    }
}
