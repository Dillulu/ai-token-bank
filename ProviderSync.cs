using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using D=System.Collections.Generic.Dictionary<string,object>;

// Only the Usage pane is queried. Never navigate, type, invoke controls, or read credentials.
static class ProviderSync {
    static Condition Named(string text){return new PropertyCondition(AutomationElement.NameProperty,text);}
    static AutomationElement FindUsage(AutomationElement app){
        var marker=app.FindFirst(TreeScope.Descendants,Named("Refresh quota and credits data"));
        if(marker==null||!marker.Current.IsEnabled)return null;
        var el=TreeWalker.RawViewWalker.GetParent(marker);
        for(int i=0;i<16&&el!=null;i++){
            if(el.Current.ControlType==ControlType.Document)break;
            if(el.Current.Name=="Settings")return el;
            if(el.Current.ControlType==ControlType.Window)break;
            if(el.FindFirst(TreeScope.Descendants,Named("Gemini Models"))!=null)return el;
            el=TreeWalker.RawViewWalker.GetParent(el);
        }
        return null;
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    static List<Limits> ReadWindow(IntPtr handle){
        var usage=FindUsage(AutomationElement.FromHandle(handle));
        if(usage==null)return new List<Limits>();
        var labels=new List<string>();
        var cache=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
        cache.Add(AutomationElement.NameProperty);
        using(cache.Activate()){
            foreach(AutomationElement el in usage.FindAll(TreeScope.Descendants,Condition.TrueCondition)){
                try{
                    string name=el.Cached.Name;
                    if(!String.IsNullOrWhiteSpace(name)&&name.Length<200)labels.Add(name.Trim());
                }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
            }
        }
        if(!labels.Contains("Weekly Limit Remaining",StringComparer.OrdinalIgnoreCase))return new List<Limits>();
        return ParsePanel(labels,DateTime.UtcNow);
    }
    public static int ReadAntigravity(){
        var foreground=GetForegroundWindow();
        var windows=new HashSet<IntPtr>();
        foreach(var p in Process.GetProcessesByName("Antigravity"))using(p){
            try{
                var h=p.MainWindowHandle;
                if(h!=IntPtr.Zero&&IsWindowVisible(h)&&!IsIconic(h))windows.Add(h);
            }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        List<Limits> selected=null;bool multiple=false;int best=0;
        foreach(var handle in windows.OrderByDescending(h=>h==foreground)){
            try{
                var data=ReadWindow(handle);
                if(data.Count==0||data.GroupBy(x=>x.Key).Any(g=>g.Count()>1))continue;
                int score=data.Sum(x=>(x.Short==null?0:1)+(x.Week==null?0:1));
                if(score>best){best=score;selected=data;multiple=false;}
                else if(score==best)multiple=true;
                if(handle==foreground&&score>=2&&data.All(x=>x.Short!=null&&x.Week!=null))break;
            }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}catch(ArgumentException){}catch(System.ComponentModel.Win32Exception){}
        }
        if(multiple)return 3;
        if(selected==null)return 15;
        Store.Save("antigravity-limits.json",selected);
        return 0;
    }
    public static List<Limits> ParsePanel(IEnumerable<string> labels,DateTime seen){
        var result=new List<Limits>();Limits current=null;int minutes=0;long reset=0;Meter parsed=null;
        foreach(var label in labels){
            if(String.IsNullOrWhiteSpace(label)||label.Length>200)continue;
            string name=label.Trim().ToLowerInvariant();
            if(name.EndsWith(" models",StringComparison.Ordinal)){
                current=null;parsed=null;minutes=0;
                if(name=="gemini models"||name=="claude and gpt models"){
                    bool gem=name=="gemini models";
                    current=new Limits{Key=gem?"Antigravity Gemini":"Antigravity Claude",Name=gem?"Antigravity  /  Gemini":"Antigravity  /  Claude & GPT"};
                    result.Add(current);
                }
            }else if(name=="weekly limit remaining"||name=="five hour limit remaining"){
                minutes=name.StartsWith("weekly",StringComparison.Ordinal)?10080:300;
                parsed=null;reset=0;
            }else if(current!=null&&minutes!=0){
                var m=Regex.Match(name,@"^([0-9]{1,3}(?:[.][0-9]+)?)\s*%$");
                if(m.Success&&parsed==null){
                    double left=Double.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
                    if(left>100){minutes=0;continue;}
                    parsed=new Meter{Minutes=minutes,Used=100-left,Seen=seen.Ticks,Reset=reset,Approximate=true};
                    if(minutes==300)current.Short=parsed;else current.Week=parsed;
                }else if(name.Contains("refresh in")||name.Contains("reset in")||name.Contains("resets in")||
                         Regex.IsMatch(name,@"^[0-9]+\s*[dhm]")){
                    int time=0;
                    if(name.Any(c=>Char.IsDigit(c)&&c>'9'))continue;
                    foreach(Match unit in Regex.Matches(name,@"(?<![0-9])([0-9]{1,4})\s*(days?|hours?|minutes?|d|h|m)(?![a-z])")){
                        int n=Int32.Parse(unit.Groups[1].Value,CultureInfo.InvariantCulture);
                        char u=unit.Groups[2].Value[0];
                        time+=n*(u=='d'?1440:u=='h'?60:1);
                    }
                    if(time>0&&time<=minutes){
                        reset=seen.AddMinutes(time).Ticks;
                        if(parsed!=null)parsed.Reset=reset;
                    }
                }else if(name.Contains("remaining")){minutes=0;parsed=null;}
            }
        }
        return result.Where(l=>l.Latest>0).ToList();
    }
    public static string ReadInput(Stream stream){
        const int max=1024*1024;
        var bytes=new byte[max+1];int n=0;
        while(n<=max){
            int read=stream.Read(bytes,n,bytes.Length-n);
            if(read==0)break;
            n+=read;
        }
        return n>max?null:Encoding.UTF8.GetString(bytes,0,n).TrimStart('\uFEFF');
    }
    public static int Claude(string json,bool print){
        if(String.IsNullOrEmpty(json)||json.Length>1048576)return 2;
        D obj;object value;
        try{obj=Store.Json().DeserializeObject(json) as D;}catch(ArgumentException){return 2;}catch(InvalidOperationException){return 2;}catch(FormatException){return 2;}catch(OverflowException){return 2;}
        if(obj==null||!obj.TryGetValue("rate_limits",out value))return 2;
        var data=value as D;if(data==null)return 2;
        var rate=new Limits{Key="Claude Code",Name="Claude Code"};
        foreach(var key in new[]{"five_hour","seven_day"}){
            if(!data.TryGetValue(key,out value))continue;
            var report=value as D;object percent,reset;
            if(report==null||!report.TryGetValue("used_percentage",out percent)||!report.TryGetValue("resets_at",out reset))continue;
            var fields=new D{{"used_percent",percent},{"resets_at",reset},{"window_minutes",key=="five_hour"?300:10080}};
            rate.Add(Meter.From(fields,DateTime.UtcNow.Ticks));
        }
        if(rate.Latest==0)return 2;
        Store.Save("claude-limits.json",new[]{rate});
        if(print)Console.WriteLine("Claude Code   5h "+(rate.Short==null?"—":rate.Short.Left)+"   7d "+(rate.Week==null?"—":rate.Week.Left)+" left");
        return 0;
    }
    [STAThread]static int Main(string[] args){
        try{
            if(args.Length==1&&args[0]=="antigravity")return ReadAntigravity();
            if(args.Length==1&&args[0]=="claude")return Claude(ReadInput(Console.OpenStandardInput()),true);
            return 1;
        }catch{return 4;}
    }
}
