using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using D=System.Collections.Generic.Dictionary<string,object>;

public class Profile {
    public string Key,User,Label,Plan,Space;
    public bool Current;
    public Limits Report;
}
// Owned by the widget UI thread. A burst of usage brings one scheduled
// account read forward without turning every file write into a provider call.
sealed class QuotaRefresh {
    internal DateTime Due {get;private set;}
    internal DateTime LastAttempt {get;private set;}
    internal bool Reading {get;private set;}
    internal int Misses;
    bool pending;
    internal void Start(DateTime now){
        LastAttempt=now;
        Reading=true;
        pending=false;
    }
    internal void Finish(DateTime now,Limits report){
        Reading=false;
        Due=now.AddSeconds(Identity.NextCheck(report,ref Misses));
        if(pending)Activity(now);
        pending=false;
    }
    internal bool Activity(DateTime now){
        if(Reading){pending=true;return false;}
        if(Misses>0)return false;
        // Allow a short settling period after an idle gap. A single final
        // checkpoint must still be picked up even if no further writes arrive.
        var target=LastAttempt.AddSeconds(30);
        if(target<now.AddSeconds(2))target=now.AddSeconds(2);
        if(target>=Due)return false;
        Due=target;
        return true;
    }
    internal static bool UsageChanged(Index before,Index after){
        if(ReferenceEquals(before,after))return false;
        foreach(var item in after.Files){
            Session old;
            var s=item.Value;
            if(s==null||s.Kind!="Codex")continue;
            before.Files.TryGetValue(item.Key,out old);
            if(ReferenceEquals(old,s))continue;
            long tokens=s.Last==null?0:s.Last.Total;
            long previous=old==null||old.Last==null?0:old.Last.Total;
            if(tokens!=previous||s.Rate!=null&&s.Rate.Latest>(old==null||old.Rate==null?0:old.Rate.Latest))return true;
        }
        return false;
    }
}
static class Identity {
    public static Dictionary<string,Profile> Known=new Dictionary<string,Profile>();
    public static string Current=null;
    public static long Stamp=0;
    public static string Home{get{return Index.Config("CODEX_HOME",".codex");}}
    public static long Changed(){
        try{return File.GetLastWriteTimeUtc(Path.Combine(Home,"auth.json")).Ticks;}catch{return 0;}
    }
    public static string Plan(string value){
        switch(value){
            case "plus":return "Plus";case "pro":return "Pro";case "go":return "Go";case "free":return "Free";
            case "prolite":return "Pro Lite";case "promax":return "Pro Max";
            case "team":return "Team";case "business":return "Business";case "enterprise":return "Enterprise";
            case "edu":return "Edu";case "edu_plus":return "Edu Plus";case "edu_pro":return "Edu Pro";
            case "self_serve_business_prolite":case "self_serve_business_usage_based":return "Business";
            default:return null;
        }
    }
    public static string Pair(string space,string user){
        if(String.IsNullOrWhiteSpace(space))return null;
        return String.IsNullOrWhiteSpace(user)?Store.Hash(space):Store.Hash(space+"|"+user);
    }
    static string Field(D d,string k){
        object x;return d!=null&&d.TryGetValue(k,out x)?x as string:null;
    }
    static bool Yes(D d,string key){object v;return d.TryGetValue(key,out v)&&true.Equals(v);}
    static D Obj(D d,string key){object o;return d!=null&&d.TryGetValue(key,out o)?o as D:null;}
    static IEnumerable<D> Rows(D d,string key){
        object v;
        if(d!=null&&d.TryGetValue(key,out v)&&v is object[])foreach(var item in (object[])v)if(item is D)yield return (D)item;
    }
    static string ValidEmail(string email){
        if(String.IsNullOrEmpty(email)||email.Length>254||!email.All(c=>Char.IsLetterOrDigit(c)||"@._+-".Contains(c)))return null;
        int n=email.IndexOf('@');
        return n>0&&email.LastIndexOf('@')==n&&email.IndexOf('.',n)>n+1?email:null;
    }
    public static List<Profile> Match(D list,D read){
        var result=new List<Profile>();
        foreach(var session in Rows(list,"sessions")){
            string user=Field(session,"userId");
            if(String.IsNullOrEmpty(user))continue;
            bool active=Yes(session,"isActive")&&user==Field(read,"userId");
            var account=active?Obj(read,"account"):null;
            var email=ValidEmail(Field(session,"email"));
            if(email==null&&active)email=ValidEmail(Field(account,"email"));
            var space=Field(session,"selectedWorkspaceAccountId");
            foreach(var row in Rows(session,"workspaces")){
                string id=Field(row,"accountId");
                if(String.IsNullOrEmpty(id)||Yes(row,"isDeactivated"))continue;
                bool selected=active&&space==id&&account!=null&&(Field(account,"email")==null||String.Equals(email,Field(account,"email"),StringComparison.OrdinalIgnoreCase));
                string plan=selected?Plan(Field(account,"planType")):null;
                string kind=Field(row,"kind");
                result.Add(new Profile{Key=Pair(id,user),User=Store.Hash(user),Label=email,Current=selected,Plan=plan,
                    Space=kind=="workspace"?"Workspace":kind=="personal"?"Personal":null});
            }
        }
        if(result.Count(r=>r.Current)>1)foreach(var r in result)r.Current=false;
        return result;
    }
    public static bool ApplyReport(Profile profile,D response,D list){
        if(profile==null||!profile.Current||response==null)return false;
        var session=Rows(list,"sessions").FirstOrDefault(s=>Yes(s,"isActive"));
        string id=Field(session,"selectedWorkspaceAccountId");
        if(id==null||profile.Key!=Pair(id,Field(session,"userId")))return false;
        string account=Field(response,"accountId");
        if(account!=null&&account!=id)return false;
        var bucket=Obj(Obj(response,"rateLimitsByLimitId"),"codex")??Obj(response,"rateLimits");
        if(bucket==null||(Field(bucket,"limitId")??"codex")!="codex")return false;
        var limits=new Limits();
        foreach(string section in new[]{"primary","secondary"}){
            var m=Obj(bucket,section);
            if(m==null||!m.ContainsKey("usedPercent")||!m.ContainsKey("windowDurationMins")||!m.ContainsKey("resetsAt"))continue;
            limits.Add(Meter.From(new D{{"used_percent",m["usedPercent"]},{"window_minutes",m["windowDurationMins"]},{"resets_at",m["resetsAt"]}},DateTime.UtcNow.Ticks));
        }
        if(limits.Latest==0)return false;
        profile.Report=limits;
        profile.Plan=Plan(Field(bucket,"planType"))??profile.Plan;
        return true;
    }
    const string FileName="identity.dpapi";
    public static Dictionary<string,Profile> Saved(){
        try{
            var bytes=Convert.FromBase64String(Store.Load<List<string>>(FileName).Single());
            var json=Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser));
            var data=Store.Json().Deserialize<Dictionary<string,Profile>>(json);
            foreach(var p in data.Values)p.Current=false;
            return data;
        }catch{return new Dictionary<string,Profile>();}
    }
    public static void Remember(Dictionary<string,Profile> data){
        var bytes=Encoding.UTF8.GetBytes(Store.Json().Serialize(data));
        Store.Save(FileName,new[]{Convert.ToBase64String(ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser))});
    }
    static string Installed(){
        string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps")+@"\OpenAI.Codex_";
        foreach(var proc in Process.GetProcessesByName("codex"))using(proc){
            try{
                string path=proc.MainModule.FileName;
                if(path.StartsWith(root,StringComparison.OrdinalIgnoreCase)&&path.EndsWith(@"__2p2nqsd0c76g0\app\resources\codex.exe",StringComparison.OrdinalIgnoreCase))return path;
            }catch{}
        }
        return null;
    }
    static D Request(Process child,int id,string method,object args){
        var j=Store.Json();
        child.StandardInput.WriteLine(j.Serialize(new{id=id,method=method,@params=args}));
        while(true){
            string line=child.StandardOutput.ReadLine();
            if(line==null||line.Length>1024*1024)throw new IOException();
            if(!line.TrimStart().StartsWith("{",StringComparison.Ordinal))continue;
            D reply;
            try{reply=j.DeserializeObject(line) as D;}
            catch(ArgumentException){continue;}catch(InvalidOperationException){continue;}
            object key;
            if(reply!=null&&reply.TryGetValue("id",out key)&&id.Equals(key))return Obj(reply,"result");
        }
    }
    internal static bool Live(Meter m){return m!=null&&m.Active;}
    internal static void RetainVerified(Profile p,Profile old){
        if(p==null||old==null||String.IsNullOrEmpty(p.Key)||p.Key!=old.Key||p.User!=old.User)return;
        if(p.Label==null)p.Label=old.Label;
        if(p.Space==null)p.Space=old.Space;
        if(old.Report==null||(p.Plan!=null&&p.Plan!=old.Plan))return;
        var r=p.Report??new Limits();
        if(!Live(r.Short)&&Live(old.Report.Short))r.Short=old.Report.Short;
        if(!Live(r.Week)&&Live(old.Report.Week))r.Week=old.Report.Week;
        if(Live(r.Short)||Live(r.Week)){
            p.Report=r;
            if(p.Plan==null)p.Plan=old.Plan;
        }
    }
    // A temporary empty or one-window response is common while Codex starts.
    // Back off when the provider stays unavailable. Respect an approaching reset.
    internal static int NextCheck(Limits report,ref int misses){
        bool shortOk=report!=null&&Live(report.Short),weekOk=report!=null&&Live(report.Week);
        int seconds;
        if(shortOk&&weekOk){misses=0;seconds=300;}
        else{
            misses=Math.Min(misses+1,5);
            seconds=misses==1?5:misses==2?15:misses==3?30:misses==4?60:120;
            if(shortOk||weekOk)seconds=Math.Max(15,seconds);
        }
        if(report!=null)foreach(var m in new[]{report.Short,report.Week})
            if(Live(m)&&m.Reset>0)seconds=Math.Min(seconds,Math.Max(5,(int)TimeSpan.FromTicks(m.Reset-DateTime.UtcNow.Ticks).TotalSeconds+2));
        return seconds;
    }
    public static List<Profile> Read(){
        string path=Installed();if(path==null)return null;
        var psi=new ProcessStartInfo(path,"app-server --listen stdio://"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
            StandardOutputEncoding=Encoding.UTF8,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(path)};
        using(var p=Process.Start(psi)){
            p.BeginErrorReadLine();
            Task<List<Profile>> job=null;
            try{
                List<Profile> partial=null;
                job=Task.Factory.StartNew(delegate{
                    if(Request(p,1,"initialize",new{clientInfo=new{name="token_bank",version="1.0"},capabilities=new{experimentalApi=true,requestAttestation=false}})==null)return null;
                    p.StandardInput.WriteLine("{\"method\":\"initialized\",\"params\":{}}");
                    var list=Request(p,2,"accountSession/list",new{refreshWorkspaceMetadata=false});
                    var read=Request(p,3,"account/read",new{refreshToken=false});
                    if(list==null)return null;
                    var profiles=Match(list,read);
                    var snapshot=profiles.Select(x=>new Profile{Key=x.Key,User=x.User,Label=x.Label,Plan=x.Plan,Space=x.Space,Current=x.Current}).ToList();
                    System.Threading.Interlocked.Exchange(ref partial,snapshot);
                    var current=profiles.FirstOrDefault(x=>x.Current);
                    if(current!=null){
                        try{ApplyReport(current,Request(p,4,"account/rateLimits/read",new{excludeResetCreditDetails=true}),list);}catch{}
                    }
                    return profiles;
                });
                if(job.Wait(9500))return job.Result;
                return System.Threading.Volatile.Read(ref partial);
            }finally{
                try{p.StandardInput.Close();}catch{}
                try{if(!p.WaitForExit(1200)){p.Kill();p.WaitForExit(1000);}}catch{}
                if(job!=null){
                    try{if(!job.Wait(250))job.ContinueWith(t=>{t.Exception.Handle(e=>true);},TaskContinuationOptions.OnlyOnFaulted);}
                    catch(AggregateException){}
                }
            }
        }
    }
}
