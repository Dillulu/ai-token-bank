using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Globalization;
using D=System.Collections.Generic.Dictionary<string,object>;

public class Meter {
    public const int Skew=10;
    public double Used; public bool Approximate;
    public int Minutes;
    public long Reset, Seen;
    public string Caption {get{return Minutes==10080?"Weekly":Minutes==300?"5h session":Minutes==60?"Hourly":Minutes%60==0?(Minutes/60)+"h window":Minutes+"m window";}}
    internal bool ValidReport {
        get{
            if(Minutes<1||Minutes>525600||Seen<=0||Seen>DateTime.UtcNow.AddMinutes(Skew).Ticks||
                !(Used>=0&&Used<=100))return false;
            return Reset==0?Approximate:Reset>Seen&&Reset-Seen<=TimeSpan.FromMinutes(Minutes+Skew).Ticks;
        }
    }
    public bool Active {
        get{return ValidReport&&(Reset>0?Reset>DateTime.UtcNow.Ticks:Seen>DateTime.UtcNow.AddHours(-1).Ticks);}
    }
    public string Left {get{return Active?(100-Used).ToString("0.#")+"%":"—";}}
    public string Hint(){
        if(!Active)return "Awaiting a new report";
        if(Reset==0)return "No reset time reported";
        var dt=new DateTime(Reset,DateTimeKind.Utc).ToLocalTime();
        return (Approximate?"Resets around ":"Resets ")+dt.ToString(dt.Date==DateTime.Today?"HH:mm":"MMM d, HH:mm");
    }
    public static Meter From(D d,long seen){
        object pct,mins,epoch;
        if(d==null||seen<=0||!d.TryGetValue("used_percent",out pct)||!d.TryGetValue("window_minutes",out mins)||!d.TryGetValue("resets_at",out epoch))return null;
        double use;int window;decimal reset;
        if(!Double.TryParse(Convert.ToString(pct,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out use)||Double.IsNaN(use)||use<0||use>100||
            !int.TryParse(Convert.ToString(mins),out window)||window<1||window>525600||
            !decimal.TryParse(Convert.ToString(epoch,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out reset)||
            reset!=Decimal.Truncate(reset)||reset<1||reset>32503680000L)return null;
        return new Meter{Used=use,Minutes=window,Seen=seen,Reset=621355968000000000L+(long)reset*10000000L};
    }
}
public class Limits {
    public string Name,Key;
    [System.Web.Script.Serialization.ScriptIgnore] public string Email,Plan,Space,PairKey;
    [System.Web.Script.Serialization.ScriptIgnore] public bool Current,Direct,Mixed;
    bool directShort,directWeek;
    public string PlanLabel(){
        string kind=Space;
        if(kind==null&&(Plan=="Team"||Plan=="Business"||Plan=="Enterprise"||Plan=="Edu"))kind="Workspace";
        return (Plan??"Plan unknown")+(kind==null?"":"  ·  "+kind);
    }
    public bool LocalOnly;
    [System.Web.Script.Serialization.ScriptIgnore] public bool Ambiguous;
    static bool SameWindow(Meter a,Meter b){
        return a!=null&&b!=null&&a.Minutes==b.Minutes&&a.Reset>0&&b.Reset>0&&Math.Abs(a.Reset-b.Reset)<=TimeSpan.TicksPerSecond*3;
    }
    public string Provider{get{return (Key??"").StartsWith("Antigravity")?"Antigravity":(Key??"").StartsWith("Codex")?"Codex":Key;}}
    public bool Recent{get{return Latest>DateTime.UtcNow.AddMinutes(-10).Ticks;}}
    public string Stamp{get{return ReportTime(false);}}
    internal string ReportTime(bool seconds){
        if(Latest<=0)return "No report";
        var when=new DateTime(Latest,DateTimeKind.Utc).ToLocalTime();
        return when.ToString((when.Date==DateTime.Today?"":"MMM d, ")+(seconds?"HH:mm:ss":"HH:mm"));
    }
    public static List<Limits> LoadExternal(string file){
        var valid=new List<Limits>();
        string path=Path.Combine(Store.Dir,file);
        try{
            if(!Store.SafePath(path)||!File.Exists(path)||new FileInfo(path).Length>32768)return valid;
            foreach(var l in Store.Load<List<Limits>>(file)??new List<Limits>()){
                if(l==null)continue;
                bool ag=file=="antigravity-limits.json";
                if(ag?l.Key!="Antigravity Gemini"&&l.Key!="Antigravity Claude":l.Key!="Claude Code")continue;
                l.Name=ag?(l.Key=="Antigravity Gemini"?"Antigravity  /  Gemini":"Antigravity  /  Claude & GPT"):"Claude Code";
                l.LocalOnly=false;
                if(l.Short!=null&&!Valid(l.Short,300))l.Short=null;
                if(l.Week!=null&&!Valid(l.Week,10080))l.Week=null;
                if(l.Latest>0&&!valid.Any(x=>x.Key==l.Key))valid.Add(l);
            }
        }catch{valid.Clear();}
        return valid;
    }
    static bool Valid(Meter m,int minutes){
        return m.Minutes==minutes&&m.ValidReport;
    }
    public Meter Short,Week;
    public long Latest {get{return Math.Max(Short==null?0:Short.Seen,Week==null?0:Week.Seen);}}
    public void Add(Meter m){
        if(m==null||!m.ValidReport)return;
        if(m.Minutes>=10080){if(Week==null||m.Seen>=Week.Seen)Week=m;}
        else if(Short==null||m.Seen>=Short.Seen)Short=m;
    }
    public void Read(D d,long seen){
        if(d==null)return;
        object key;
        foreach(string field in new[]{"primary","secondary"})if(d.TryGetValue(field,out key))Add(Meter.From(key as D,seen));
    }
    static bool PreferDirect(Meter session,Meter direct){
        return direct!=null&&direct.Active&&(session==null||!session.Active||direct.Seen>=session.Seen);
    }
    void MergeProfile(Profile p,long planTime){
        Email=p.Label;Space=p.Space;
        if(p.Report!=null){
            if(PreferDirect(Short,p.Report.Short)){Short=p.Report.Short;directShort=true;}
            if(PreferDirect(Week,p.Report.Week)){Week=p.Report.Week;directWeek=true;}
        }
        Direct=directShort||directWeek;
        if(p.Plan!=null&&(Current||Plan==null||(Direct&&p.Report.Latest>=planTime)))Plan=p.Plan;
    }
    // An account-bound report can be trusted even if another thread was
    // resumed under its login. Only discard the unverified matching window.
    void Resolve(bool shortConflict,bool weekConflict){
        bool dropShort=!directShort&&Short!=null&&shortConflict;
        bool dropWeek=!directWeek&&Week!=null&&weekConflict;
        // A newer but ambiguous session must not erase the last active,
        // account-bound reading. Never carry it across an account or plan change.
        Profile saved;
        if((dropShort||dropWeek)&&PairKey!=null&&Identity.Known.TryGetValue(PairKey,out saved)
            &&saved.Report!=null&&(Plan==null||Plan==saved.Plan)){
            if(dropShort&&Identity.Live(saved.Report.Short)){Short=saved.Report.Short;directShort=true;dropShort=false;}
            if(dropWeek&&Identity.Live(saved.Report.Week)){Week=saved.Report.Week;directWeek=true;dropWeek=false;}
            Direct=directShort||directWeek;
        }
        if(dropShort)Short=null;
        if(dropWeek)Week=null;
        Mixed=Direct&&((!directShort&&Short!=null&&Short.Active)||(!directWeek&&Week!=null&&Week.Active));
        Ambiguous=(dropShort||dropWeek)&&Short==null&&Week==null;
        if(Ambiguous&&!Current)Plan=null;
    }
    public static List<Limits> Build(Index ix){
        var result=new List<Limits>();
        foreach(var g in ix.Files.Values.Where(s=>s.Kind=="Codex").GroupBy(s=>s.Account)){
            int n=ix.Accounts.IndexOf(g.Key)+1;
            var l=new Limits{Key="Codex "+n,Name=n>0?"Codex  /  Account "+n:"Codex",PairKey=g.Key};
            // A plan transition does not invalidate the account forever.
            // Ignore older plans after a newer named plan has been observed.
            var latest=g.Where(s=>s.Plan!=null).OrderByDescending(s=>s.PlanTime).FirstOrDefault();
            long planTime=latest==null?0:latest.PlanTime;
            bool conflict=latest!=null&&g.Any(s=>s.Plan!=null&&s.Plan!=latest.Plan&&s.PlanTime==planTime);
            if(latest!=null&&!conflict)l.Plan=latest.Plan;
            foreach(var s in g){
                if(s.Rate==null||conflict||(s.Plan!=null&&s.Plan!=l.Plan))continue;
                l.Add(s.Rate.Short);l.Add(s.Rate.Week);
            }
            Profile p;
            if(g.Key!=null&&Identity.Known.TryGetValue(g.Key,out p)){
                l.Current=g.Key==Identity.Current;
                l.MergeProfile(p,planTime);
            }
            if(l.Email==null&&g.Key!=null){
                var users=g.Select(s=>s.User).Where(v=>v!=null).Distinct().ToArray();
                if(users.Length==1){
                    var matches=Identity.Known.Values.Where(v=>v.User==users[0]&&v.Label!=null).Select(v=>v.Label).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if(matches.Length==1)l.Email=matches[0];
                }
            }
            l.Ambiguous=conflict&&!l.Direct;
            result.Add(l);
        }
        Profile current;
        if(Identity.Current!=null&&!result.Any(r=>r.Current)&&Identity.Known.TryGetValue(Identity.Current,out current)){
            var active=new Limits{Current=true,Name="Codex",Key="Codex active",PairKey=current.Key};
            active.MergeProfile(current,0);
            result.Add(active);
        }
        // Evaluate the whole set before mutating any account. Otherwise the
        // result depends on group order when both reports came from logs.
        var checks=result.Select(l=>new {
            Account=l,
            Short=result.Any(o=>o!=l&&SameWindow(l.Short,o.Short)),
            Week=result.Any(o=>o!=l&&SameWindow(l.Week,o.Week))
        }).ToList();
        foreach(var check in checks){
            var l=check.Account;
            if(l.Ambiguous)continue;
            bool changed=Identity.Current!=null&&!l.Current&&Identity.Stamp>0;
            l.Resolve(check.Short||(changed&&l.Short!=null&&l.Short.Seen>=Identity.Stamp),
                      check.Week||(changed&&l.Week!=null&&l.Week.Seen>=Identity.Stamp));
        }
        result=result.OrderByDescending(r=>r.Current).ThenByDescending(r=>r.Latest).ToList();
        var feeds=LoadExternal("antigravity-limits.json").Concat(LoadExternal("claude-limits.json")).ToList();
        var names=ix.Files.Values.Select(f=>f.Kind).Concat(feeds.Select(f=>f.Provider)).Where(k=>k!="Codex").Distinct().OrderBy(k=>k);
        foreach(string provider in names){
            var rates=feeds.Where(f=>f.Provider==provider).ToList();
            if(rates.Count>0){result.AddRange(rates);continue;}
            var metered=ix.Files.Values.Where(f=>f.Kind==provider&&f.Rows.Count>0).ToList();
            bool local=provider=="OpenCode"&&metered.Count>0&&metered.All(f=>f.Backend=="local");
            result.Add(new Limits{Key=provider,Name=provider,LocalOnly=local});
        }
        return result;
    }
}
