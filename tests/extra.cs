using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
class CopyChecks {
 static string home=Path.Combine(Environment.CurrentDirectory,"profiles-"+Guid.NewGuid().ToString("N"));
 static string iso(int day){return "2026-0"+day+"-11T08:23:00Z";}
 static string meta(string id,int day=1,string shared="group-A",string fork=""){
 return "{\"timestamp\":\""+iso(day)+"\",\"type\":\"session_meta\",\"payload\":{\"id\":\""+id+"\",\"session_id\":\""+shared+"\",\"creator_account_id\":\"account-one\""+(fork!=""?",\"forked_from_id\":\""+fork+"\"":"")+"}}\n";
 }
 static string msg(int day,int input=100,int output=20,string cache="50",string reasoning="10"){
 return "{\"timestamp\":\""+iso(day)+"\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":"+input+",\"output_tokens\":"+output+(cache==""?"":",\"cached_input_tokens\":"+cache)+(reasoning==""?"":",\"reasoning_output_tokens\":"+reasoning)+",\"total_tokens\":"+(input+output)+"}}}}\n";}
 static string claude(string id,string session,int n=10){return "{\"timestamp\":\""+iso(1)+"\",\"type\":\"assistant\",\"sessionId\":\""+session+"\",\"requestId\":\"r-"+id+"\",\"message\":{\"id\":\""+id+"\",\"model\":\"claude-test\",\"usage\":{\"input_tokens\":"+n+",\"output_tokens\":2}}}\n";}
 static Session Parse(string data,string id,string kind="Codex"){
  var file=Path.Combine(home,"fixture.jsonl");File.WriteAllText(file,data);return Index.Parse(file,null,kind,id,new FileInfo(file).Length,1);}
 static Index Group(params Session[] sessions){
  var ix=new Index();int i=0;foreach(var s in sessions){ix.Files[(i++).ToString()]=s;if(s.Account!=null&&!ix.Accounts.Contains(s.Account))ix.Accounts.Add(s.Account);}return ix;}
 static Stats T(Index ix,string time="All time"){return new Stats(ix,time);}
 static void Record(string path,string content){string f=Path.Combine(home,path);Directory.CreateDirectory(Path.GetDirectoryName(f));File.WriteAllText(f,content);}
 static void Test(string label,long got,long expected){if(got!=expected)throw new Exception(label);Console.WriteLine("{0}  {1}   got {2}, expected {3}",got==expected?"PASS":"FAIL",label,got,expected);}
 public static void RunSuite(){
  Directory.CreateDirectory(home);Store.Home=home;Store.Dir=Path.Combine(home,"cache");
  Environment.SetEnvironmentVariable("CODEX_HOME",Path.Combine(home,"custom-codex"));
  Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR",Path.Combine(home,"custom-claude"));
  string p=meta("thread-parent")+msg(1);
  var parent=Parse(p,"parent");
  var twin=Parse(meta("thread-parent")+msg(1)+msg(2,130),"archive-extension");
  var different=Parse(meta("thread-sibling")+msg(1),"sibling");
  var fork=Parse(meta("thread-child",2,"child-session","thread-parent")+p+msg(2,130),"child");
  var same=Parse(meta("thread-new",1,"new","thread-parent")+p+msg(1,150),"same");
  Test("distinct child checkpoint inside copied second",T(Group(parent,same)).All.Total,170);
  var orphan=Parse(meta("thread-child",2,"child-session","thread-parent")+msg(2,130),"unique-child");
  string forkBody=meta("thread-grand",3,"fork-session","thread-parent")+p+msg(2,130)+msg(3,160);
  var bridge=Parse(forkBody,"fork2");
  Test("multiple parent copies, short copy enumerated first",T(Group(parent,twin,bridge)).All.Total,180);
  Test("multiple parent copies, long copy enumerated first",T(Group(twin,parent,bridge)).All.Total,180);
  string sameHour=meta("thread-child",1,"cs","thread-parent").Replace("08:23:00","08:23:20")+p+msg(1,150).Replace("08:23:00","08:23:25");
  var sh=Parse(sameHour,"sh");
  Test("same-hour branch",T(Group(parent,sh)).All.Total,170);
  var serialized=Store.Json().Deserialize<Index>(Store.Json().Serialize(Group(parent,sh)));
  Test("same-hour branch serialized",T(serialized).All.Total,170);

  Test("same id copied, child updated",T(Group(parent,twin)).All.Total,150);
  Test("independent ids share session_id",T(Group(parent,different)).All.Total,240);
  Test("fork with nested parent meta and exactly copied checkpoint",T(Group(parent,fork)).All.Total,150);
  Test("fork without copied checkpoint",T(Group(parent,orphan)).All.Total,270);
  Test("orphan fork with copied parent available only in child",T(Group(fork)).All.Total,150);
  Test("valid all-zero session",T(Group(Parse(meta("zero")+msg(1,0,0,"0","0"),"z"))).All.Total,0);
  Test("valid cache zero",T(Group(Parse(meta("cache")+msg(1,100,0,"0","0"),"z"))).All.Fresh,100);
  Test("quota-only null info preserves previous total",T(Group(Parse(p+"{\"timestamp\":\""+iso(2)+"\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":null}}\n","f"))).All.Total,120);
  Test("explicit final valid zero total (last checkpoint)",T(Group(Parse(p+msg(2,0,0,"0","0"),"z"))).All.Total,0);
  var correction=Group(Parse(p+msg(2,120,25,"60","8"),"correction"));
  Test("decreased reasoning preserves January total",T(correction,"Jan 2026").All.Total,120);
  Test("decreased reasoning preserves February total",T(correction,"Feb 2026").All.Total,25);
  Test("decreased reasoning exact final",T(correction).All.Total,145);
  var omitted=Group(Parse(p+msg(2,120,25,"","12"),"omitted"));
  Test("missing cached field preserves existing evidence",T(omitted).All.Read,50);
  Test("explicit cache zero reclassifies prior reads",T(Group(Parse(p+msg(2,120,25,"0","12"),"explicit"))).All.Read,0);
  var movement=Group(Parse(p+msg(2,140,26,"77","25"),"reason"));
  Test("per-period reasoning remains within output",Math.Max(0,T(movement,"Feb 2026").All.Think-T(movement,"Feb 2026").All.Output),0);
  var a=Parse(claude("a","same-session"),"file-a","Claude Code");
  var b=Parse(claude("a","same-session"),"file-b","Claude Code");
  var c=Parse(claude("a","same-session")+claude("b","same-session"),"file-c","Claude Code");
  Test("Claude identical copied session counted once",T(Group(a,b)).Sessions,1);
  Test("Claude partial copied session counted once",T(Group(a,c)).Sessions,1);
  Test("Claude partial copied session total",T(Group(a,c)).All.Total,24);
  Test("Claude partial copied session measured once",T(Group(a,c)).Measured,1);
  Record(@"custom-codex\sessions\sample.jsonl",p);
  Record(@"custom-codex\archived_sessions\archived.jsonl",meta("archived")+msg(2,180));
  Record(@"custom-claude\projects\fixture\sample.jsonl",claude("custom-claude","custom-session"));
  int parsed;var custom=new Index().Refresh(out parsed);
  Test("CODEX_HOME current and archive plus CLAUDE_CONFIG_DIR",T(custom).All.Total,332);

 }
}
