using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using D=System.Collections.Generic.Dictionary<string,object>;

static class AccountingChecks {
    static int passed;
    static void Check(bool ok,string title){
        if(!ok)throw new InvalidOperationException("Accounting check failed: "+title);
        passed++;
    }
    static Meter Report(int minutes,int age,int until,double used){
        return new Meter{Seen=DateTime.UtcNow.AddMinutes(-age).Ticks,Reset=DateTime.UtcNow.AddMinutes(until).Ticks,Minutes=minutes,Used=used};
    }
    static void Quotas(){
        string a="account-a",b="account-b";
        var ix=new Index{Accounts={a,b}};
        var recent=new Session{Kind="Codex",Id="new",Account=a,Plan="Pro",PlanTime=DateTime.UtcNow.AddMinutes(-3).Ticks,
            Rate=new Limits{Short=Report(300,3,80,12),Week=Report(10080,3,960,20)}};
        ix.Files["new"]=recent;
        ix.Files["old"]=new Session{Kind="Codex",Id="old",Account=a,Plan="Plus",PlanTime=DateTime.UtcNow.AddDays(-8).Ticks,
            Rate=new Limits{Short=Report(300,12000,-11990,60),Week=Report(10080,12000,-2000,80)}};
        var q=Limits.Build(ix).Single();
        Check(!q.Ambiguous&&q.Plan=="Pro"&&q.Short.Left=="88%"&&q.Week.Left=="80%","monotonic plan change");
        var p=new Profile{Key=a,Plan="Plus",Report=new Limits{Short=Report(300,300,-2,35),Week=Report(10080,400,-1,20)}};
        Identity.Known[a]=p;
        q=Limits.Build(ix).Single();
        Check(!q.Direct&&q.Short.Left=="88%"&&q.Week.Left=="80%"&&q.Plan=="Pro","expired account report");
        p.Plan="Pro";
        p.Report=new Limits{Short=Report(300,1,15,37),Week=Report(10080,10,970,41)};
        q=Limits.Build(ix).Single();
        Check(q.Mixed&&q.Short.Left=="63%"&&q.Week.Left=="80%","most recent report for each window");
        p.Report.Short=null;
        p.Report.Week=Report(10080,1,720,55);
        q=Limits.Build(ix).Single();
        Check(q.Mixed&&q.Short.Left=="88%"&&q.Week.Left=="45%","missing direct short window");
        p.Report=null;
        var other=new Session{Kind="Codex",Id="other",Account=b,Rate=new Limits{Short=recent.Rate.Short}};
        ix.Files["other"]=other;
        recent.Rate.Week=null;
        Check(Limits.Build(ix).All(x=>x.Ambiguous&&x.Short==null),"shared short only");
        recent.Rate.Week=Report(10080,3,960,20);
        other.Rate.Week=Report(10080,6,560,41);
        Check(Limits.Build(ix).All(x=>x.Short==null&&x.Week!=null),"only conflicting window hidden");
        other.Rate.Short=Report(300,1,110,5);
        other.Rate.Week=recent.Rate.Week;
        Check(Limits.Build(ix).All(x=>x.Week==null&&x.Short!=null),"shared weekly window");
        Identity.Current=a;
        Identity.Stamp=DateTime.UtcNow.AddMinutes(-10).Ticks;
        p.Report=new Limits{Short=Report(300,0,70,52),Week=Report(10080,0,960,42)};
        var rates=Limits.Build(ix);
        Check(rates[0].Current&&rates[0].Direct&&rates[0].Week.Left=="58%"&&rates[1].Latest==0,"resumed thread cannot override direct account");
        // Both session windows are newer but shared across logins. Retain the
        // verified account report instead of clearing both meters on every append.
        other.Rate.Short=recent.Rate.Short;
        p.Report=new Limits{Short=Report(300,8,70,52),Week=Report(10080,8,960,42)};
        var resumed=Limits.Build(ix).First(r=>r.Current);
        Check(resumed.Direct&&!resumed.Ambiguous&&resumed.Short.Left=="48%"&&resumed.Week.Left=="58%","verified windows survive conflicting later logs");
        p.Report.Short=Report(300,10,-1,10);
        resumed=Limits.Build(ix).First(r=>r.Current);
        Check(resumed.Short==null&&resumed.Week.Left=="58%","expired account window never revived");
        var fresh=new Profile{Key=a,Plan="Pro",Report=new Limits{Short=Report(300,0,32,11)}};
        Identity.RetainVerified(fresh,p);
        Check(fresh.Report.Week==p.Report.Week&&fresh.Report.Short.Left=="89%","partial response keeps valid weekly reading");
        foreach(var changed in new[]{new Profile{Key=b,Plan="Pro"},new Profile{Key=a,Plan="Plus"},new Profile{Key=a,User="changed",Plan="Pro"}}){
            Identity.RetainVerified(changed,p);
            Check(changed.Report==null,"no fallback across a different login or plan");
        }
        int attempts=0;
        foreach(int delay in new[]{5,15,30,60,120,120})Check(Identity.NextCheck(null,ref attempts)==delay,"bounded automatic retry");
        Check(Identity.NextCheck(fresh.Report,ref attempts)==300&&attempts==0,"successful quota resets retry");
        var start=DateTime.UtcNow;
        var clock=new QuotaRefresh();
        clock.Start(start);
        clock.Finish(start.AddSeconds(1),fresh.Report);
        Check(clock.Due==start.AddSeconds(301),"five minute idle check after success");
        Check(clock.Activity(start.AddSeconds(3))&&clock.Due==start.AddSeconds(30),"one write schedules a trailing quota read");
        for(int i=4;i<31;i++)clock.Activity(start.AddSeconds(i));
        Check(clock.Due==start.AddSeconds(30),"continuous writes cannot postpone a quota read");
        clock.Start(start.AddSeconds(30));
        Check(!clock.Activity(start.AddSeconds(32)),"activity while reading never overlaps");
        clock.Finish(start.AddSeconds(35),fresh.Report);
        Check(clock.Due==start.AddSeconds(60),"activity while reading gets a follow-up");
        clock.Start(start.AddSeconds(60));
        clock.Finish(start.AddSeconds(61),fresh.Report);
        Check(clock.Due==start.AddSeconds(361),"quiet after burst returns to idle");
        Check(clock.Activity(start.AddSeconds(200))&&clock.Due==start.AddSeconds(202),"usage after idle refreshes promptly");
        for(int i=0;i<5;i++){
            clock.Start(start);
            clock.Finish(start,null);
        }
        Check(!clock.Activity(start.AddSeconds(35))&&clock.Due==start.AddSeconds(120),"respect unavailable provider backoff");
        var before=new Index();
        var after=new Index();
        after.Files["other"]=new Session{Kind="Claude Code",Last=new Count{Output=8}};
        Check(!QuotaRefresh.UsageChanged(before,after),"other providers do not poll Codex");
        var initial=new Session{Kind="Codex"};
        after.Files["test"]=initial;
        Check(!QuotaRefresh.UsageChanged(before,after),"no quota read for metadata only");
        before.Files["test"]=initial;
        var more=initial.ForAppend();
        after.Files["test"]=more;
        more.Last=new Count{Output=1};
        Check(QuotaRefresh.UsageChanged(before,after),"any new Codex token checkpoint");
        more.Last=initial.Last;
        more.Rate=fresh.Report;
        Check(QuotaRefresh.UsageChanged(before,after),"rate-only change");
        Check(!QuotaRefresh.UsageChanged(after,after),"no activity on unchanged scan");
        fresh.Report.Short.Reset=DateTime.UtcNow.AddSeconds(24).Ticks;
        int due=Identity.NextCheck(fresh.Report,ref attempts);
        Check(due>=23&&due<=27,"refresh around a quota reset");
        clock.Start(DateTime.UtcNow);
        clock.Finish(DateTime.UtcNow,fresh.Report);
        var resetDue=clock.Due;
        clock.Activity(DateTime.UtcNow);
        Check(clock.Due==resetDue,"usage cannot delay an earlier reset");
        Identity.Current=null;Identity.Stamp=0;Identity.Known.Clear();
        ix.Files["old"].PlanTime=recent.PlanTime;
        Check(Limits.Build(ix).First(x=>x.PairKey==a).Ambiguous,"simultaneous different plans");
        var skew=Report(300,0,306,3);
        Check(skew.Active,"six minutes of clock skew");
        var window=new D{{"used_percent",4.5},{"window_minutes",300},{"resets_at",1798481470.0m}};
        Check(Meter.From(window,1).Reset==621355968000000000L+1798481470L*TimeSpan.TicksPerSecond,"whole decimal reset");
        window["resets_at"]=1798481470.25m;
        Check(Meter.From(window,1)==null,"reject fractional epoch");
        // The two local 01:30 instants in US Eastern time are an hour apart.
        // This test remains deterministic in other system time zones.
        var dst=new Session{Kind="Codex"};
        foreach(string offset in new[]{"-04:00","-05:00"}){
            var time="2024-11-03T01:30:00"+offset;
            var point=DateTimeOffset.Parse(time,CultureInfo.InvariantCulture);
            window["resets_at"]=(point.UtcDateTime.AddHours(1).Ticks-621355968000000000L)/TimeSpan.TicksPerSecond;
            Index.Consume(dst,new D{{"timestamp",time},{"type","event_msg"},{"payload",new D{{"type","token_count"},{"rate_limits",new D{{"primary",window}}}}}});
            Check(dst.Rate.Short.Seen==point.UtcDateTime.Ticks,"UTC offset preserved "+offset);
        }
    }
    static void Snapshots(){
        const string file="concurrent.json";
        Store.Save(file,new[]{1,1});
        int reads=0,bad=0,stop=0;
        var reader=new Thread(new ThreadStart(delegate{
            while(Volatile.Read(ref stop)==0){
                var row=Store.Load<List<int>>(file);
                if(row.Count!=2||row[0]!=row[1])Interlocked.Increment(ref bad);
                Interlocked.Increment(ref reads);
            }
        })){IsBackground=true};
        reader.Start();
        try{
            Check(SpinWait.SpinUntil(()=>Volatile.Read(ref reads)>0,5000),"reader startup");
            for(int i=1;i<=200;i++)Store.Save(file,new[]{i,i});
        }finally{Volatile.Write(ref stop,1);reader.Join(5000);}
        Check(!reader.IsAlive&&reads>1&&bad==0&&Store.Load<List<int>>(file)[0]==200,"concurrent snapshot reads");
        Check(Directory.GetFiles(Store.Dir,"*.new").Length==0,"no pending snapshots");
        bool refused=false;
        try{Store.Save(@"..\escape.json",new[]{1});}catch(IOException){refused=true;}
        Check(refused,"reject non-leaf cache name");
        Check(Store.SafePath(Path.Combine(Store.Dir,"pending","new.json")),"safe absent leaf");
    }
    static void Accounting(){
        var ix=new Index();
        var today=DateTime.Today;
        var active=new Session{Kind="Codex",Id="active"};
        active.Record(today.AddHours(23).Ticks,new Count{Fresh=200},"openai/gpt-6.3-astra");
        active.Record(today.AddHours(4).Ticks,new Count{Output=30},"anthropic/claude-sonnet-5-5");
        active.Record(today.AddHours(5).Ticks,new Count{Read=7},null);
        ix.Files["active"]=active;
        var stats=new Stats(ix,"Today");
        Check(stats.All.Total==237&&stats.Chart.Sum(g=>g.Amount)==237,"today includes late-hour counters");
        Check(stats.Priced==230&&stats.Models.Any(m=>m.Name=="Unspecified"),"prefixed rates and null model");
        active.Record(new DateTime(1970,1,1).Ticks,new Count{Fresh=2},"undated");
        Check(!new Stats(ix,"All time").Months.Any(m=>m.Name=="Jan 1970"),"no invalid month");
        var huge=new Session{Kind="Antigravity",Id="huge"};
        huge.Record(today.Ticks,new Count{Fresh=5000000000000000L},"sample");
        ix.Files["huge"]=huge;
        Check(!new Stats(ix,"All time").Models.First().Detail.StartsWith("<"),"percentage overflow");
        string f=Path.Combine(Store.Dir,"single.jsonl");
        File.WriteAllText(f,"{\"input_tokens\":15,\"output_tokens\":2}",new UTF8Encoding(true));
        var one=Index.Parse(f,null,"Antigravity","single",new FileInfo(f).Length,0);
        Check(one.Sum()==17,"BOM with no newline");
        Index.Consume(one,new D{{"input_tokens",5},{"output_tokens",4},{"reasoning_output_tokens",5}});
        Check(one.Bad==1&&one.Sum()==17,"invalid Antigravity reasoning");
        var parent=new Session{Kind="Codex"};var child=new Session{Kind="Codex"};
        string stamp="2026-01-10T05:00:00Z";
        var p=new D{{"timestamp",stamp},{"type","session_meta"},{"payload",new D{{"id","p"}}}};
        var c=new D{{"timestamp",stamp},{"type","session_meta"},{"payload",new D{{"id","c"},{"forked_from_id","p"}}}};
        var counters=new D{{"input_tokens",10},{"output_tokens",2}};
        var eventRow=new D{{"timestamp",stamp},{"type","event_msg"},{"payload",new D{{"type","token_count"},{"info",new D{{"total_token_usage",counters}}}}}};
        Index.Consume(parent,p);Index.Consume(parent,eventRow);
        Index.Consume(child,c);Index.Consume(child,p);Index.Consume(child,eventRow);
        eventRow["timestamp"]="2026-01-10T05:00:01Z";counters["input_tokens"]=20;
        Index.Consume(child,eventRow);child.Bad=2;
        var branch=new Index();
        branch.Files["parent"]=parent;branch.Files["child"]=child;
        branch.Files["cc"]=new Session{Kind="Claude Code",Id="cc",Bad=3};
        Check(branch.Unique().Sum(x=>x.Sum())==22,"fork checkpoint at creation instant");
        Check(branch.Unique().Sum(x=>x.Bad)==5,"preserved malformed counts");
    }
    static void Updates(){
        var dir=Path.Combine(Store.Home,@".gemini\antigravity\brain\local\.system_generated\logs");
        Directory.CreateDirectory(dir);
        var file=Path.Combine(dir,"transcript.jsonl");
        var row="{\"input_tokens\":15,\"output_tokens\":5}\n";
        File.WriteAllText(file,row);
        int n;
        var start=new Index().Refresh(out n);
        File.AppendAllText(file,row);
        var next=start.RefreshWrites(new[]{file},out n);
        Check(n==1&&next.Unique().Sum(x=>x.Sum())==40&&start.Unique().Sum(x=>x.Sum())==20,"single write and snapshot isolation");
        Check(Object.ReferenceEquals(next,next.RefreshWrites(new[]{file},out n))&&n==0,"duplicate watcher notifications");
        var routed=next.RefreshWrites(new[]{file+".new"},out n);
        Check(!Object.ReferenceEquals(next,routed)&&routed.Unique().Sum(x=>x.Sum())==40,"unknown changes trigger reconciliation");
        File.Delete(file);
        var empty=routed.RefreshWrites(new[]{file},out n);
        Check(empty.Files.Count==0,"deleted log triggers reconciliation");
        var folder=Path.Combine(Store.Home,@".codex\sessions");
        Directory.CreateDirectory(folder);
        var log=Path.Combine(folder,"rollout-test.jsonl");
        var counter="{\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":15,\"output_tokens\":5}}}}\n";
        File.WriteAllText(log,counter);
        var first=empty.Refresh(out n);
        Check(QuotaRefresh.UsageChanged(empty,first),"full discovery sees Codex usage");
        File.AppendAllText(log,counter);
        var duplicate=first.RefreshWrites(new[]{log},out n);
        Check(!QuotaRefresh.UsageChanged(first,duplicate),"duplicate checkpoint does not poll");
        File.AppendAllText(log,counter.Replace(":15",":17"));
        var last=duplicate.RefreshWrites(new[]{log},out n);
        Check(QuotaRefresh.UsageChanged(duplicate,last)&&last.Unique().Sum(x=>x.Sum())==22,"new token delta schedules quota read");
    }
    public static void RunSuite(){
        string home=Store.Home,dir=Store.Dir,current=Identity.Current;
        var profiles=Identity.Known;
        long stamp=Identity.Stamp;
        try{
            passed=0;
            Store.Home=Store.Dir=Path.Combine(Environment.CurrentDirectory,"accounting-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Store.Dir);
            Identity.Known=new Dictionary<string,Profile>();Identity.Current=null;Identity.Stamp=0;
            Snapshots();Quotas();Accounting();Updates();
            Console.WriteLine("PASS {0} accounting checks including 200 concurrent writes",passed);
        }finally{
            Store.Home=home;Store.Dir=dir;
            Identity.Known=profiles;Identity.Current=current;Identity.Stamp=stamp;
        }
    }
}
