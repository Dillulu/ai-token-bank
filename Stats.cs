using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public class Settings {
    public bool Big,Top,Placed,Hidden;
    public int X,Y,Tab;
    public string Monitor,Period="All time";
    public bool Solid,HideEmails,StaticRefraction;
    public string SelectedQuota;
    public bool FollowLatest=true;
    public static string PeriodName(string p){return PeriodName(p,DateTime.Today);}
    public static string PeriodName(string p,DateTime today){
        DateTime d;
        if(p=="Today"||p=="7 days"||p=="30 days")return p;
        return DateTime.TryParseExact(p,"MMM yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out d)&&d.Year>=2000&&d<=today?p:"All time";
    }
    public void Normalize(){Period=PeriodName(Period);if(SelectedQuota!=null&&(SelectedQuota.Length>40||!SelectedQuota.All(c=>Char.IsLetterOrDigit(c)||c==' ')))SelectedQuota=null;if(Tab<0||Tab>5)Tab=0;}
}
class Group {
    public string Name,Detail;
    public long Amount; public bool NoCounters;
    public float[] Daily; public Limits Account;
    public Group(string name,string detail,long amount){Name=name;Detail=detail;Amount=amount;}
}
class Stats {
    public List<Limits> Rates;
    public Count All=new Count();
    public List<Group> Providers=new List<Group>(),Models=new List<Group>(),Accounts=new List<Group>(),Recent=new List<Group>(),Months=new List<Group>();
    public List<Group> Chart=new List<Group>();
    public long Today,Priced;
    public double Value,Savings;
    public int Streak, Sessions, Measured,Errors;
    public bool Missing;
    public string Caption;
    static double[] Rate(string m,DateTime at){
        if(String.IsNullOrWhiteSpace(m))return null;
        int slash=m.LastIndexOf('/');
        if(slash>=0)m=m.Substring(slash+1);
        if(m=="gpt-6.3-astra")return new[]{8.0,.40,40};
        if(m=="gpt-6.1-sol"||m=="gpt-6.2-sol")return new[]{2.0,.10,10};
        if(m=="gpt-6-astra")return new[]{10.0,1,50};
        if(m.StartsWith("gemini-4-neon"))return new[]{3.0,.15,15};
        if(m.StartsWith("gemini-4-hydrogen")||m.StartsWith("gemini-helium"))return new[]{1.5,.075,7.5};
        if(m.StartsWith("gemini-3.8-flash")&&!m.Contains("lite"))return at.Year<2027?new[]{.75,.075,3.75}:new[]{1.5,.15,7.5};
        if(m.StartsWith("claude-sonnet-5-5"))return new[]{2.0,.10,10};
        if(m.StartsWith("claude-opus-5-5"))return new[]{4.0,.20,20};
        return null;
    }
    static string Label(int n){return n+" session"+(n==1?"":"s");}
    static string Month(DateTime d){return d.ToString("MMM yyyy",CultureInfo.InvariantCulture);}
    // No disk reads while preparing the first window frame.
    public Stats(){Missing=true;Rates=new List<Limits>();}
    public Stats(Index ix,string period){
        var now=DateTime.Now;var today=now.Date;
        period=Settings.PeriodName(period,today);Rates=Limits.Build(ix);
        var all=ix.Unique().ToList();
        var rows=all.SelectMany(x=>x.Rows).ToList();
        var byDay=rows.GroupBy(r=>new DateTime(r.At).Date).ToDictionary(g=>g.Key,g=>g.Sum(r=>r.Total));
        byDay.TryGetValue(today,out Today);
        for(var d=Today>0?today:today.AddDays(-1);byDay.ContainsKey(d)&&byDay[d]>0;d=d.AddDays(-1))Streak++;
        foreach(var g in byDay.Where(v=>v.Key.Year>=2000&&v.Key<=today).GroupBy(v=>Month(v.Key)).OrderByDescending(g=>g.Max(v=>v.Key)))
        {
            var firstDay=g.First().Key;
            var days=new float[DateTime.DaysInMonth(firstDay.Year,firstDay.Month)];
            float peak=Math.Max(1,g.Max(v=>v.Value));
            foreach(var v in g)days[v.Key.Day-1]=v.Value/peak;
            Months.Add(new Group(g.Key,g.Count()+(g.Count()==1?" active day":" active days"),g.Sum(v=>v.Value)){Daily=days});
        }
        DateTime start=DateTime.MinValue,end=today.AddDays(1);
        if(period=="Today")start=today;
        else if(period=="7 days")start=today.AddDays(-6);
        else if(period=="30 days")start=today.AddDays(-29);
        else if(period!="All time"&&DateTime.TryParseExact(period,"MMM yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out start))
            end=start.AddMonths(1)<end?start.AddMonths(1):end;
        var selected=rows.Where(r=>period=="All time"||(r.At>=start.Ticks&&r.At<end.Ticks)).ToList();
        foreach(var r in selected){
            All.Add(r);var price=Rate(r.Model,new DateTime(r.At));
            if(price!=null){Value+=(r.Fresh*price[0]+r.Read*price[1]+r.Output*price[2])/1e6;Savings+=r.Read*(price[0]-price[1])/1e6;Priced+=r.Total;}
        }
        var sessions=all.Select(s=>new {s,usage=s.Rows.Where(r=>period=="All time"||(r.At>=start.Ticks&&r.At<end.Ticks)).Sum(r=>r.Total)})
            .Where(x=>x.usage>0||period=="All time"||(x.s.Start>=start.Ticks&&x.s.Start<end.Ticks)).ToList();
        Sessions=sessions.Count;Measured=sessions.Count(x=>x.usage>0);Errors=ix.Errors+ix.Files.Values.Sum(x=>x.Bad);
        Func<Session,bool> hasCount=s=>s.Rows.Count>0||s.Checkpoints.Count>0||s.Claude.Count>0;
        Missing=Measured==0&&(Errors>0||!all.Any(hasCount)||(Sessions>0&&!sessions.Any(x=>hasCount(x.s))));
        foreach(string name in all.Select(s=>s.Kind).Concat(Rates.Select(l=>l.Provider)).Distinct().OrderBy(k=>k=="Codex"?0:k=="Antigravity"?1:k=="Claude Code"?2:3)){
            var group=sessions.Where(x=>x.s.Kind==name);
            Providers.Add(new Group(name,Label(group.Count()),group.Sum(x=>x.usage)){
                NoCounters=!all.Any(s=>s.Kind==name&&hasCount(s))||(group.Any()&&!group.Any(x=>hasCount(x.s)))
            });
        }
        foreach(var g in selected.GroupBy(r=>r.Model??"Unspecified").OrderByDescending(g=>g.Sum(r=>r.Total))){
            long sum=g.Sum(r=>r.Total);
            Models.Add(new Group(g.Key,All.Total==0?"":sum>0&&sum*2000.0<All.Total?"<0.1%":((double)sum/All.Total).ToString("P1"),sum));
        }
        foreach(var g in sessions.Where(x=>x.s.Kind=="Codex").GroupBy(x=>x.s.Account).OrderBy(g=>ix.Accounts.IndexOf(g.Key)))
        {
            int slot=ix.Accounts.IndexOf(g.Key)+1;
            Accounts.Add(new Group(slot==0?"Unassigned":"Account "+slot,Label(g.Count()),g.Sum(x=>x.usage)){
                Account=Rates.FirstOrDefault(r=>r.Key=="Codex "+slot)
            });
        }
        var active=Rates.FirstOrDefault(r=>r.Current);
        if(active!=null&&!Accounts.Any(g=>g.Account==active))Accounts.Add(new Group(active.Name.Replace("Codex  /  ",""),"0 sessions",0){Account=active,NoCounters=active.Key=="Codex active"});
        Accounts=Accounts.OrderByDescending(g=>g.Account!=null&&g.Account.Current).ToList();
        foreach(var x in sessions.Where(x=>x.usage>0).OrderByDescending(x=>x.s.Rows.Where(r=>period=="All time"||r.At<end.Ticks).Max(r=>r.At)).Take(60)){
            var last=x.s.Rows.Where(r=>period=="All time"||r.At<end.Ticks).OrderByDescending(r=>r.At).First();
            Recent.Add(new Group(x.s.Kind+(x.s.Account==null?"":"  /  "+(ix.Accounts.IndexOf(x.s.Account)+1)),last.At==0?"Undated":new DateTime(last.At).ToString("dd MMM  HH:mm"),x.usage){Account=x.s.Kind=="Codex"?Rates.Find(r=>r.Provider=="Codex"&&r.PairKey==x.s.Account):null});
        }
        if(period=="Today"){
            var buckets=new long[24];
            int lastHour=now.Hour;
            foreach(var row in selected){
                int hour=new DateTime(row.At).Hour;
                buckets[hour]+=row.Total;
                lastHour=Math.Max(lastHour,hour);
            }
            for(int i=0;i<=lastHour;i++)
                Chart.Add(new Group(today.AddHours(i).ToString("HH:mm"),"",buckets[i]));
            Caption="Hourly";
        }else{
            var first=period=="All time"?today.AddDays(-13):start;
            if(first.Year==1)first=today.AddDays(-13);
            for(var d=first;d<end;d=d.AddDays(1)){
                long amount;byDay.TryGetValue(d,out amount);
                Chart.Add(new Group(d.ToString("MMM d"),d==today?"Today":"",amount));
            }
            Caption="Daily";
        }
    }
}
