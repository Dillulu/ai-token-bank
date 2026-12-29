using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Security.Cryptography;
class FuzzChecks {
 static string codex="{\"timestamp\":\"2026-02-01T08:32:04Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":IN,\"cached_input_tokens\":CACHE,\"output_tokens\":OUT,\"reasoning_output_tokens\":REAS,\"total_tokens\":TOTAL}}}}\r\n";
 static string ag="{\"created_at\":\"2026-02-01T10:00:30Z\",\"input_tokens\":IN,\"cache_read_tokens\":CACHE,\"output_tokens\":OUT,\"model\":\"model-1\"}\n";
 static string cc="{\"timestamp\":\"2026-02-01T08:32:04Z\",\"type\":\"assistant\",\"requestId\":\"r1\",\"message\":{\"id\":\"ID\",\"model\":\"model-1\",\"usage\":{\"input_tokens\":IN,\"output_tokens\":OUT,\"cache_read_input_tokens\":CACHE}}}\n";
 static void Run(int seed,string kind){
     Store.Home=Path.Combine(Environment.CurrentDirectory,"fake");
     Store.Dir=Path.Combine(Environment.CurrentDirectory,"qa-data");
     var r=new Random(seed);
     string file="fuzz.jsonl";
     int input=0,cache=0,output=0;
     Session current=null;
     File.WriteAllText(file,"");
     for(int i=0;i<100;i++){
         int a=r.Next(1000),b=r.Next(200),c=r.Next(100);
         input+=a;cache+=b;output+=c;
         string add;
         if(kind=="Codex")add=codex.Replace("IN",(input+cache).ToString()).Replace("CACHE",cache.ToString()).Replace("OUT",output.ToString()).Replace("REAS",(output/2).ToString()).Replace("TOTAL",(input+cache+output).ToString());
         else add=(kind=="Claude Code"?cc:ag).Replace("ID",i.ToString()).Replace("IN",a.ToString()).Replace("CACHE",b.ToString()).Replace("OUT",c.ToString());
         int cut=r.Next(add.Length);
         string poison=i%23==0?"{\"type\":\"response_item\",\"payload\":{\"text\":\""+new string('x',65515)+"\",\"note\":\"No real data here\"}}\n":"";
         File.AppendAllText(file,poison+add.Substring(0,cut));
         current=Index.Parse(file,current,kind,"x",new FileInfo(file).Length,0);
         if(current.Sum()!=input+cache+output-(cut>=add.TrimEnd().Length?0:a+b+c))throw new Exception("partial mismatch "+kind+" "+i+" "+cut+" "+current.Sum());
         File.AppendAllText(file,add.Substring(cut));
         current=Index.Parse(file,current,kind,"x",new FileInfo(file).Length,0);
         if(current.Sum()!=input+cache+output)throw new Exception("complete mismatch");
         if(i%24==0)current=Store.Json().Deserialize<Session>(Store.Json().Serialize(current));
     }
     Console.WriteLine(kind+" "+seed+" PASS "+current.Sum());
 }
 public static void RunSuite(){foreach(var kind in new[]{"Codex","Antigravity","Claude Code"})foreach(int seed in new[]{1,11,1881})Run(seed,kind);}
}
