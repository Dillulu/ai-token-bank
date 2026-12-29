using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Globalization;
using System.Web.Script.Serialization;
using D = System.Collections.Generic.Dictionary<string,object>;

public class Count {
    public long Fresh, Read, Output, Think;
    public long Total {get {return Fresh+Read+Output;}}
    public void Add(Count x){Fresh+=x.Fresh; Read+=x.Read; Output+=x.Output; Think+=x.Think;}
    public Count Minus(Count x){return new Count{Fresh=Fresh-x.Fresh, Read=Read-x.Read, Output=Output-x.Output, Think=Think-x.Think};}
}
public class Hour : Count {
    public string Model; public long At;
}
public class Session {
    public Limits Rate;
    public string Parent,Backend,User,Plan;
    public long PlanTime;
    public bool HasMeta, Nested;
    public List<long> Checkpoints=new List<long>(),Inherited=new List<long>();
    public int InheritedRows;
    public List<int> PrefixEnds=new List<int>();
    public bool ParsedAgent;
    public static long Signature(long t,Count v){
        unchecked{long code=t;foreach(long n in new[]{v.Fresh,v.Read,v.Output,v.Think})code=(code*1099511628211L)^n;return code;}
    }
    public bool Unsealed;
    public string Kind, Id, Account, Model, Tail, Head;
    public long Size, Stamp, Offset, Start, End;
    public int Bad;
    public Count Last=new Count();
    public List<Hour> Rows=new List<Hour>();
    public Dictionary<string,Hour> Claude=new Dictionary<string,Hour>();
    // Parsing an append may correct earlier rows. Keep the displayed snapshot
    // immutable without serializing a whole session on each new log line.
    internal Session ForAppend(){
        var copy=(Session)MemberwiseClone();
        copy.Checkpoints=new List<long>(Checkpoints);
        copy.Inherited=new List<long>(Inherited);
        copy.PrefixEnds=new List<int>(PrefixEnds);
        copy.Rows=Rows.ConvertAll(r=>new Hour{At=r.At,Model=r.Model,Fresh=r.Fresh,Read=r.Read,Output=r.Output,Think=r.Think});
        copy.Claude=new Dictionary<string,Hour>(Claude);
        if(Rate!=null)copy.Rate=new Limits{Short=Rate.Short,Week=Rate.Week};
        return copy;
    }
    public void Note(long at){
        if(at>0 && (Start==0||at<Start))Start=at;
        End=Math.Max(End,at);
    }
    public void Record(long t, Count v, string model){
        Note(t);
        if(v.Total==0 && v.Think==0)return;
        var r=Rows.LastOrDefault();
        if(r==null||r.Model!=model||r.At/TimeSpan.TicksPerHour!=t/TimeSpan.TicksPerHour){
            r=new Hour{At=t,Model=model};Rows.Add(r);
        }
        r.Add(v);
    }
    public long Sum(){return Kind=="Claude Code" ? Claude.Values.Sum(r=>r.Total)+Rows.Sum(r=>r.Total) : Rows.Sum(r=>r.Total);}
}
public static class Store {
    public static string Home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AI-Token-Bank");
    public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=64000000,RecursionLimit=90};}
    // Reject links anywhere along the path, including a junction above an
    // otherwise normal-looking root. A missing leaf is safe to create.
    public static bool SafePath(string path){
        try{
            string full=Path.GetFullPath(path),root=Path.GetPathRoot(full);
            if(root.StartsWith(@"\\",StringComparison.Ordinal))return false;
            string here=root;
            foreach(string part in full.Substring(root.Length).Split(Path.DirectorySeparatorChar)){
                if(part.Length==0)continue;
                here=Path.Combine(here,part);
                if((File.GetAttributes(here)&FileAttributes.ReparsePoint)!=0)return false;
            }
            return true;
        }catch(FileNotFoundException){return true;}
        catch(DirectoryNotFoundException){return true;}
        catch{return false;}
    }
    static string Destination(string file){
        if(String.IsNullOrEmpty(file)||file!=Path.GetFileName(file)||file=="."||file=="..")
            throw new IOException("Invalid cache name");
        string dest=Path.GetFullPath(Path.Combine(Dir,file));
        if(!SafePath(dest))throw new IOException("Unsafe cache path");
        return dest;
    }
    static System.Threading.Mutex LockFile(string path){
        var gate=new System.Threading.Mutex(false,@"Local\AI.Token.Bank.Save."+Hash(path.ToUpperInvariant()));
        try{
            try{if(!gate.WaitOne(3000))throw new IOException("Cache busy");}
            catch(System.Threading.AbandonedMutexException){}
            return gate;
        }catch{gate.Dispose();throw;}
    }
    public static T Load<T>(string file) where T:new(){
        try{
            string dest=Destination(file),json;
            // Only file IO holds the cross-process lock. Parsing and
            // serializing the snapshot cannot block other readers.
            using(var gate=LockFile(dest)){
                try{
                    using(var stream=new FileStream(dest,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                    using(var reader=new StreamReader(stream))json=reader.ReadToEnd();
                }finally{gate.ReleaseMutex();}
            }
            var value=Json().Deserialize<T>(json);
            return Object.ReferenceEquals(value,null)?new T():value;
        }catch{return new T();}
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern bool MoveFileEx(string from,string to,int flags);
    public static void Save(string file,object obj){
        string dest=Destination(file),json=Json().Serialize(obj);
        Directory.CreateDirectory(Dir);
        using(var gate=LockFile(dest)){
            try{WriteSnapshot(dest,json);}finally{gate.ReleaseMutex();}
        }
    }
    static void WriteSnapshot(string dest,string json){
        string pending=dest+"."+Guid.NewGuid().ToString("N")+".new";
        if(!SafePath(dest))throw new IOException("Unsafe cache path");
        bool owned=false;
        try{
            using(var stream=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                owned=true;
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))writer.Write(json);
            }
            for(int attempt=0;;attempt++){
                if(MoveFileEx(pending,dest,9))return;
                int error=System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                if((error!=5&&error!=32&&error!=33)||attempt>=6)throw new System.ComponentModel.Win32Exception(error);
                System.Threading.Thread.Sleep(4<<attempt);
            }
        }finally{if(owned&&File.Exists(pending)&&SafePath(pending))File.Delete(pending);}
    }
    public static void Error(Exception e){
        try{string p=Destination("errors.log"); Directory.CreateDirectory(Dir);
            if(File.Exists(p)&&new FileInfo(p).Length>200000)File.WriteAllText(p,"");
            File.AppendAllText(p,DateTime.Now.ToString("s")+" "+e.GetType().Name+" "+e.TargetSite+Environment.NewLine);
        }catch{}
    }
    public static string Hash(string s){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-","").Substring(0,24);}
}
public class Index {
    public Dictionary<string,Session> Files=new Dictionary<string,Session>();
    public List<string> Accounts=new List<string>();
    public int Errors, T3Candidates;
    public string Zone=TimeZoneInfo.Local.Id;
    public int ParserRevision;
    public int Version=6; public string OpenTag;
    public static string Cache="index-v6.json";
    static string[] roots={@".codex\sessions",@".codex\archived_sessions",@".gemini\antigravity\brain",@".gemini\antigravity\conversations_archive",@".gemini\antigravity-ide\brain",@".gemini\antigravity-ide\conversations_archive",@".claude\projects",@".t3"};
    public static string Config(string name,string fallback){
        string v=Environment.GetEnvironmentVariable(name);
        if(!String.IsNullOrWhiteSpace(v)&&v.Length>=3&&v[1]==':'&&(v[2]=='\\'||v[2]=='/'))
            try{return Path.GetFullPath(v);}catch{}
        return Path.Combine(Store.Home,fallback);
    }
    public static IEnumerable<string> Roots(){
        yield return Path.Combine(Config("CODEX_HOME",".codex"),"sessions");
        yield return Path.Combine(Config("CODEX_HOME",".codex"),"archived_sessions");
        for(int i=2;i<=5;i++)yield return Path.Combine(Store.Home,roots[i]);
        yield return Path.Combine(Config("CLAUDE_CONFIG_DIR",".claude"),"projects");
        yield return Path.Combine(Store.Home,roots[7]);
    }
    public IEnumerable<Session> Unique(){
        var used=new HashSet<string>();
        var best=Files.Values.Where(s=>s.Kind=="Claude Code").SelectMany(s=>s.Claude).GroupBy(k=>k.Key).ToDictionary(g=>g.Key,g=>g.Max(k=>k.Value.Total));
        foreach(var group in Files.Values.GroupBy(f=>f.Kind+":"+f.Id)){
            var s=group.OrderByDescending(x=>x.Sum()).ThenByDescending(x=>x.End).First();
            if(s.Kind=="Claude Code"){
                var c=new Session{Id=s.Id,Kind=s.Kind,Start=s.Start,End=s.End,Bad=group.Sum(x=>x.Bad)};
                foreach(var r in group.SelectMany(x=>x.Claude))if(r.Value.Total==best[r.Key]&&used.Add(r.Key))c.Record(r.Value.At,r.Value,r.Value.Model);
                yield return c;
            }else if(s.Kind=="Codex"&&s.Inherited.Count>0&&s.InheritedRows>0){
                var parent=Files.Values.Where(f=>f.Kind=="Codex"&&f.Id==s.Parent&&f.Id!=s.Id).OrderByDescending(f=>f.Sum()).ThenByDescending(f=>f.End).FirstOrDefault();
                int skip=0;
                if(parent!=null&&s.PrefixEnds.Count==s.Inherited.Count){
                    var known=new HashSet<long>(parent.Checkpoints);
                    for(int j=0;j<s.Inherited.Count&&known.Contains(s.Inherited[j]);j++)skip=s.PrefixEnds[j];
                }
                if(skip>0){
                    yield return new Session{Kind=s.Kind,Id=s.Id,Account=s.Account,Model=s.Model,Start=s.Start,End=s.End,Rate=s.Rate,
                        Rows=s.Rows.Skip(skip).ToList(),Last=s.Last,Bad=s.Bad};
                }else yield return s;
            }else yield return s;
        }
    }
    static string[] Children(string dir,bool dirs,Action failed){
        try{return dirs?Directory.GetDirectories(dir):Directory.GetFiles(dir,"*.jsonl");}
        catch(UnauthorizedAccessException){failed();}
        catch(IOException){failed();}
        return new string[0];
    }
    // Parent directory has already been checked. Inspect each child
    // separately so an unreadable sibling cannot abort the whole root.
    static bool Ordinary(string path,Action failed){
        try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}
        catch(FileNotFoundException){}
        catch(DirectoryNotFoundException){}
        catch(UnauthorizedAccessException){failed();}
        catch(IOException){failed();}
        return false;
    }
    static IEnumerable<string> FindFiles(string dir,int i,Action failed){
        if(!Store.SafePath(dir)){failed();yield break;}
        if(!Directory.Exists(dir))yield break;
        var queue=new Stack<string>();
        queue.Push(dir);
        if(i<2||i>=6){
            while(queue.Count>0){
                var folder=queue.Pop();
                foreach(var f in Children(folder,false,failed))if(Ordinary(f,failed))yield return f;
                foreach(var d in Children(folder,true,failed).Reverse())if(Ordinary(d,failed))queue.Push(d);
            }
            yield break;
        }
        if(i%2!=0){
            queue.Clear();
            foreach(var copy in Children(dir,true,failed)){
                var brain=Path.Combine(copy,"brain");
                if(Ordinary(copy,failed)&&Ordinary(brain,failed))queue.Push(brain);
            }
        }
        foreach(var brain in queue)foreach(var d in Children(brain,true,failed)){
            string system=Path.Combine(d,".system_generated");
            string logs=Path.Combine(system,"logs");
            string file=Path.Combine(logs,"transcript.jsonl");
            if(Ordinary(d,failed)&&Ordinary(system,failed)&&Ordinary(logs,failed)&&Ordinary(file,failed))yield return file;
        }
    }
    // Only existing log writes use this path. A new file, rename, deletion,
    // watcher error or periodic reconciliation still runs full discovery.
    public Index RefreshWrites(string[] paths,out int parsed){
        parsed=0;
        if(paths==null||paths.Length>32||ParserRevision!=2||Zone!=TimeZoneInfo.Local.Id||Errors!=0)
            return Refresh(out parsed);
        Index next=null;
        try{
            foreach(string path in paths){
                Session old;
                string key=Store.Hash(path.ToUpperInvariant());
                if(!Files.TryGetValue(key,out old)||!Store.SafePath(path))return Refresh(out parsed);
                var f=new FileInfo(path);
                long size=f.Length,stamp=f.LastWriteTimeUtc.Ticks;
                if(size==old.Size&&stamp==old.Stamp)continue;
                if(next==null)next=new Index{Files=new Dictionary<string,Session>(Files),Accounts=new List<string>(Accounts),
                    OpenTag=OpenTag,ParserRevision=ParserRevision,T3Candidates=T3Candidates};
                string id=old.Kind=="Antigravity"?Store.Hash(f.Directory.Parent.Parent.Name):key;
                var updated=Parse(path,old,old.Kind,id,size,stamp);
                if(updated.Account!=null&&!next.Accounts.Contains(updated.Account))next.Accounts.Add(updated.Account);
                next.Files[key]=updated;parsed++;
            }
        }catch{return Refresh(out parsed);}
        if(next==null)return this;
        try{Store.Save(Cache,next);}catch(Exception e){Store.Error(e);next.Errors++;}
        return next;
    }
    public Index Refresh(out int parsed){
        var next=new Index{Accounts=new List<string>(Accounts),ParserRevision=2}; parsed=0;
        int i=-1; bool incomplete=false;
        foreach(var root in Roots()){
            i++;
            try{
                foreach(var f in FindFiles(root,i,delegate{incomplete=true;next.Errors++;})){
                    if(i==7){next.T3Candidates++;continue;} // Never infer usage from mirrored events.
                    string key=Store.Hash(f.ToUpperInvariant());Session old; Files.TryGetValue(key,out old);
                    try{
                        var fi=new FileInfo(f);long n=fi.Length,m=fi.LastWriteTimeUtc.Ticks;
                        if(Zone!=next.Zone||ParserRevision!=next.ParserRevision)old=null;
                        if(old!=null&&old.Size==n&&old.Stamp==m){next.Files[key]=old;continue;}
                        string kind=i<2?"Codex":i==6?"Claude Code":"Antigravity";
                        var id=kind=="Antigravity"?Store.Hash(fi.Directory.Parent.Parent.Name):key;
                        var s=Parse(f,old,kind,id,n,m); parsed++;
                        if(s.Account!=null&&!next.Accounts.Contains(s.Account))next.Accounts.Add(s.Account);
                        next.Files[key]=s;
                    }catch(Exception e){next.Errors++;if(old!=null)next.Files[key]=old;if(!(e is IOException))Store.Error(e);}
                }
            }catch{incomplete=true;next.Errors++;}
        }
        OpenCode.Update(this,next,ref parsed);
        if(incomplete)foreach(var pair in Files)if(!next.Files.ContainsKey(pair.Key))next.Files[pair.Key]=pair.Value;
        if(ParserRevision!=next.ParserRevision||parsed>0||Files.Count!=next.Files.Count||Errors!=next.Errors||next.T3Candidates!=T3Candidates)
            try{Store.Save(Cache,next);}catch(Exception e){Store.Error(e);next.Errors++;}
        return next;
    }
    static string Signature(FileStream stream,long pos,int count){
        stream.Position=pos; var bytes=new byte[count];
        if(stream.Read(bytes,0,bytes.Length)!=count)throw new EndOfStreamException();
        return Store.Hash(Convert.ToBase64String(bytes));
    }
    static string Head(FileStream fs,long n){return Signature(fs,0,(int)Math.Min(256,n));}
    static string Tail(FileStream fs,long n){return Signature(fs,Math.Max(0,n-512),(int)Math.Min(512,n));}
    static bool Interesting(string line,string kind){
        if(kind=="Antigravity")return true;
        if(kind=="Claude Code")return line.Contains("\"usage\"");
        return line.IndexOf("\"token_count\"",StringComparison.Ordinal)>=0 ||
            line.IndexOf("\"turn_context\"",StringComparison.Ordinal)>=0 ||
            line.IndexOf("\"session_meta\"",StringComparison.Ordinal)>=0 ||
            line.IndexOf("\"model\"",StringComparison.Ordinal)>=0;
    }
    public static Session Parse(string path,Session old,string kind,string id,long n,long stamp){
        using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.SequentialScan)){
            var j=Store.Json();
            var s=new Session{Kind=kind,Id=id};
            if(old!=null && !old.Unsealed && old.Size<n && old.Offset>0 && old.Head==Head(fs,old.Offset) && old.Tail==Tail(fs,old.Offset))
                s=old.ForAppend();
            long position=s.Offset;fs.Position=position;
            // Scan bytes to LF. Huge response bodies are discarded before UTF-8 decoding.
            byte[] block=new byte[65536];
            using(var line=new MemoryStream(4096)){
                bool skip=false;
                while(position<n){
                    int count=fs.Read(block,0,(int)Math.Min(block.Length,n-position));
                    if(count<=0)throw new EndOfStreamException();
                    for(int a=0;a<count;){
                        int b=Array.IndexOf(block,(byte)10,a,count-a);
                        int end=b<0?count:b;
                        if(!skip){
                            if(line.Length+end-a>16777216){skip=true;s.Bad++;}
                            else if(kind=="Codex" && line.Length+end-a>1024){
                                int first=Math.Max(0,1024-(int)line.Length);
                                line.Write(block,a,first);
                                string prefix=Encoding.UTF8.GetString(line.GetBuffer(),0,1024);
                                if(prefix.Contains("\"type\":\"compacted\"")||(!Interesting(prefix,kind)&&prefix.Contains("\"response_item\"")))skip=true;
                                else line.Write(block,a+first,end-a-first);
                            }else line.Write(block,a,end-a);
                        }
                        if(b<0)break;
                        if(!skip && line.Length>0){
                            string t=Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length).TrimStart('\uFEFF');
                            if(Interesting(t,kind))try{Consume(s,j.DeserializeObject(t) as D);}catch{s.Bad++;}
                        }
                        s.Offset=position+b+1;line.SetLength(0);skip=false;a=b+1;
                    }
                    position+=count;
                }
                if(!skip&&line.Length>0){
                    string t=Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length).TrimStart('\uFEFF').Trim();
                    if(t.EndsWith("}")&&Interesting(t,kind))try{
                        var item=j.DeserializeObject(t) as D;
                        if(item!=null){s.Unsealed=true;Consume(s,item);}
                    }catch{}
                }
            }
            s.Size=n;s.Stamp=stamp;s.Head=Head(fs,s.Offset);s.Tail=Tail(fs,s.Offset);
            return s;
        }
    }
    static object Get(D o,string key){object v;return o!=null&&o.TryGetValue(key,out v)?v:null;}
    static string Str(D o,string k){return Get(o,k) as string;}
    static long Number(D o,string k){object v=Get(o,k);if(v==null)return 0;
        if(!(v is long||v is int)||Convert.ToInt64(v)<0||Convert.ToInt64(v)>10000000000000L)throw new FormatException();
        return Convert.ToInt64(v);}
    static long When(string t){long ignored;return When(t,out ignored);}
    static long When(string t,out long utc){
        DateTimeOffset dt;utc=0;
        if(!DateTimeOffset.TryParse(t,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out dt))return 0;
        utc=dt.UtcDateTime.Ticks;
        return dt.LocalDateTime.Ticks;
    }
    public static string Clean(string v){return !String.IsNullOrEmpty(v)&&v.Length<=80&&!System.Text.RegularExpressions.Regex.IsMatch(v,@"(?i)(?:^|/)(?:sk[-_]|gh[pousr]_|github_pat_|AIza|eyJ|xox[baprs]-)|[a-z0-9]{36}")&&v.All(c=>Char.IsLetterOrDigit(c)||"-._/:".Contains(c))?v:"Unspecified";}
    public static void Consume(Session s,D o){
        if(o==null)return;
        if(s.Kind=="Antigravity"){
            long at=When(Str(o,"created_at"));s.Note(at);
            var step=new Count{Fresh=Number(o,"input_tokens"),Read=Number(o,"cache_read_tokens"),Output=Number(o,"output_tokens"),Think=Number(o,"reasoning_output_tokens")};
            if(step.Think>step.Output){s.Bad++;return;}
            s.Record(at,step,Clean(Str(o,"model")));return;
        }
        long utc,t=When(Str(o,"timestamp"),out utc);
        if(s.Kind=="Claude Code"){
            D msg=Get(o,"message") as D,u=Get(msg,"usage") as D;
            if(Str(o,"type")!="assistant"||u==null||Str(msg,"id")==null)return;
            if(!s.ParsedAgent&&!String.IsNullOrWhiteSpace(Str(o,"sessionId"))){s.Id=Store.Hash(Str(o,"sessionId")+"|"+Str(o,"agentId"));s.ParsedAgent=true;}
            s.Note(t);string k=Store.Hash(Str(msg,"id"));
            var row=new Hour{At=t,Model=Clean(Str(msg,"model")),Fresh=Number(u,"input_tokens")+Number(u,"cache_creation_input_tokens"),Read=Number(u,"cache_read_input_tokens"),Output=Number(u,"output_tokens")};Hour prev;if(!s.Claude.TryGetValue(k,out prev)||row.Total>=prev.Total)s.Claude[k]=row;return;
        }
        D p=Get(o,"payload") as D;string type=Str(o,"type");
        if(type=="session_meta"&&s.HasMeta&&s.Parent!=null&&Str(p,"id")!=null&&Store.Hash(Str(p,"id"))==s.Parent)s.Nested=true;
        if(type=="session_meta" && !s.HasMeta){
            s.HasMeta=true;if(Str(p,"forked_from_id")!=null)s.Parent=Store.Hash(Str(p,"forked_from_id"));
            string id=Str(p,"id")??Str(p,"session_id");
            if(id!=null)s.Id=Store.Hash(id);
            string user=Str(p,"creator_user_id");
            s.Account=Identity.Pair(Str(p,"creator_account_id"),user);
            if(!String.IsNullOrWhiteSpace(user))s.User=Store.Hash(user);
            s.Note(When(Str(p,"timestamp"))>0?When(Str(p,"timestamp")):t);
        }
        if(type=="turn_context"||type=="event_msg"||type=="response_item"){
            if(Str(p,"model")!=null)s.Model=Clean(Str(p,"model"));
            if(type=="turn_context"&&(!s.Nested||t>=s.Start))s.Note(t);
        }
        if(type!="event_msg"||Str(p,"type")!="token_count")return;
        var rate=Get(p,"rate_limits") as D;
        if(t>0&&(!s.Nested||t>=s.Start)&&rate!=null&&(Str(rate,"limit_id")==null||Str(rate,"limit_id")=="codex")){
            string plan=Identity.Plan(Str(rate,"plan_type"));
            if(plan!=null&&utc>=s.PlanTime&&utc<=DateTime.UtcNow.AddMinutes(Meter.Skew).Ticks){s.Plan=plan;s.PlanTime=utc;}
            if(s.Rate==null)s.Rate=new Limits();
            s.Rate.Read(rate,utc);
        }
        var usage=Get(Get(p,"info") as D,"total_token_usage") as D;
        if(usage==null || Get(usage,"input_tokens")==null || Get(usage,"output_tokens")==null)return;
        long input=Number(usage,"input_tokens"),read=Number(usage,"cached_input_tokens");
        if(Get(usage,"cached_input_tokens")==null&&input>=s.Last.Read+s.Last.Fresh)read=s.Last.Read;
        if(read>input){s.Bad++;return;}
        var now=new Count{Fresh=input-read,Read=read,Output=Number(usage,"output_tokens"),Think=Number(usage,"reasoning_output_tokens")};
        if(Get(usage,"reasoning_output_tokens")==null&&now.Output>=s.Last.Output)now.Think=s.Last.Think;
        if(now.Think>now.Output||(Get(usage,"total_tokens")!=null&&Number(usage,"total_tokens")!=now.Total)){s.Bad++;return;}
        // Delta rows telescope exactly to the final cumulative checkpoint.
        bool inherited=s.Nested&&t>0&&t<=s.Start;
        long sig=Session.Signature(t,now);s.Checkpoints.Add(sig);
        if(inherited)s.Inherited.Add(sig);
        var diff=now.Minus(s.Last);s.Last=now;
        if(diff.Total<0||diff.Read+diff.Fresh<0||diff.Output<0){s.Rows.Clear();s.Inherited.Clear();s.PrefixEnds.Clear();s.InheritedRows=0;diff=now;inherited=false;}
        else if(diff.Read<0||diff.Fresh<0){
            for(int i=s.Rows.Count-1;i>=0&&(diff.Read<0||diff.Fresh<0);i--){
                var row=s.Rows[i];
                long move=diff.Fresh<0?Math.Min(row.Fresh,-diff.Fresh):-Math.Min(row.Read,-diff.Read);
                row.Fresh-=move;row.Read+=move;diff.Fresh+=move;diff.Read-=move;
            }
        }
        if(diff.Think<0||diff.Think>diff.Output){
            for(int i=s.Rows.Count-1;i>=0&&(diff.Think<0||diff.Think>diff.Output);i--){
                var row=s.Rows[i];
                long adjust=diff.Think<0?-Math.Min(row.Think,-diff.Think):Math.Min(row.Output-row.Think,diff.Think-diff.Output);
                row.Think+=adjust;diff.Think-=adjust;
            }
        }
        long start=s.Start;
        // The first original child event may share a timestamp and hour
        // with the last copied event. Keep candidates individually separable.
        bool boundary=s.InheritedRows>0&&s.Rows.Count==s.InheritedRows&&diff.Total>0;
        if(boundary)s.Rows.Add(new Hour{At=t,Model=s.Model??"Unspecified"});
        s.Record(t,diff,s.Model??"Unspecified");
        if(inherited){s.Start=start;s.InheritedRows=s.Rows.Count;s.PrefixEnds.Add(s.InheritedRows);}
    }
}
