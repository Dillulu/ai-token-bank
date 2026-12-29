using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

// Offline. No provider apps, provider files, credentials, or desktop required.
class Tests {
    static int passed;
    static void Check(bool ok,string test){if(!ok)throw new Exception(test);passed++;}
    static void Main(){
        Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("en-US");
        Store.Home=Store.Dir=Path.Combine(Path.GetTempPath(),"TokenBank-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Store.Dir);
        string scratch=Store.Dir;
        try{
            var now=DateTime.UtcNow;
            var seconds=(now.Ticks-621355968000000000L)/TimeSpan.TicksPerSecond;
            string json="{\"other\":\"do-not-store\",\"rate_limits\":{\"five_hour\":{\"used_percentage\":25.5,\"resets_at\":"+(seconds+900)+"},\"seven_day\":{\"used_percentage\":100,\"resets_at\":"+(seconds+86400)+"}}}";
            Check(Limits.Build(new Index()).Count==0,"no profile");
            Check(ProviderSync.Claude("{}",false)!=0,"missing quota");
            Check(ProviderSync.Claude(json,false)==0,"status line");
            var c=Limits.Build(new Index()).Single();
            Check(c.Short.Left=="74.5%"&&c.Week.Left=="0%","remaining");
            Check(!File.ReadAllText(Path.Combine(Store.Dir,"claude-limits.json")).Contains("do-not-store"),"privacy");
            Check(ProviderSync.Claude(json.Replace("25.5","101").Replace("100,","-1,"),false)!=0,"invalid percentages");
            Check(new Stats(new Index(),"Today").Providers.Single().NoCounters,"no logs with status line");
            var labels=new[]{"Gemini Models","Five Hour Limit Remaining","Refresh in 3 hours","72%","Weekly Limit Remaining","Reset in 6 days 11 hours","87%","Claude and GPT models","Five Hour Limit Remaining","100%","Weekly Limit Remaining","0%","Other models","Weekly Limit Remaining","42%"};
            var ag=ProviderSync.ParsePanel(labels,now);
            Check(ag.Count==2,"group isolation");
            Check(ag[0].Short.Left=="72%"&&ag[0].Week.Left=="87%","remaining preserved");
            Check(ag[0].Short.Reset==now.AddHours(3).Ticks&&ag[0].Week.Reset==now.AddHours(155).Ticks,"relative reset");
            Check(ag[1].Short.Left=="100%"&&ag[1].Week.Left=="0%","boundaries");
            Check(!ProviderSync.ParsePanel(labels,now.AddHours(-2))[1].Short.Active,"old unknown reset");
            Check(!ProviderSync.ParsePanel(labels,now.AddHours(-4))[0].Short.Active,"stale session");
            Check(ProviderSync.ParsePanel(new[]{"Gemini Models","Weekly Limit Remaining","104%"},now).Count==0,"invalid panel");
            Store.Save("antigravity-limits.json",ag);
            var ix=new Index();
            foreach(string a in new[]{"one","two"}){
                ix.Accounts.Add(a);ix.Files[a]=new Session{Id=a,Kind="Codex",Account=a};
            }
            ix.Files["oc"]=new Session{Id="oc",Kind="OpenCode",Backend="local",Rows={new Hour{Fresh=1,Model="test"}}};
            var face=new Face{Loading=false,Checked=DateTime.Now,S=new Settings{Big=true,Tab=5},A=new Stats(ix,"All time")};
            Check(face.A.Providers.Count==4,"provider count");
            foreach(var rate in face.A.Rates){
                face.SelectSource(rate.Key);
                Check(face.Quota.Key==rate.Key,"selection");
                Check(face.Peers().All(i=>face.A.Rates[i].Provider==rate.Provider),"peer isolation");
                using(var view=face.Render())Check(view.Height>0,"limits render");
            }
            face.SelectSource("Antigravity");
            Check(face.Quota.Provider=="Antigravity"&&face.Peers().Length==2,"initial sync");
            face.SelectSource("OpenCode");Check(face.Quota.LocalOnly,"local provider");
            var list=Store.Json().DeserializeObject("{\"sessions\":[{\"userId\":\"u\",\"email\":\"demo@example.org\",\"isActive\":true,\"selectedWorkspaceAccountId\":\"a\",\"workspaces\":[{\"accountId\":\"a\",\"kind\":\"workspace\"},{\"accountId\":\"b\",\"kind\":\"personal\"}]}]}") as System.Collections.Generic.Dictionary<string,object>;
            var read=Store.Json().DeserializeObject("{\"userId\":\"u\",\"account\":{\"email\":\"demo@example.org\",\"planType\":\"team\"}}") as System.Collections.Generic.Dictionary<string,object>;
            var users=Identity.Match(list,read);
            Check(users.Count==2&&users[0].Current&&!users[1].Current&&users[1].Plan==null,"workspace separation");
            Check(Identity.Pair("a","u")!=Identity.Pair("a","v"),"different users on one workspace");
            var report=Store.Json().DeserializeObject("{\"accountId\":\"b\",\"rateLimits\":{\"primary\":{\"usedPercent\":32,\"windowDurationMins\":300,\"resetsAt\":"+(seconds+640)+"}}}") as System.Collections.Generic.Dictionary<string,object>;
            Check(!Identity.ApplyReport(users[0],report,list),"wrong workspace");
            report["accountId"]="a";
            Check(Identity.ApplyReport(users[0],report,list)&&users[0].Report.Short.Left=="68%","verified account");
            read["userId"]="mismatch";
            Check(!Identity.Match(list,read).Any(x=>x.Current),"mismatched login");
            ix.Files["one"].Rate=new Limits{Short=c.Short,Week=c.Week};
            ix.Files["two"].Rate=new Limits{Short=c.Short,Week=c.Week};
            Check(Limits.Build(ix).Where(x=>x.Provider=="Codex").All(x=>x.Ambiguous&&x.Latest==0),"shared reports hidden");
            Identity.Current=users[0].Key;Identity.Known[Identity.Current]=users[0];
            face.A=new Stats(ix,"All time");face.SelectSource(null);
            Check(face.Quota.Current&&face.Quota.Direct&&face.A.Accounts.First().Account.Current,"current first");
            face.SelectSource("Codex 1");
            Check(!face.Quota.Current&&face.A.Rates.Count(r=>r.Current)==1,"browsing leaves current unchanged");
            Check(!Store.Json().Serialize(ix).Contains("demo@"),"no email in index");
            face.S.HideEmails=true;
            int renders=0;
            foreach(var scale in new[]{1f,1.25f,1.5f,2f}){
                face.Scale=scale;
                foreach(var sample in new[]{ix,new Index()}){
                    if(sample.Files.Count==0){
                        Identity.Known.Clear();Identity.Current=null;
                        Store.Dir=Path.Combine(Store.Home,"empty");
                    }
                    face.A=new Stats(sample,"All time");
                    for(int tab=-1;tab<6;tab++){
                        face.S.Tab=Math.Max(0,tab);face.S.Big=tab>=0;
                        foreach(bool solid in new[]{false,true}){
                            face.S.Solid=solid;
                            using(var bmp=face.Render()){
                                Check(bmp.Height==Math.Ceiling(((tab<0?Face.Small:Face.Large)+20)*scale),"DPI");renders++;
                            }
                        }
                    }
                    Store.Dir=Store.Home;Identity.Current=users[0].Key;Identity.Known[Identity.Current]=users[0];
                }
            }
            Console.WriteLine("PASS {0} DPI renders",renders);
            face.Lens.Dispose();
            Parallel.For(0,16,i=>Store.Save("claude-limits.json",new[]{c}));
            Check(Limits.LoadExternal("claude-limits.json").Count==1&&Directory.GetFiles(Store.Dir,"*.new").Length==0,"concurrent save");
            File.WriteAllText(Path.Combine(Store.Dir,"antigravity-limits.json"),"null");
            Check(Limits.LoadExternal("antigravity-limits.json").Count==0,"null cache");
            Console.WriteLine("PASS {0} offline checks",passed);
            FaceChecks.RunSuite();
            IntegrationChecks.RunSuite();
        }finally{
            try{
                if(Path.GetDirectoryName(scratch)==Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)&&Store.SafePath(scratch))
                    Directory.Delete(scratch,true);
            }catch(IOException){Console.Error.WriteLine("Test directory busy");}
        }
    }
}
