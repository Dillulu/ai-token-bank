using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Microsoft.Win32;

// Wallpaper optics. No desktop capture, live graphics loop or screen permission.
// Downsample the local wallpaper only when it changes. Both lens sizes are cached.
sealed class Glass : IDisposable {
    public Rectangle ScreenArea=new Rectangle(0,0,2560,1440);
    public Point Origin=new Point(2156,28);
    public string TestPath=null;
    public bool AsyncOnly=false;
    public string PreparedStamp(float scale){
        return prevScale==scale&&prev==Origin&&area==ScreenArea&&small!=null&&large!=null?stamp:null;
    }
    Bitmap map,small,large;
    float prevScale;
    string stamp;
    Point prev;
    Rectangle area;
    static string Source(){
        var engines=Process.GetProcessesByName("wallpaper64");
        bool animated=engines.Length>0;
        foreach(var e in engines)e.Dispose();
        string themes=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes");
        string preview=Path.Combine(themes,"WallpaperEngineLockOverride.jpg");
        if(animated&&File.Exists(preview))return preview;
        var wall=Path.Combine(themes,"TranscodedWallpaper");
        if(File.Exists(wall))return wall;
        var path=Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","WallPaper","") as string;
        return path!=null&&path.Length>2&&path[1]==':'?path:"";
    }
    public bool Refresh(string previous=null){
        try{
            string file=TestPath??Source();
            string mark=file.Length==0?"none":file+File.GetLastWriteTimeUtc(file).Ticks;
            if(stamp==mark||previous==mark)return false;
            Clear();
            if(map!=null)map.Dispose();map=null;
            if(File.Exists(file)){
                using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var img=Image.FromStream(stream,false,false)){
                    if(img.Width>0&&img.Height>0&&img.Width*(long)img.Height<110000000){
                        float ratio=Math.Min(1f,1280f/Math.Max(img.Width,img.Height));
                        map=new Bitmap(Math.Max(1,(int)(img.Width*ratio)),Math.Max(1,(int)(img.Height*ratio)),PixelFormat.Format32bppArgb);
                        using(var g=Graphics.FromImage(map)){
                            g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                            g.DrawImage(img,0,0,map.Width,map.Height);
                        }
                    }
                }
            }
            stamp=mark;return true;
        }catch{Clear();return false;}
    }
    void Clear(){if(small!=null)small.Dispose();if(large!=null)large.Dispose();small=large=null;}
    public void Dispose(){Clear();if(map!=null)map.Dispose();map=null;}
    public Bitmap Layer(int w,int h,float scale){
        if(prevScale!=scale||prev!=Origin||area!=ScreenArea){Clear();prev=Origin;area=ScreenArea;prevScale=scale;}
        bool big=h>480;
        Bitmap b=big?large:small;
        if(b!=null)return b;
        if(AsyncOnly){
            b=new Bitmap(w,h,PixelFormat.Format32bppArgb);
            using(var gfx=Graphics.FromImage(b))
            using(var path=new GraphicsPath())
            using(var brush=new SolidBrush(Color.FromArgb(235,32,33,43))){
                path.AddArc(0,0,54,54,180,90);path.AddArc(w-54,0,54,54,270,90);
                path.AddArc(w-54,h-54,54,54,0,90);path.AddArc(0,h-54,54,54,90,90);
                gfx.SmoothingMode=SmoothingMode.AntiAlias;gfx.FillPath(brush,path);
            }
        }else b=Make(w,h,scale);
        if(big)large=b;else small=b;
        return b;
    }
    static int Clamp(int v,int max){return Math.Min(Math.Max(0,v),max);}
    static byte Byte(double x){return (byte)(x>255?255:x<0?0:x);}
    static byte[] Blur(byte[] src,int w,int h,int r){
        var mid=new byte[src.Length];var dst=new byte[src.Length];
        int size=r*2+1;
        for(int pass=0;pass<2;pass++){
            int count=pass==0?w:h,lines=pass==0?h:w,step=pass==0?4:w*4,advance=pass==0?w*4:4;
            byte[] a=pass==0?src:mid,b=pass==0?mid:dst;
            for(int line=0;line<lines;line++)for(int ch=0;ch<3;ch++){
                int start=line*advance+ch;int sum=0;
                for(int x=-r;x<=r;x++)sum+=a[start+Clamp(x,count-1)*step];
                for(int x=0;x<count;x++){
                    b[start+x*step]=(byte)(sum/size);
                    sum+=a[start+Clamp(x+r+1,count-1)*step]-a[start+Clamp(x-r,count-1)*step];
                }
            }
        }
        return dst;
    }
    Bitmap Make(int width,int height,float scale){
        int w=(int)Math.Ceiling(width*scale),h=(int)Math.Ceiling(height*scale);
        int margin=(int)Math.Ceiling(48*scale),sw=w+margin*2,sh=h+margin*2;
        var raw=new byte[sw*sh*4];
        using(var bg=new Bitmap(sw,sh,PixelFormat.Format32bppArgb)){
            using(var canvas=Graphics.FromImage(bg)){
                canvas.Clear(Color.FromArgb(74,86,110));
                if(map!=null){
                    float zoom=Math.Max((float)area.Width/map.Width,(float)area.Height/map.Height);
                    float x=margin+area.X-Origin.X+(area.Width-map.Width*zoom)*.5f;
                    float y=margin+area.Y-Origin.Y+(area.Height-map.Height*zoom)*.5f;
                    using(var attr=new ImageAttributes()){
                        attr.SetWrapMode(WrapMode.TileFlipXY);
                        canvas.InterpolationMode=InterpolationMode.Bilinear;
                        canvas.DrawImage(map,new Rectangle(0,0,sw,sh),-x/zoom,-y/zoom,sw/zoom,sh/zoom,GraphicsUnit.Pixel,attr);
                    }
                }
            }
            var data=bg.LockBits(new Rectangle(0,0,sw,sh),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(data.Scan0,raw,0,raw.Length);bg.UnlockBits(data);
        }
        var soft=Blur(raw,sw,sh,(int)(9*scale));var frost=Blur(soft,sw,sh,(int)(12*scale));
        var result=new byte[w*h*4];double radius=27*scale,lip=15*scale;
        // Heights of a circular lens. Bend rays toward the interior using Snell's law.
        int entries=(int)(lip*8)+2;double[] bend=new double[entries],sharp=new double[entries];
        for(int i=0;i<entries;i++){
            double z=Math.Max(0,1-i/(8*lip)),theta=Math.Asin(z);
            bend[i]=Math.Tan(theta-Math.Asin(z/1.48))*(14+7*Math.Cos(theta))*scale;
            sharp[i]=z*z;
        }
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            double xx=x+.5-w*.5,yy=y+.5-h*.5;
            double qx=Math.Abs(xx)-w*.5+radius,qy=Math.Abs(yy)-h*.5+radius;
            double nx=0,ny=0,d;
            if(qx>0&&qy>0){double norm=Math.Sqrt(qx*qx+qy*qy);nx=qx/norm;ny=qy/norm;d=radius-norm;}
            else if(qx>qy){nx=1;d=radius-qx;}else{ny=1;d=radius-qy;}
            if(xx<0)nx=-nx;if(yy<0)ny=-ny;
            int dst=(y*w+x)*4;
            if(d<-.5)continue;
            int k=Clamp((int)(d*8),entries-1);double offset=bend[k],edge=sharp[k];
            double u=x+margin-nx*offset-xx*.025,v=y+margin-ny*offset-yy*.025;
            int sample=4*((int)v*sw+(int)u);
            double light=Math.Abs(.56*nx+.83*ny);
            double top=1-(double)y/h;
            double sheen=10*top+6*Math.Max(0,1-y/(96*scale));
            double rim=d<1.55*scale?Math.Max(0,1-Math.Abs(d/scale-.62))*light*94:0;
            double gleam=Math.Pow(Math.Max(0,1-Math.Abs((double)x/w+(double)y/h-1)*.92),3);
            double glint=rim+edge*edge*(5+light*light*20+gleam*12);
            double luma=.2126*frost[sample+2]+.7152*frost[sample+1]+.0722*frost[sample];
            double transmission=Math.Min(.46,42/Math.Max(1,luma));
            for(int c=0;c<3;c++){
                int src=sample+c;
                double rgb=frost[src]*.93+soft[src]*.07;
                if(edge>0){
                    int px=(int)(u+(1-c)*nx*edge*1.7*scale),py=(int)(v+(1-c)*ny*edge*1.7*scale);
                    int point=4*(py*sw+px)+c;
                    double focused=.55*raw[point]+.45*soft[point];
                    rgb+=edge*(focused-rgb);
                }
                double color=rgb*(transmission+.23*edge)+(c==0?24:c==1?17:15)+sheen+glint;
                result[dst+c]=Byte(color);
            }
            result[dst+3]=Byte((map==null?192:230)*Math.Min(1,d+.5));
        }
        var output=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        var bits=output.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        Marshal.Copy(result,0,bits.Scan0,result.Length);output.UnlockBits(bits);return output;
    }
}
