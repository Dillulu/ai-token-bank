using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
class Audit {
    static void Check(bool ok){if(!ok)throw new Exception("Assertion failed");}
    static void Main(){
        var sw=Stopwatch.StartNew();int changed;
        var idx=Store.Load<Index>(Index.Cache).Refresh(out changed);
        foreach(var g in idx.Unique().GroupBy(x=>x.Kind)){
            var counts=g.SelectMany(s=>s.Rows);
            Console.WriteLine("{0}: {1} sessions, {2} measured, {3:N0} tokens, {4} malformed",g.Key,g.Count(),g.Count(s=>s.Sum()>0),counts.Sum(r=>r.Total),g.Sum(s=>s.Bad));
            foreach(var m in counts.GroupBy(r=>r.Model).OrderByDescending(k=>k.Sum(r=>r.Total)))Console.WriteLine("{0} {1:N0}",m.Key,m.Sum(r=>r.Total));
        }
        Check(idx.Files.Values.Where(x=>x.Kind=="Codex").All(x=>x.Last.Total==x.Sum()));
        Console.WriteLine("{0} changed / {1} indexed in {2}s. {3} accounts, {4} errors",changed,idx.Files.Count,sw.Elapsed.TotalSeconds,idx.Accounts.Count,idx.Errors);
        string f=Path.GetTempFileName();
        try{
            string one="{\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":100,\"cached_input_tokens\":70,\"output_tokens\":20,\"reasoning_output_tokens\":8,\"total_tokens\":120}}}}\n";
            File.WriteAllText(f,one+one+"{bad\n"+one.Substring(0,15));
            var s=Index.Parse(f,null,"Codex","a",new FileInfo(f).Length,0);
            Check(s.Sum()==120&&s.Last.Fresh==30&&s.Last.Think==8);
            File.AppendAllText(f,one.Substring(15).Replace("100","200").Replace("120","220"));
            s=Index.Parse(f,s,"Codex","a",new FileInfo(f).Length,1);
            Check(s.Sum()==220&&s.Rows.Sum(x=>x.Fresh)==130);
            File.WriteAllText(f,"{\"input_tokens\":2,\"cache_read_tokens\":9,\"output_tokens\":6}\n{\"input_tokens\":2,\"cache_read_tokens\":9,\"output_tokens\":6}\n");
            s=Index.Parse(f,null,"Antigravity","b",new FileInfo(f).Length,1);
            Check(s.Sum()==34);
            var test=new Index();test.Files.Add("a",s);test.Files.Add("b",s);Check(test.Unique().Count()==1);
            string claude="{\"type\":\"assistant\",\"requestId\":\"q\",\"message\":{\"id\":\"m\",\"model\":\"claude-sonnet-5-5\",\"usage\":{\"input_tokens\":10,\"cache_creation_input_tokens\":5,\"cache_read_input_tokens\":15,\"output_tokens\":41}}}\n";
            File.WriteAllText(f,claude+claude);
            var c=Index.Parse(f,null,"Claude Code","c",new FileInfo(f).Length,1);
            test.Files.Add("c",c);
            Check(c.Sum()==71 && test.Unique().Sum(x=>x.Sum())==105);
            long now=DateTime.UtcNow.Ticks;
            var limits=new Limits();
            limits.Add(new Meter{Minutes=300,Used=21,Seen=now,Reset=now+TimeSpan.TicksPerHour});
            limits.Add(new Meter{Minutes=10080,Used=68,Seen=now,Reset=now+TimeSpan.TicksPerDay});
            limits.Add(new Meter{Minutes=300,Used=87,Seen=now+TimeSpan.TicksPerHour,Reset=now+TimeSpan.TicksPerDay});
            Check(limits.Short.Left=="79%" && limits.Week.Left=="32%");
            Check(!new Meter{Minutes=300,Used=3,Seen=now-TimeSpan.TicksPerHour,Reset=now-1}.Active);
            Console.WriteLine("PASS remaining quotas, expired reset, future observation");
            var view=new Stats(idx,"All time");
            Check(view.All.Total==idx.Unique().Sum(x=>x.Sum())&&view.Models.Sum(m=>m.Amount)==view.All.Total&&view.Providers.Sum(q=>q.Amount)==view.All.Total);
            var firstMonth=new DateTime(2000,1,1).Ticks;
            var tomorrow=DateTime.Today.AddDays(1).Ticks;
            Check(view.Months.Sum(q=>q.Amount)==idx.Unique().SelectMany(x=>x.Rows).Where(r=>r.At>=firstMonth&&r.At<tomorrow).Sum(r=>r.Total));
            Check(view.Accounts.Sum(q=>q.Amount)==idx.Unique().Where(x=>x.Kind=="Codex").Sum(x=>x.Sum()));
            foreach(var period in new[]{"Today","7 days","30 days"}.Concat(view.Months.Select(m=>m.Name))){
                var window=new Stats(idx,period);Check(window.Chart.Sum(pt=>pt.Amount)==window.All.Total);
            }
            Console.WriteLine("PASS Claude duplicate, models, accounts, months, daily and hourly sums");
            Console.WriteLine("Total {0:N0} / priced {1:N0} / API estimate {2:N2}",view.All.Total,view.Priced,view.Value);
            Console.WriteLine("PASS cumulative, repeated checkpoints, partial writes, append, per-step sums, duplicate sessions");
        }finally{File.Delete(f);}
    }
}
