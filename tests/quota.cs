using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
class QuotaChecks {
 static DateTime utc=DateTime.UtcNow;
 static int pass,fail;
 static long Unix(int offset){return (utc.AddMinutes(offset).Ticks-621355968000000000L)/10000000L;}
 static string iso(int offset){return utc.AddMinutes(offset).ToString("o");}
 static string snapshot(int seen,string primary,string secondary,string scope="codex"){
  return "{\"type\":\"event_msg\",\"timestamp\":\""+iso(seen)+"\",\"payload\":{\"type\":\"token_count\",\"info\":null,\"rate_limits\":{\"limit_id\":\""+scope+"\",\"primary\":"+primary+",\"secondary\":"+secondary+"}}}\n";}
 static string meter(string percent,int window,int reset){return "{\"used_percent\":"+percent+",\"window_minutes\":"+window+",\"resets_at\":"+Unix(reset)+"}";}
 static string checkpoint(string input,string cached,string output,string reasoning,string total,string time="2026-02-01T05:00:00Z"){
  return "{\"type\":\"event_msg\",\"timestamp\":\""+time+"\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":"+input+",\"cached_input_tokens\":"+cached+",\"output_tokens\":"+output+",\"reasoning_output_tokens\":"+reasoning+",\"total_tokens\":"+total+"}}}}\n";}
 static Session Read(string account,string id,string body,string kind="Codex"){
  var header=kind=="Codex"?"{\"type\":\"session_meta\",\"timestamp\":\""+iso(-80)+"\",\"payload\":{\"id\":\""+id+"\",\"creator_account_id\":\""+account+"\"}}\n":"";
  string f="synthetic-quota.jsonl";File.WriteAllText(f,header+body);
  return Index.Parse(f,null,kind,id,new FileInfo(f).Length,1);}
 static void test(string label,bool good){if(good){pass++;Console.WriteLine("PASS "+label);}else{fail++;Console.WriteLine("FAIL "+label);}}
 public static void RunSuite(){
  Store.Home=Path.Combine(Environment.CurrentDirectory,"fake-quota");
  Store.Dir=Path.Combine(Environment.CurrentDirectory,"qa-quota");
  CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
  string alpha="test-alice-account",beta="test-bob-account";
  var ix=new Index();
  ix.Accounts.Add(Store.Hash(alpha));ix.Accounts.Add(Store.Hash(beta));
  ix.Files["a"]=Read(alpha,"test-a-1",snapshot(-20,meter("20.5",300,10),meter("66",10080,1000)));
  ix.Files["aa"]=Read(alpha,"test-a-2",snapshot(-15,meter("30",300,10),"null")+snapshot(-22,meter("60",300,5),"null")+snapshot(-2,meter("12",300,5),"null","other-quota"));
  ix.Files["b"]=Read(beta,"test-b-1",snapshot(-10,meter("100",60,5),meter("0",10080,800)));
  ix.Files["ag"]=Read("","test-ag-1","{}\n","Antigravity");
  var usage=new Stats(ix,"All time");
  var rates=usage.Rates;
  test("3 providers/accounts",rates.Count==3);
  test("latest account first",rates[0].Key=="Codex 2");
  test("stable labels",rates[1].Name=="Codex  /  Account 1");
  test("independent session report",rates[1].Short.Left=="70%");
  test("older valid week retained",rates[1].Week.Left=="34%");
  test("correct 5h label",rates[1].Short.Caption=="5h session");
  test("correct hourly label",rates[0].Short.Caption=="Hourly");
  test("weekly 100% and hourly 0%",rates[0].Week.Left=="100%"&&rates[0].Short.Left=="0%");
  test("reset converted to local",rates[0].Short.Hint().Contains(utc.AddMinutes(5).ToLocalTime().ToString("HH:mm")));
  test("providers missing report",rates[2].Short==null&&rates[2].Week==null);
  test("no token count from quota-only events",usage.All.Total==0);
  test("no account leakage",!Store.Json().Serialize(ix).Contains(alpha)&&!Store.Json().Serialize(ix).Contains(beta));
  Store.Save("ix.json",ix);
  var restored=Store.Load<Index>("ix.json");
  test("roundtrip",Limits.Build(restored)[1].Short.Left=="70%");
  var stale=Read(alpha,"stale",snapshot(-90,meter("14",300,-1),meter("88",10080,200)));
  test("expired session",!stale.Rate.Short.Active&&stale.Rate.Short.Left=="—"&&stale.Rate.Week.Active);
  var inval=Read(alpha,"invalid",snapshot(-2,meter("101",300,1),meter("-1",10080,200)));
  test("invalid percent",inval.Rate.Short==null&&inval.Rate.Week==null);
  var reversed=Read(alpha,"reversed",snapshot(-2,meter("20",10080,300),meter("28",300,50)));
  test("reverse field order",reversed.Rate.Short.Left=="72%"&&reversed.Rate.Week.Left=="80%");
  var future=Read(alpha,"future",snapshot(-4,meter("56",300,15),meter("40",10080,500))+snapshot(120,meter("75",300,200),meter("89",10080,4000)));
  test("future timestamp preserves valid preceding report",future.Rate.Short.Left=="44%"&&future.Rate.Week.Left=="60%");
  var invalid=Read(alpha,"invalid",checkpoint("100","50","20","10","120")+checkpoint("120","121","20","10","140")+checkpoint("200","50","20","10","999"));
  test("malformed total and over-cached skipped",invalid.Sum()==120&&invalid.Bad==2);
  var think=Read(alpha,"think",checkpoint("100","50","20","10","120")+checkpoint("120","50","20","40","140"));
  test("reasoning within output",think.Last.Think<=think.Last.Output);
  var shift=Read(alpha,"shift",checkpoint("100","50","20","10","120")+checkpoint("110","80","22","12","132","2026-03-01T05:00:00Z"));
  test("redistribute read/fresh",shift.Sum()==132&&shift.Rows.Count==2&&shift.Rows[0].Total==120&&shift.Rows[1].Total==12&&shift.Rows.Sum(x=>x.Read)==80&&shift.Rows.Sum(x=>x.Fresh)==30);
  var ag=Read("","ag","{\"input_tokens\":10,\"cache_read_tokens\":5,\"output_tokens\":1,\"model\":\"gpt-6-astra\"}","Antigravity");
  string q="synthetic-quota.jsonl";
  File.AppendAllText(q,"\n{\"input_tokens\":2,\"output_tokens\":5}\n");
  var ag2=Index.Parse(q,ag,"Antigravity","ag",new FileInfo(q).Length,2);
  test("complete EOF then newline",ag2.Sum()==23);
  var omitted=Read(alpha,"omitted",checkpoint("100","50","20","10","120")+checkpoint("110","80","22","12","132","2026-03-01T05:00:00Z").Replace("\"reasoning_output_tokens\":12,",""));
  test("omitted optional reasoning preserves previous month",omitted.Rows.Count==2&&omitted.Rows[0].Total==120);
  var shared=new Index();
  string c1="{\"timestamp\":\"2026-02-01T08:32:04Z\",\"type\":\"assistant\",\"requestId\":\"r1\",\"message\":{\"id\":\"test-message\",\"model\":\"test\",\"usage\":{\"input_tokens\":10,\"output_tokens\":1}}}\n";
  shared.Files["copy"]=Read("","copy",c1,"Claude Code");
  shared.Files["source"]=Read("","source",c1.Replace("tokens\":1}","tokens\":25}"),"Claude Code");
  test("most complete Claude message across sessions",shared.Unique().Sum(s=>s.Sum())==35);
  if(fail>0)throw new Exception("Quota tests failed");
 }
}
