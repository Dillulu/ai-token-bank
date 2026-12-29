using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

class Face {
    public const int W=376,Small=373,Large=721,Pad=10;
    public Settings S;public Stats A;public int Page,Hover=-1,Hot=-1;
    public bool Loading;public DateTime Checked;
    public float Reveal=1,Scale=1,Slide=1,CursorX=-1000,CursorY=-1000,OldTab=-1,Flash=0;
    public float Phase=1;
    public int FromProvider=-1;
    public int BrowseDirection=0;
    public int ProviderSlot(){var q=Quota;return q==null?-1:A.Providers.FindIndex(p=>p.Name==q.Provider);}
    float Ease(float delay){
        float p=Math.Max(0,Math.Min(1,(Phase-delay)/(1-delay)));
        return 1-(1-p)*(1-p)*(1-p);
    }
    public int Press=-1,Source=0;
    public string SyncNote="";
    public bool Syncing=false;
    public void SelectSource(string key){
        if(String.IsNullOrEmpty(key)){Source=0;return;}
        int selected=A.Rates.FindIndex(r=>r.Key==key);
        if(selected<0)selected=A.Rates.FindIndex(r=>r.Provider==key||key.StartsWith(r.Provider+" "));
        Source=Math.Max(0,selected);
    }
    public int[] Peers(){
        var q=Quota;
        return q==null?new int[0]:Enumerable.Range(0,A.Rates.Count).Where(i=>A.Rates[i].Provider==q.Provider).ToArray();
    }
    public Glass Lens=new Glass();
    public Stats Prior=null;
    public bool HighContrast=false;
    bool Solid{get{return HighContrast||S.Solid;}}
    static readonly string[] families={
        Available("Inter","Segoe UI"),
        Available("Inter Medium","Segoe UI Semibold"),
        Available("Inter SemiBold","Segoe UI Semibold")
    };
    static string Available(string name,string fallback){
        using(var font=new Font(name,12,FontStyle.Regular,GraphicsUnit.Pixel))
            return String.Equals(name,font.Name,StringComparison.OrdinalIgnoreCase)?name:fallback;
    }
    static string Family(int w){return families[w];}
    float Measure(string text,float size,int weight){
        using(var f=new Font(Family(weight),size,FontStyle.Regular,GraphicsUnit.Pixel))
            return g.MeasureString(text,f,2000,StringFormat.GenericTypographic).Width;
    }
    public static readonly int[] Order={0,5,1,2,3,4};
    public static int Slot(int tab){return Array.IndexOf(Order,tab);}
    public Limits Quota{get{return A.Rates.Count==0?null:A.Rates[Math.Max(0,Math.Min(Source,A.Rates.Count-1))];}}
    void Capsule(float x,float y,float w,float h,int level){
        using(var p=Box(x,y,w,h,h/2))
        using(var brush=new LinearGradientBrush(new PointF(0,y-1),new PointF(0,y+h+1),C("FFFFFF",level+16),C("FFFFFF",level)))
        using(var edge=new LinearGradientBrush(new PointF(0,y-1),new PointF(0,y+h+1),C("FFFFFF",80),C("FFFFFF",20)))
        using(var pen=new Pen(edge,1)){g.FillPath(brush,p);g.DrawPath(pen,p);}
    }
    public static string[] Tabs={"Usage","Models","Accounts","Recent","Months","Limits"};
    public int PerPage{get{return S.Tab==2?4:6;}}
    const string Mint="86F5C6";
    string Label(Limits l){
        return !S.HideEmails&&!String.IsNullOrEmpty(l.Email)?l.Email:(l.Name??"Account").Replace("Codex  /  ","");
    }
    // Coordinates are local, in logical pixels, after removing the outer padding.
    public string TooltipAt(int x,int y){
        if(A==null||S==null)return null;
        if(A.Errors>0&&Math.Abs(x-148)<=8&&Math.Abs(y-30)<=8)
            return "Some usage records could not be read. Right-click to refresh.";
        if(y>=306&&y<=329&&x>=22&&x<=212&&Quota!=null&&Quota.Provider=="Codex")return Label(Quota);
        if(!S.Big)return null;
        y-=71;
        if(S.Tab==5&&Quota!=null&&Quota.Provider=="Codex"&&x>=22&&x<248&&y>=353&&y<=376)return Label(Quota);
        if(S.Tab!=1&&S.Tab!=2&&S.Tab!=3)return null;
        int top=S.Tab==2?386:385,step=S.Tab==2?48:32;
        if(x<22||x>(S.Tab==1?211:173)||y<top||y>=top+PerPage*step)return null;
        int row=Page*PerPage+(y-top)/step;
        if(row<0||row>=Items.Count)return null;
        var item=Items[row];
        return S.Tab==1?item.Name:item.Account==null?null:Label(item.Account);
    }
    void Beacon(float x,float y){
        if(!HighContrast)Glow(x,y,7,7,Mint,55);
        Dot(x,y,3.3f,Mint);Dot(x-1,y-1,1.2f,White,203);
    }
    public List<Group> Items {get{return S.Tab==1?A.Models:S.Tab==2?A.Accounts:S.Tab==3?A.Recent:A.Months;}}
    Graphics g;
    const string White="F9F8F6",Soft="E9E7E9",Dim="CFCCD3",Amber="FFCB9E",Ice="A4E4FF";
    static Color C(string s,int alpha=255){return Color.FromArgb(alpha,ColorTranslator.FromHtml("#"+s));}
    static GraphicsPath Box(float x,float y,float w,float h,float r){
        // GDI+ rejects zero-size arcs, including radii rounded to zero mid-transition.
        var p=new GraphicsPath();
        if(!(w>=.5f&&h>=.5f)||float.IsInfinity(w)||float.IsInfinity(h))return p;
        float d=Math.Min(Math.Min(w,h),r*2);
        if(!(d>=1)){p.AddRectangle(new RectangleF(x,y,w,h));return p;}
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    void Rect(float x,float y,float w,float h,float r,string color,int a=255){
        if(!(w>=.5f&&h>=.5f))return;
        using(var b=new SolidBrush(C(color,a)))using(var p=Box(x,y,w,h,r))g.FillPath(b,p);
    }
    void Dot(float x,float y,float r,string c,int a=255){
        using(var b=new SolidBrush(C(c,a)))g.FillEllipse(b,x-r,y-r,2*r,2*r);
    }
    void Line(float x,float y,float xx,float yy,string c,int a=255,float width=1){
        using(var pen=new Pen(C(c,a),width){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,x,y,xx,yy);
    }
    void Text(string s,float x,float y,float size,string color=White,int weight=0,float w=0,int align=0,int alpha=255){
        if(String.IsNullOrEmpty(s)||alpha<=0)return;
        using(var b=new SolidBrush(C(color,alpha)))using(var fmt=(StringFormat)StringFormat.GenericTypographic.Clone()){
            fmt.FormatFlags=StringFormatFlags.NoWrap|StringFormatFlags.NoClip;fmt.Trimming=StringTrimming.EllipsisCharacter;
            fmt.Alignment=align==0?StringAlignment.Near:align==1?StringAlignment.Far:StringAlignment.Center;
            fmt.LineAlignment=StringAlignment.Center;
            var family=Family(weight);
            using(var f=new Font(family,size,FontStyle.Regular,GraphicsUnit.Pixel)){
                if(w==0)w=400;
                var r=new RectangleF(align==0?x:align==1?x-w:x-w/2,y-size,w,size*2);
                g.DrawString(s,f,b,r,fmt);
            }
        }
    }
    public static string Short(long x){
        // Promote at the first value that would round up to 1000 in each unit.
        if(x<0)return "0";
        if(x>=999995000000L)return (x/1e12).ToString("0.##")+"T";
        if(x>=999995000L)return (x/1e9).ToString("0.00")+"B";
        if(x>=999950L)return (x/1e6).ToString("0.##")+"M";
        if(x>=1000)return (x/1e3).ToString("0.#")+"K";
        return x.ToString();
    }
    internal static float BarWidth(float track,double ratio,float progress){
        double fill=track*Math.Max(0,Math.Min(1,ratio))*Math.Max(0,Math.Min(1,progress));
        return fill>=.5?(float)fill:0;
    }
    static string Money(double x){return "$"+x.ToString("N2",CultureInfo.GetCultureInfo("en-US"));}
    void Glow(float x,float y,float rx,float ry,string color,int a){
        using(var p=new GraphicsPath()){
            p.AddEllipse(x-rx,y-ry,rx*2,ry*2);
            using(var b=new PathGradientBrush(p){CenterColor=C(color,a),SurroundColors=new[]{C(color,0)}})g.FillPath(b,p);
        }
    }
    void Mark(float x,float y,float scale){
        var save=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);
        for(int i=2;i>=0;i--){
            using(var p=new GraphicsPath()){
                float v=i*5.1f+(i-1)*(1-Reveal)*5;
                p.AddPolygon(new[]{new PointF(0,v-5),new PointF(10,v),new PointF(0,v+5),new PointF(-10,v)});
                var col=i==2?"C9360A":i==1?"FF641D":"FFAE66";
                using(var pen=new Pen(C(col),2.3f){LineJoin=LineJoin.Round})using(var b=new SolidBrush(C(col))){
                    g.FillPath(b,p);g.DrawPath(pen,p);
                }
            }
        }
        g.Restore(save);
    }
    public Bitmap Badge(){
        var b=new Bitmap(32,32,PixelFormat.Format32bppPArgb);
        using(g=Graphics.FromImage(b)){g.SmoothingMode=SmoothingMode.AntiAlias;Mark(16,9,1.28f);}return b;
    }
    void Flame(float x,float y){
        var st=g.Save();g.TranslateTransform(x,y);
        using(var p=new GraphicsPath()){
            p.AddBezier(0,7,-7,7,-7,0,-4,-3);p.AddBezier(-4,-3,-4,0,-2,0,-2,-2);
            p.AddBezier(-2,-2,0,-5,-1,-7,-1,-8);p.AddBezier(-1,-8,7,-4,8,6,0,7);
            using(var b=new LinearGradientBrush(new Point(0,-8),new Point(0,7),C("FF5821"),C("FFB461")))g.FillPath(b,p);
        }
        g.Restore(st);
    }
    void Logo(float x,float y,string name){
        var save=g.Save();g.TranslateTransform(x,y);
        if(name=="Codex"){
            using(var p=new GraphicsPath()){
                p.AddBezier(-6,7,-13,7,-13,-3,-7,-4);p.AddBezier(-7,-4,-5,-11,5,-11,7,-4);
                p.AddBezier(7,-4,13,-3,13,7,6,7);p.CloseFigure();
                using(var pen=new Pen(C(Ice),1.8f){LineJoin=LineJoin.Round})g.DrawPath(pen,p);
            }
            Line(-4,-2,-1,0.5f,Ice,255,1.45f);Line(-4,3,-1,0.5f,Ice,255,1.45f);Line(1,3,4,3,Ice,255,1.45f);
        }else if(name=="Antigravity"){
            using(var p=new GraphicsPath()){
                p.AddBezier(-10,7,-4,6,-4,-8,0,-8);p.AddBezier(0,-8,4,-8,4,6,10,7);
                using(var b=new LinearGradientBrush(new Point(-11,0),new Point(11,0),C("70BEFF"),C("FF8052"))){
                    b.InterpolationColors=new ColorBlend{Colors=new[]{C("79BCFF"),C("8D92FF"),C("F7827A"),C("FFD274")},Positions=new[]{0,.38f,.75f,1}};
                    using(var pen=new Pen(b,3.6f){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawPath(pen,p);
                }
            }
        }else if(name=="OpenCode"){
            Rect(-9,-10,18,20,2,"E8E6DF");Rect(-4,-5,8,10,1,"19181C");
            Rect(-4,-5,8,4,1,"79777B");
        }else for(int i=0;i<7;i++){
            double a=i*Math.PI/7;float dx=(float)Math.Cos(a)*8,dy=(float)Math.Sin(a)*8;Line(-dx,-dy,dx,dy,Amber,255,2);
        }
        g.Restore(save);
    }
    void Counter(string total,float size){
        if(Prior==null||Prior.Missing||Phase>=1||total=="—"){Text(total,21,83,size,White,2);return;}
        var old=Prior.All.Total.ToString("N0",CultureInfo.GetCultureInfo("en-US"));
        var state=g.Save();g.SetClip(new RectangleF(19,61,282,46),CombineMode.Intersect);
        float priorSize=Math.Min(41,41*275/Math.Max(1,Measure(old,41,2)));
        float dir=A.All.Total<Prior.All.Total?-1:1;
        for(int k=0;k<Math.Max(old.Length,total.Length);k++){
            float z=Ease(.20f*k/Math.Max(old.Length,total.Length));
            if(k<old.Length&&z<1){
                float x=k==0?0:Measure(old.Substring(0,k),priorSize,2);
                Text(old[k].ToString(),21+x,83-dir*36*z,priorSize,White,2,alpha:(int)(255*Math.Max(0,1-1.75f*z)));
            }
            if(k<total.Length){
                float x=k==0?0:Measure(total.Substring(0,k),size,2);
                Text(total[k].ToString(),21+x,83+dir*36*(1-z),size,White,2,alpha:(int)(255*Math.Max(0,1.75f*z-.75f)));
            }
        }
        g.Restore(state);
    }
    void Header(){
        Mark(33,25,1);
#if DEMO
        Text("Token Bank",54,31,15,White,2);
        Text("DEMO",156,31,10,Amber,2);
#else
        Text("Token Bank",54,31,15,White,2);
#endif
        if(A.Errors>0)Dot(148,30,3,"FF8855");
        float width=S.Period.Length>8?102:91;
        Capsule(321-width,Press==10?17:16,width,Press==10?27:29,Hot==10?37:16);
        Text(S.Period,321-width/2-7,30.5f,12,"E4E2E1",1,76,2);
        Line(301,29,304.5f,32.5f,Soft,255,1.5f);Line(304.5f,32.5f,308,29,Soft,255,1.5f);
        if(Hot==11)Capsule(328,15,30,30,Press==11?45:22);
        for(int d=-1;d<=1;d+=2){
            float a=S.Big?2:6,b=S.Big?7:1;
            Line(343+d*a,30-d*a,343+d*b,30-d*a,"D6D4D4",255,1.6f);
            Line(343+d*a,30-d*a,343+d*a,30-d*b,"D6D4D4",255,1.6f);
        }
        bool missing=A.Missing;
        string total=missing?"—":A.All.Total.ToString("N0",CultureInfo.GetCultureInfo("en-US"));
        float size=Math.Min(41,41*275/Math.Max(1,Measure(total,41,2)));
        Counter(total,size);
        // Keep the unit attached to the changing value, including during digit rolls.
        float extent=Measure(total,size,2),unitWidth=(float)Math.Ceiling(Measure("tokens",14,1))+3;
        if(Prior!=null&&!Prior.Missing&&Phase<1&&!missing){
            string old=Prior.All.Total.ToString("N0",CultureInfo.GetCultureInfo("en-US"));
            float previous=Math.Min(275,Measure(old,41,2));
            extent=UnitExtent(previous,extent,Phase);
        }
        Text("tokens",Math.Min(353-unitWidth,29+extent),83+size*.2f,14,Soft,1,unitWidth);
        string streak=A.Streak+" day streak";
        float flameX=341-Math.Min(126,Measure(streak,12.5f,1));
        float available=A.Streak>0?flameX-23-15:330;
        if(Hot>=40&&Hot-40<A.Providers.Count){
            var pr=A.Providers[Hot-40];
            Text(pr.NoCounters?"No token counts reported":pr.Amount.ToString("N0")+"   /   "+pr.Detail,23,121,12.5f,Amber,1,available);
        }else if(Hover>=0&&Hover<A.Chart.Count){
            var point=A.Chart[Hover];
            float dateWidth=Math.Min(76,(float)Math.Ceiling(Measure(point.Name,12.5f,1))+3);
            Text(point.Name,23,121,12.5f,Soft,1,dateWidth);
            Text(Math.Max(0,point.Amount).ToString("N0"),31+dateWidth,121,13,Amber,2,available-dateWidth-8);
        }else{
            string sub=S.Period=="Today"?A.Measured+" active sessions":S.Period.EndsWith("days")||S.Period=="All time"?"+"+Short(A.Today)+" today":A.Measured+" active sessions";
            Text(missing?(Loading?"Reading local activity…":"Waiting for token counts"):sub,23,121,13,Amber,1,available);
        }
        if(A.Streak>0){Text(streak,353,121,12.5f,Soft,1,126,1);Flame(flameX,120);}
    }
    internal static float UnitExtent(float previous,float current,float phase){
        // The trailing old digit can remain visible through 36% of the roll.
        // Make room before new digits enter, and wait for old ones before closing.
        float t=current>=previous?phase/.16f:(phase-.39f)/.48f;
        t=Math.Max(0,Math.Min(1,t));
        return previous+(current-previous)*t*t*(3-2*t);
    }
    void ChartMarker(PointF point,bool focused){
        float x=point.X,y=point.Y;
        if(focused){
            Line(x,142,x,208,"FFE7D5",HighContrast?196:106);
            Dot(x,y,7,"2A1C1C",190);
            using(var ring=new Pen(C("FFF1DD"),1.25f))g.DrawEllipse(ring,x-6.5f,y-6.5f,13,13);
        }else if(!HighContrast)Glow(x,y,10,10,"FF832F",65);
        Dot(x,y,focused?4:3.75f,"FF883E");Dot(x,y,1.95f,"FFF6E8");
    }
    void Spark(){
        var data=A.Chart;int n=data.Count;
        if(n==0)return;
        float left=23,right=353,bottom=206,high=60;
        var max=data.Max(t=>t.Amount);
        if(max<=0){
            Line(left,bottom,right,bottom,Dim,97,1);
            if(Hover>=0&&Hover<n)Dot(n==1?right:left+Hover*(right-left)/(n-1),bottom,3,Amber);
            if(n>1){Text(data[0].Name,left,223,11,Dim,1);Text(A.Caption,188,223,11,Dim,1,100,2);}
            Text(data[n-1].Detail=="Today"?"Today":data[n-1].Name,right,223,11,Dim,1,85,1);
            return;
        }
        var pts=data.Select((v,i)=>new PointF(n==1?right:left+i*(right-left)/(n-1),bottom-high*Math.Max(0,v.Amount)/max*Reveal)).ToList();
        if(n==1){ChartMarker(pts[0],Hover==0);Text(data[0].Name,right,223,11,Dim,1,100,1);return;}
        if(Prior!=null&&Slide<1&&Prior.Chart.Count>0){
            float peak=Math.Max(1,Prior.Chart.Max(v=>v.Amount));
            for(int i=0;i<n;i++){
                float f=(Prior.Chart.Count-1)*i/(float)(n-1);
                int a=(int)f,b=Math.Min(Prior.Chart.Count-1,a+1);
                float h0=(Math.Max(0,Prior.Chart[a].Amount)*(1-(f-a))+Math.Max(0,Prior.Chart[b].Amount)*(f-a))/peak;
                pts[i]=new PointF(pts[i].X,(bottom-high*h0)*(1-Slide)+pts[i].Y*Slide);
            }
        }
        using(var line=new GraphicsPath()){
            for(int i=0;i<pts.Count-1;i++){
                var a=pts[Math.Max(0,i-1)];var b=pts[i];var c=pts[i+1];var d=pts[Math.Min(pts.Count-1,i+2)];
                line.AddBezier(b,new PointF(b.X+(c.X-a.X)/6,Math.Min(bottom,b.Y+(c.Y-a.Y)/6)),
                    new PointF(c.X-(d.X-b.X)/6,Math.Min(bottom,c.Y-(d.Y-b.Y)/6)),c);
            }
            using(var fill=(GraphicsPath)line.Clone()){
                fill.AddLine(right,214,left,214);fill.CloseFigure();
                using(var grad=new LinearGradientBrush(new Point(0,137),new Point(0,216),C("FE6929",114),C("FE5010",0)))g.FillPath(grad,fill);
                var saved=g.Save();g.SetClip(fill,CombineMode.Intersect);
                if(!HighContrast)for(int i=23;i<354;i+=5)Line(i,142,i,214,"FFAA6D",14,.75f);
                g.Restore(saved);
            }
            if(!HighContrast)using(var halo=new Pen(C("FF681C",22),6){LineJoin=LineJoin.Round})g.DrawPath(halo,line);
            using(var grad=new LinearGradientBrush(new Point(20,0),new Point(359,0),C("FF7937"),C("FFD39E")))
            using(var pen=new Pen(grad,2.35f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawPath(pen,line);
            if(Phase<1&&(Reveal<1||Prior!=null)){
                float tip=left+(right-left)*(1-(1-Phase)*(1-Phase));
                var layer=g.Save();
                g.SetClip(new RectangleF(tip-59,129,59,91),CombineMode.Intersect);
                using(var trail=new LinearGradientBrush(new PointF(tip-60,0),new PointF(tip+1,0),C("FFF2DE",0),C("FFFAEC",238)))
                using(var pen=new Pen(trail,3.2f))g.DrawPath(pen,line);
                g.Restore(layer);
                using(var flat=(GraphicsPath)line.Clone()){
                    flat.Flatten(null,.25f);var path=flat.PathPoints;
                    for(int j=1;j<path.Length;j++)if(path[j].X>=tip){
                        var a=path[j-1];var b=path[j];
                        float y=a.Y+(b.Y-a.Y)*(tip-a.X)/Math.Max(.001f,b.X-a.X);
                        Glow(tip,y,18,18,"FFD18B",125);Dot(tip,y,3,"FFF4DF");break;
                    }
                }
            }
            bool focus=Hover>=0&&Hover<n;
            ChartMarker(pts[focus?Hover:n-1],focus);
        }
        Text(data[0].Name,left,223,11,Dim,1);Text(A.Caption,188,223,11,Dim,1,100,2);
        Text(data[n-1].Detail=="Today"?"Today":data[n-1].Name,right,223,11,Dim,1,85,1);
    }
    void ProviderPlate(float x,float width,bool active,bool pressed,float focus=1){
        float inset=pressed?1:0;
        using(var p=Box(x+inset,248+inset,width-2*inset,48-2*inset,14))
        using(var brush=new LinearGradientBrush(new PointF(x,247),new PointF(x,298),C(active?Amber:White,(int)(focus*(active?40:22))),C("FFFFFF",(int)(focus*(pressed?43:8)))))
        using(var edge=new Pen(C(active?Amber:White,(int)(focus*(active?(HighContrast?215:95):32))),1)){
            g.FillPath(brush,p);g.DrawPath(edge,p);
        }
        if(active)Rect(x+width/2-9,295-inset,18,2,1,Amber,(int)(focus*235));
    }
    void Providers(){
        Line(23,242,353,242,"FFFFFF",27);
        int n=A.Providers.Count;if(n==0){Text(Loading?"Reading local activity…":"No supported logs yet",188,272,13,White,1,320,2);return;}
        int to=ProviderSlot();
        bool sliding=Phase<1&&FromProvider>=0&&FromProvider<n&&to>=0&&to!=FromProvider;
        if(sliding){
            float w=348f/n,dx=(to-FromProvider)*w;
            float center=14+w*(FromProvider+.5f)+dx*Ease(0);
            float crossing=(float)Math.Sin(Math.PI*Ease(0));
            float stretch=Math.Min(w*.035f,4)*crossing;
            float l=Math.Max(15,center-w/2+1-stretch),r=Math.Min(361,center+w/2-1+stretch);
            ProviderPlate(l,r-l,true,Press==40+to,1-.15f*crossing);
        }
        for(int i=0;i<n;i++){
            var q=A.Providers[i];float span=348f/n;float x=14+i*span;
            bool active=Quota!=null&&Quota.Provider==q.Name;
            if(!sliding&&i>0&&!active&&Quota!=null&&Quota.Provider!=A.Providers[i-1].Name)Line(x,258,x,286,"FFFFFF",35);
            if(!sliding&&(active||Hot==40+i))ProviderPlate(x+1,span-2,active,Press==40+i);
            float start=x+(n>2?36:39);
            if(n<=3)Logo(x+19,272,q.Name);else start=x+7;
            float room=x+span-start-6;
            string amount=q.NoCounters?"—":Short(q.Amount);
            float fs=n>2?15.5f:18;
            if(amount.Length>=7)fs=Math.Max(11,Math.Min(fs,fs*(room-2)/Math.Max(1,Measure(amount,fs,2))));
            Text(q.Name,start,262,n>2?11.5f:12.5f,active?Amber:Soft,1,room);
            bool muted=to>=0&&!active&&Hot!=40+i&&!HighContrast;
            Text(amount,start,281,fs,muted?Soft:White,2,room,0,muted?218:255);
        }
    }
    void Rail(float x,float y,float w,float progress,string tone){
        Rect(x,y,w,4,2,"FFFFFF",39);
        float fill=BarWidth(w,progress,1);
        if(fill<.5f)return;
        using(var shape=Box(x,y,fill,4,2))
        using(var brush=new LinearGradientBrush(new PointF(x-1,y),new PointF(x+fill+1,y),C(tone==Amber?"FF8048":"54A7FC"),C(tone)))
            g.FillPath(brush,shape);
        if(fill>5){Glow(x+fill-2,y+2,9,7,tone,69);Dot(x+fill-2,y+2,1.1f,White,202);}
    }
    void QuotaStrip(){
        Line(23,301,353,301,"FFFFFF",43);
        if(Hot==13)Rect(14,305,348,55,15,"FFFFFF",Press==13?33:13);
        var l=Quota;
        if(l==null){Text("Right-click to refresh after a local AI session",188,333,12,Soft,1,335,2);return;}
        if(l.Current)Beacon(27,318);
        string who=l.Provider=="Codex"?Label(l):l.Name;
        string note=l.Latest>0?(l.Recent&&l.Provider!="Antigravity"?"Remaining    ›":"As of "+l.Stamp+"    ›"):"View details    ›";
        if(Syncing&&l.Provider=="Antigravity")note="Reading…";
        float left=l.Current?37:23;
        float noteW=Math.Min(164,(float)Math.Ceiling(Measure(note,11.5f,1))+3);
        float labelW=Math.Max(40,353-noteW-10-left);
        if(l.Provider=="Codex"&&l.Plan!=null&&Measure(who+"  ·  "+l.Plan,11.5f,1)<labelW-2)who+="  ·  "+l.Plan;
        Text(who,left,318,11.5f,l.Current?Mint:Soft,1,labelW);
        Text(note,353,318,11.5f,Soft,1,noteW,1);
        if(l.Latest==0){Text(l.Current&&l.Provider=="Codex"?"Waiting for Codex quota…":l.LocalOnly?"Local model  ·  No subscription limit":l.Provider=="Antigravity"?"Waiting for a Usage panel reading":"No quota report yet",23,341,12,White,1);return;}
        for(int i=0;i<2;i++){
            float x=23+175*i;
            var m=i==0?l.Short:l.Week;
            string tone=i==0?Amber:Ice;
            Text(m==null?(i==0?"Session":"Weekly"):m.Caption,x,338,12,White,1,99);
            Text(m==null?"—":m.Left,x+155,338,13,tone,2,57,1);
            Rail(x,351,155,m!=null&&m.Active?(float)(1-m.Used/100)*(FromProvider>=0?Ease(i*.09f):Reveal):0,tone);
        }
    }
    void Gauge(float x,float y,Meter m,int index){
        bool ok=m!=null&&m.Active;
        float ratio=ok?(float)(1-m.Used/100):0;
        string color=ratio<.1f?"FFA494":index==0?Amber:Ice;
        var area=new RectangleF(x-49,y-49,98,98);
        // Switch accounts atomically. Never blend readings from two identities.
        float sweep=286*ratio*(Prior==null&&BrowseDirection==0?Ease(.04f+index*.115f):1);
        using(var t=new Pen(C("FFFFFF",34),6){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(t,area,127,286);
        if(sweep>.05f){
            using(var brush=new LinearGradientBrush(area,C(color),C(index==0?"FF8650":"6EAEFF"),43))
            using(var pen=new Pen(brush,6){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(pen,area,127,sweep);
            float angle=(127+sweep)*(float)Math.PI/180;
            float endX=x+49*(float)Math.Cos(angle),endY=y+49*(float)Math.Sin(angle);
            if(!HighContrast)Glow(endX,endY,10,10,color,82);
            Dot(endX,endY,3.5f,color);Dot(endX,endY,1.9f,"FFFFFF");
        }
        for(int i=0;i<=24;i++){
            double radians=(127+i*286/24f)*Math.PI/180;
            float u=(float)Math.Cos(radians),v=(float)Math.Sin(radians);
            Line(x+u*56,y+v*56,x+u*(i%6==0?60:58),y+v*(i%6==0?60:58),White,i%6==0?116:47,.9f);
        }
        string value=ok?m.Left:"—";
        Text(value,x,y-5,value.Length>4?20:23,White,2,93,2);
        Text(ok?"left":m==null?"No report":"Expired",x,y+15,11,Dim,1,81,2);
        string caption=m==null?(index==0?"5h session":"Weekly"):m.Caption;
        Text(caption,x,y+58,12.5f,White,2,146,2);
        string hint=m==null?"Not reported":!ok?"Awaiting update":m.Reset==0?"Reset unavailable":m.Hint().Replace("Resets around ","Resets ~");
        Text(hint,x,y+77,11,Soft,1,166,2);
    }
    void LimitPage(){
        var l=Quota;
        if(l==null){Text("No local provider sessions",188,467,14,Soft,1,312,2);return;}
        var peers=Peers();
        float entering=BrowseDirection==0?1:Ease(0);
        int ink=(int)(170+85*entering);
        var nameState=g.Save();
        if(entering<1){
            g.SetClip(new RectangleF(13,351,236,44),CombineMode.Intersect);
            g.TranslateTransform(9*BrowseDirection*(1-entering),0);
        }
        if(l.Provider=="Codex"){
            if(l.Current)Beacon(27,365);
            string email=Label(l);float width=l.Current?209:224;
            float fs=Math.Max(10,Math.Min(13.5f,13.5f*width/Math.Max(1,Measure(email,13.5f,2))));
            Text(email,l.Current?37:23,365,fs,l.Current?Mint:White,2,width,0,ink);
            Text((l.Current?"Current  ·  ":"")+l.PlanLabel(),23,384,11.2f,l.Current?Mint:Soft,1,224,0,ink);
        }else Text(l.Name,23,375,14,White,2,228,0,ink);
        g.Restore(nameState);
        if(peers.Length>1){
            Text((Array.IndexOf(peers,Source)+1)+" / "+peers.Length,303,375,11.5f,Soft,1,52,2);
            for(int i=0;i<2;i++){
                float x=264+i*78;
                bool pushed=Press==50+i;
                Dot(x,375,pushed?12:13,White,pushed?62:Hot==50+i?44:16);
                float dir=i==0?-1:1;
                if(BrowseDirection==dir)x+=dir*2*Flash;
                Line(x-1.5f*dir,371,x+2*dir,375,Soft,255,1.6f);Line(x+2*dir,375,x-1.5f*dir,379,Soft,255,1.6f);
            }
        }
        bool ag=l.Provider=="Antigravity",cc=l.Provider=="Claude Code";
        if(l.Latest>0){
            Gauge(104,464,l.Short,0);Gauge(272,464,l.Week,1);
        }else{
            Glow(188,440,100,55,"E1F2FF",16);
            var state=g.Save();g.TranslateTransform(188,442);g.ScaleTransform(1.8f,1.8f);Logo(0,0,l.Provider);g.Restore(state);
            bool awaiting=l.Current&&l.Provider=="Codex";
            Text(awaiting?"Waiting for Codex":l.Ambiguous?"Quota not verified":l.LocalOnly?"Runs locally":ag?"No quota report yet":cc?"No quota report yet":"No quota reported",188,485,16,White,2,321,2);
            Text(awaiting?"Signed in. No verified limits received yet.":l.Ambiguous?"These sessions span multiple logins.":l.LocalOnly?"This provider runs on your computer.":ag?"Token tracking works independently.":cc?"Session logs supply your token counts.":"The logs include token counts only.",188,512,12,Soft,1,328,2);
            Text(awaiting?"Token Bank will retry automatically.":l.Ambiguous?"Limits update when this account is active.":l.LocalOnly?"No cloud quota applies to these requests.":ag?"Quota updates when Usage is visible.":cc?"The optional status line adds limits.":"Check your provider for plan limits.",188,531,12,Soft,1,328,2);
        }
        Line(23,558,353,558,White,27);
        Text(l.Latest>0?"Quota as of "+l.ReportTime(true):l.LocalOnly?"Local usage":"Source settings",23,575,11.5f,White,1,220);
        string info=ag?(String.IsNullOrEmpty(SyncNote)?"Antigravity  ·  Usage panel":SyncNote):cc?"Claude Code  ·  Status line":l.LocalOnly?"No billing connection":"Based on local provider reports";
        if(l.Provider=="Codex")info=l.Mixed?"Codex  ·  Account + session":l.Ambiguous&&!l.Direct?"Waiting for an account report":l.Direct?"Codex  ·  Account quota":"Codex  ·  Session creator report";
        Text(info,23,592,10.8f,Dim,1,ag||cc||l.Provider=="Codex"?226:325);
        if(l.Provider=="Codex"&&!l.Current&&A.Rates.Any(q=>q.Current)){
            Capsule(262,567,91,29,Hot==53?36:15);Beacon(278,581);
            Text("Current",289,581,11.5f,Mint,2,62);
        }
        if(ag||cc){
            Capsule(262,567,91,29,Hot==52?36:15);
            Text(ag?(Syncing?"Reading…":"Sync now"):"Details",307,581,11.5f,White,1,88,2);
        }
    }
    void MiniTrend(Group row,float y,float progress){
        if(row.Daily==null)return;
        for(int i=0;i<row.Daily.Length;i++){
            float h=row.Daily[i]*15*progress;
            float x=105+2.42f*i;
            if(h>0)Line(x,y+7-h,x,y+7,Amber,224,1.55f);
            else Dot(x,y+7,.75f,White,68);
        }
    }
    void MiniLimits(Limits pair,float y,float progress){
        if(pair==null)return;
        for(int i=0;i<2;i++){
            var m=i==0?pair.Short:pair.Week;
            float x=181+i*44;
            string color=i==0?Amber:Ice;
            if(m==null||!m.Active){Text("—",x+16,y,10.5f,Dim,1,39,2);continue;}
            Text(m.Left,x+16,y-2,10.5f,color,1,42,2);
            Rect(x,y+6,32,2,1,White,42);
            Rect(x,y+6,BarWidth(32,1-m.Used*.01,progress),2,1,color);
        }
    }
    void AccountRow(Group item,int index,float entry){
        var account=item.Account;
        if(account==null)return;
        float y=408+48*index+6*(1-entry);
        if(account.Current||Hot==30+index){
            Rect(14,y-22,348,44,13,account.Current?Mint:White,Hot==30+index?36:21);
            if(account.Current)Rect(15,y-11,2.5f,22,1.2f,Mint,215);
        }
        if(account.Current)Beacon(28,y-7);
        string title=Label(account);float width=account.Current?135:149;
        float fs=Math.Max(10f,Math.Min(12.2f,12.2f*width/Math.Max(1,Measure(title,12.2f,2))));
        Text(title,account.Current?37:23,y-7,fs,account.Current?Mint:White,2,width);
        string sub=account.Current?"Current  ·  "+(account.Plan??"Plan unknown"):account.PlanLabel();
        Text(sub,23,y+9,10.6f,account.Current?Mint:Dim,1,154);
        MiniLimits(account,y,entry);
        Text(item.NoCounters?"—":Short(item.Amount),353,y-7,13,White,2,84,1);
        Text(item.Detail,353,y+9,10.5f,Dim,1,88,1);
    }
    void Detail(){
        Rect(14,311,348,35,17,"000000",47);
        int slot=Slot(S.Tab);
        float origin=OldTab<0?slot:Slot((int)OldTab);
        float target=origin+(slot-origin)*Slide;
        float stretch=Math.Min(6,Math.Abs(slot-origin)*3)*Flash;
        float cx=17+57*target;
        float lo=Math.Max(15,cx-stretch),hi=Math.Min(361,cx+57+stretch);
        bool down=Press==S.Tab;
        Capsule(lo+(down?1:0),down?315:314,hi-lo-(down?2:0),down?27:29,down?58:42);
        for(int i=0;i<6;i++){
            float x=17+i*57;int tab=Order[i];
            if((Hot==tab||Press==tab)&&tab!=S.Tab){
                int inset=Press==tab?1:0;
                Rect(x+inset,314+inset,57-2*inset,29-2*inset,14,"FFFFFF",Press==tab?35:16);
            }
            Text(Tabs[tab],x+28.5f,328,10.7f,tab==S.Tab?White:Soft,tab==S.Tab?2:1,57,2);
        }
        var saved=g.Save();g.TranslateTransform(0,BrowseDirection==0?4*(1-Slide):0);
        if(S.Tab==5)LimitPage();
        else if(S.Tab==0){
            long input=A.All.Fresh+A.All.Read;
            string hit=input>0?((double)A.All.Read/input).ToString("0.0%"):"–";
            Text("Cache hit",23,375,14,White,2);Text(hit,353,375,18,Ice,2,100,1);
            Rect(23,394,330,6,3,"47474D");
            if(input>0)Rect(23,394,BarWidth(330,(double)A.All.Read/input,Slide),6,3,Ice);
            string[] labels={"Fresh input","Cache reads","Output","Reasoning within output"};
            long[] values={A.All.Fresh,A.All.Read,A.All.Output,A.All.Think};
            for(int i=0;i<4;i++){
                int y=422+i*24;
                Text(labels[i],23,y,12.5f,i==3?Dim:Soft,0);
                Text(A.Missing?"—":values[i].ToString("N0"),353,y,13,i==3?Soft:White,1,158,1);
            }
            Line(23,515,353,515,"FFFFFF",25);
            Text("Est. API value",23,539,13,White,1);Text(A.Priced==0?"—":Money(A.Value),353,539,17,Amber,2,174,1);
            Text("Est. cache savings",23,564,12.5f,Soft);Text(A.Priced==0?"—":Money(A.Savings),353,564,13,White,1,174,1);
            string share=A.All.Total>0?((double)A.Priced/A.All.Total).ToString("0.#%"):"0%";
            Text("Rates cover "+share+" of tokens",23,587,11.5f,Dim);
            Text(A.Measured+" / "+A.Sessions+" metered",353,587,11.5f,Dim,0,150,1);
        }else{
            string[] desc={"","Model","Codex account","Session / account","Month"};
            Text(S.Tab==2?"Codex":desc[S.Tab],23,370,12,Soft,1);
            if(S.Tab==2){Text(A.Accounts.Any(a=>a.Account!=null&&a.Account.Short!=null&&a.Account.Short.Minutes!=300)?"Short":"5h",197,370,10.5f,Amber,1,42,2);Text(A.Accounts.Any(a=>a.Account!=null&&a.Account.Week!=null&&a.Account.Week.Minutes!=10080)?"Long":"Week",241,370,10.5f,Ice,1,42,2);}
            if(S.Tab==4)Text("By day",105,370,11,Dim,1);Text("Tokens",353,370,12,Soft,1,84,1);
            var data=Items;Page=Math.Max(0,Math.Min(Page,Math.Max(0,(data.Count-1)/PerPage)));
            for(int i=0;i<PerPage&&i+Page*PerPage<data.Count;i++){
                var item=data[i+Page*PerPage];
                float entry=Ease(i*.055f);
                float y=400+32*i+8*(1-entry);
                if(S.Tab==2){AccountRow(item,i,entry);continue;}
                if(Hot==30+i&&S.Tab==4)Rect(14,y-15,348,30,8,"FFFFFF",20);
                if(S.Tab==1&&A.All.Total>0){
                    Rect(23,y+10,191,2,1,White,22);
                    Rect(23,y+10,BarWidth(191,(double)item.Amount/A.All.Total,entry),2,1,"FF995C",215);
                }
                if(S.Tab==4)MiniTrend(item,y,entry);
                if(S.Tab==3){
                    var transform=g.Save();g.TranslateTransform(32,y);g.ScaleTransform(.66f,.66f);
                    Logo(0,0,item.Name.Split('/')[0].Trim());g.Restore(transform);
                }
                if(S.Tab==1){
                    // A single baseline leaves the progress rail clear at all display scales.
                    Text(item.Name??"Unspecified",23,y-1,11.3f,White,1,188);
                    Text(item.Detail,267,y,11.5f,Soft,0,54,1,HighContrast?255:222);
                }else if(S.Tab==3){
                    string title=item.Account!=null?Label(item.Account):item.Name;
                    float dateW=Math.Min(106,(float)Math.Ceiling(Measure(item.Detail,11.5f,0))+2);
                    Text(title,47,y,12.5f,White,1,267-dateW-47-7);
                    Text(item.Detail,267,y,11.5f,Dim,0,dateW,1);
                }else{
                    Text(item.Name,23,y,12.5f,White,1,81);
                    Text(item.Detail,267,y,11.5f,Dim,0,86,1);
                }
                Text(Short(item.Amount),353,y,13,White,2,82,1);
            }
            if(data.Count==0)Text("No usage in this period",188,469,13,Soft,1,320,2);
            if(data.Count>PerPage){
                Text("‹",141,590,21,Page>0?White:Dim,1,30,2);Text("›",235,590,21,(Page+1)*PerPage<data.Count?White:Dim,1,30,2);
                Text((Page+1)+" / "+((data.Count+PerPage-1)/PerPage),188,591,12,Soft,1,62,2);
            }
        }
        g.Restore(saved);
        Line(23,609,353,609,"FFFFFF",25);
        if(A.Errors>0)Text(A.Errors+" read issues",23,627,11.5f,Amber,1);
        else Text(Loading?"Refreshing…":"Logs checked "+Checked.ToString("HH:mm:ss"),23,627,11.5f,Dim,1,145);
        string info=A.Sessions+(A.Sessions==1?" session":" sessions")+"  ·  "+A.Providers.Count+(A.Providers.Count==1?" source":" sources");
        Text(info,353,627,11.5f,Soft,1,219,1);
    }
    public Bitmap Render(){
        S.Normalize();Source=Math.Max(0,Math.Min(Source,A.Rates.Count-1));int h=S.Big?Large:Small;
        var bitmap=new Bitmap((int)Math.Ceiling((W+2*Pad)*Scale),(int)Math.Ceiling((h+2*Pad)*Scale),PixelFormat.Format32bppPArgb);
        try{
        using(g=Graphics.FromImage(bitmap)){
            g.ScaleTransform(Scale,Scale);g.TranslateTransform(Pad,Pad);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            for(int i=9;i>=1;i--)Rect(-i*.8f,-i*.55f,W+i*1.6f,h+i*1.55f,26+i,"000000",i>5?4:9);
            using(var outline=Box(0,0,W,h,27)){
                if(Solid){
                    using(var b=new SolidBrush(C("18181E")))g.FillPath(b,outline);
                }else if(S.StaticRefraction&&Lens.HasWallpaper){
                    g.DrawImage(Lens.Layer(W,h,Scale),new RectangleF(0,0,W,h));
                }else{
                    // The layered window keeps its alpha. Windows composites each
                    // wallpaper frame under it without an app-side capture loop.
                    using(var tint=new LinearGradientBrush(new PointF(0,-1),new PointF(0,h+1),
                        C("12141F",150),C("0C0E18",167)))g.FillPath(tint,outline);
                    using(var rim=new LinearGradientBrush(new PointF(0,-1),new PointF(0,h+1),
                        C("FFFFFF",32),C("CADEF9",9)))
                    using(var pen=new Pen(rim,5){Alignment=PenAlignment.Inset})g.DrawPath(pen,outline);
                }
                var state=g.Save();g.SetClip(outline);
                if(!Solid){
                    Glow(32,0,240,142,"FFE4D1",27);
                    Glow(W,h-9,218,156,"A4CFFF",27);
                    if(CursorX>0)Glow(CursorX,CursorY,109,98,"FFF5E8",20);
                    if(Flash>0){
                        Glow(35,32,130,94,"FFC38D",(int)(45*Flash));
                        Glow(W*Phase,0,98,29,"FFF4D8",(int)(62*Flash));
                        Glow(W*(1-Phase),h,98,26,"C4DDFF",(int)(54*Flash));
                    }
                }
                Header();Spark();Providers();QuotaStrip();
                if(S.Big){g.TranslateTransform(0,71);Detail();}
                g.Restore(state);
                if(Solid){
                    using(var p=new Pen(C("FFFFFF",HighContrast?190:60),1))g.DrawPath(p,outline);
                }else{
                    using(var outer=Box(-.65f,-.65f,W+1.3f,h+1.3f,27.65f))
                    using(var p=new Pen(C("000000",55),1))g.DrawPath(p,outer);
                    using(var b=new LinearGradientBrush(new PointF(0,0),new PointF(100,h),C("FFFFFF",64),C("FFFFFF",18)))
                    using(var p=new Pen(b,1))g.DrawPath(p,outline);
                }
                if(CursorX>0&&!Solid){
                    using(var spot=new GraphicsPath()){
                        spot.AddEllipse(CursorX-160,CursorY-160,320,320);
                        using(var b=new PathGradientBrush(spot){CenterColor=C("FFFFFF",110),SurroundColors=new[]{C("FFFFFF",0)}})
                        using(var p=new Pen(b,1))g.DrawPath(p,outline);
                    }
                }
            }
        }
        return bitmap;
        }catch{bitmap.Dispose();throw;}
    }
}
