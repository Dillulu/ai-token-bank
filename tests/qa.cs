using System;
using System.IO;
using System.Linq;
class ParserChecks {
 static string msg="{\"timestamp\":\"2026-01-10T04:00:00Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":100,\"cached_input_tokens\":50,\"output_tokens\":15,\"reasoning_output_tokens\":13,\"total_tokens\":115}}}}\n";
 static string only="{\"created_at\":\"2026-01-10T04:00:00Z\",\"input_tokens\":100,\"cache_read_tokens\":50,\"output_tokens\":15,\"model\":\"test\"}\n";
 static string claude="{\"timestamp\":\"2026-01-10T04:00:00Z\",\"type\":\"assistant\",\"requestId\":\"r1\",\"message\":{\"id\":\"m1\",\"model\":\"test\",\"usage\":{\"input_tokens\":11,\"output_tokens\":12}}}\n";
 static Session Parse(string body,string kind="Codex",Session old=null){
  File.WriteAllText("fixture.jsonl",body);return Index.Parse("fixture.jsonl",old,kind,"sample",new FileInfo("fixture.jsonl").Length,0);
 }
 static void Trial(string label,long observed,long expected){if(observed!=expected)throw new Exception(label);Console.WriteLine("{0} {1} got {2}, expected {3}",observed==expected?"PASS":"FAIL",label,observed,expected);}
 public static void RunSuite(){
  Store.Home=Path.Combine(Environment.CurrentDirectory,"fake");
  Store.Dir=Path.Combine(Environment.CurrentDirectory,"qa-data");
  Trial("repeat checkpoints", Parse(msg+msg).Sum(),115);
  Trial("empty", Parse("").Sum(),0);
  Trial("partial append",Parse(msg+msg,"Codex",Parse(msg+msg.Substring(0,18))).Sum(),115);
  Trial("malformed JSON", Parse(msg+"{broken\n").Sum(),115);
  Trial("malformed numeric", Parse(msg+msg.Replace("100","\"bad\"")).Sum(),115);
  Trial("invalid negative", Parse(msg+msg.Replace("100","-1")).Sum(),115);
  Trial("valid last record without LF", Parse(msg.TrimEnd()).Sum(),115);
  Trial("keys beyond 1 KiB", Parse("{\"large\":\""+new string('a',1200)+"\","+msg.Substring(1)).Sum(),115);
  Trial("null usage", Parse(msg+msg.Replace("100","null")).Sum(),115);
  Trial("Antigravity identical steps", Parse(only+only,"Antigravity").Sum(),330);
  Trial("Claude repeated same id", Parse(claude+claude,"Claude Code").Sum(),23);
  Trial("Claude late missing requestId", Parse(claude+claude.Replace("\"requestId\":\"r1\",",""),"Claude Code").Sum(),23);
  Trial("Claude partial duplicate", Parse(claude+claude.Replace("12","0"),"Claude Code").Sum(),23);
  var cache=new Index();
  for(int i=0;i<1200;i++){cache.Files[i.ToString()]=new Session{Kind="Codex",Id=i.ToString()};}
  Store.Save("index.json",cache);Trial("1200 session cache reload",Store.Load<Index>("index.json").Files.Count,1200);
  var tmp=Parse(only.Replace("test","sk-"+new string('x',22)+""),"Antigravity");Trial("model secret hidden",Store.Json().Serialize(tmp).Contains("sk-")?0:1,1);
  var overflow=new Index();overflow.Files.Add("a",Parse(only.Replace("100","9223372036854775600"),"Antigravity"));overflow.Files.Add("b",Parse(only.Replace("100","9223372036854775600"),"Antigravity"));overflow.Files["b"].Id="b";
  Trial("oversized counters rejected",new Stats(overflow,"All time").All.Total,0);
  Trial("oversized counters diagnosed",overflow.Files.Values.Sum(x=>x.Bad),2);
  var monotonic=new Index();var correct=Parse(msg+msg.Replace("2026-01-10","2026-02-12").Replace("100","110").Replace("50","80").Replace("115","125"));monotonic.Files.Add("a",correct);
  Trial("cache reattribution preserves old month", new Stats(monotonic,"Jan 2026").All.Total,115);
  var f=Path.Combine(Store.Home,@".codex\sessions");Directory.CreateDirectory(f);
  var path=Path.Combine(f,"foo.jsonl");File.WriteAllText(path,msg);int changed;
  var ix=new Index().Refresh(out changed);Trial("fresh parse",changed,1);
  for(int i=0;i<20;i++){ix=ix.Refresh(out changed);if(changed!=0)throw new Exception("unchanged reprocessed");}
  using(var guard=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.None)){guard.WriteByte(123);guard.Flush();ix=ix.Refresh(out changed);Trial("locked file retention",ix.Files.Values.Sum(s=>s.Sum()),115);}
 }
}
