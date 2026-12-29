using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

// Read v1 and v2 messages plus unitemized rollup usage. SQLite only sees an in-memory image, never
// the user's file. No wal-index, SHM, temp files or write locks are created.
static class OpenCode {
    const string dll="winsqlite3.dll";
    [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open(string path,out IntPtr db);
    [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
    [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_deserialize(IntPtr db,string schema,IntPtr data,long size,long max,uint flags);
    [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(IntPtr db,string sql,int len,out IntPtr stm,IntPtr tail);
    [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stm);
    [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stm);
    [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern long sqlite3_column_int64(IntPtr stm,int i);
    [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr stm,int i);
    static string StringAt(IntPtr st,int i){return Marshal.PtrToStringUni(sqlite3_column_text16(st,i))??"";}
    static uint Big(byte[] b,int i){return ((uint)b[i]<<24)|((uint)b[i+1]<<16)|((uint)b[i+2]<<8)|b[i+3];}
    static void Checksum(byte[] b,int off,int len,ref uint a,ref uint c,bool little){
        unchecked{
            for(int i=off;i<off+len;i+=8){
                a+=(little?BitConverter.ToUInt32(b,i):Big(b,i))+c;
                c+=(little?BitConverter.ToUInt32(b,i+4):Big(b,i+4))+a;
            }
        }
    }
    static FileStream Reader(string path){
        if(!Store.SafePath(path))throw new IOException();
        return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
    }
    static byte[] Image(string path){
        byte[] data;
        using(var stream=Reader(path)){
            if(stream.Length>268435456)throw new IOException("Large database");
            data=new BinaryReader(stream).ReadBytes((int)stream.Length);
        }
        if(data.Length<100)throw new IOException();
        if(File.Exists(path+"-wal"))using(var wal=Reader(path+"-wal")){
            if(wal.Length>=32){
                var rd=new BinaryReader(wal);var header=rd.ReadBytes(32);
                int page=(int)Big(header,8);
                if(page<512||page>65536||(page&(page-1))!=0)throw new IOException();
                uint a=0,c=0;bool little=Big(header,0)==0x377f0682;
                Checksum(header,0,24,ref a,ref c,little);
                if(a!=Big(header,24)||c!=Big(header,28))throw new IOException();
                int final=0;
                var pages=new Dictionary<int,long>();var pending=new Dictionary<int,long>();
                var frame=new byte[24+page];
                while(wal.Read(frame,0,frame.Length)==frame.Length){
                    if(Big(header,16)!=Big(frame,8)||Big(header,20)!=Big(frame,12))break;
                    Checksum(frame,0,8,ref a,ref c,little);Checksum(frame,24,page,ref a,ref c,little);
                    if(a!=Big(frame,16)||c!=Big(frame,20))break;
                    int pos=checked(((int)Big(frame,0)-1)*page);
                    if(pos<0)throw new IOException();
                    pending[pos]=wal.Position-page;
                    if(Big(frame,4)!=0){
                        final=checked((int)Big(frame,4)*page);
                        foreach(var p in pending)pages[p.Key]=p.Value;
                        pending.Clear();
                    }
                }
                if(final>268435456)throw new IOException();
                if(final>0&&data.Length!=final)Array.Resize(ref data,final);
                foreach(var p in pages)if(p.Key<final){
                    wal.Position=p.Value;
                    if(wal.Read(data,p.Key,page)!=page)throw new IOException();
                }
            }
        }
        data[18]=data[19]=1;return data;
    }
    static long Time(long ms){
        if(ms<=0||ms>10000000000000L)return 0;
        var local=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime();
        return local.Year>=2000?local.Ticks:0;
    }
    static string Fingerprint(string path){
        var f=new FileInfo(path);var wal=new FileInfo(path+"-wal");
        // Invalidate previous rollup calculations even if the database itself is unchanged.
        return "oc2."+Store.Hash(path.ToUpperInvariant())+"."+f.Length+"."+f.LastWriteTimeUtc.Ticks+"."+(wal.Exists?wal.Length+"."+wal.LastWriteTimeUtc.Ticks:"-");
    }
    static void Query(IntPtr db,string sql,Action<IntPtr> callback){
        IntPtr stmt=IntPtr.Zero;
        try{
            if(sqlite3_prepare_v2(db,sql,-1,out stmt,IntPtr.Zero)!=0)throw new InvalidDataException();
            int rc;
            while((rc=sqlite3_step(stmt))==100)callback(stmt);
            if(rc!=101)throw new IOException();
        }finally{if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);}
    }
    static long N(IntPtr row,int i){
        var value=sqlite3_column_int64(row,i);
        if(value<0||value>10000000000000L)throw new InvalidDataException();
        return value;
    }
    static void ReadTables(IntPtr db,List<Session> entries){
        var tables=new HashSet<string>();
        Query(db,"SELECT name FROM sqlite_schema WHERE type='table'",r=>tables.Add(StringAt(r,0)));
        bool modern=tables.Contains("session_v2");
        if(!modern&&!tables.Contains("session"))throw new InvalidDataException();
        foreach(bool v2 in new[]{true,false}){
            string sessions=v2?"session_v2":"session",msgs=v2?"session_message":"message";
            if(!tables.Contains(sessions))continue;
            var cols=new HashSet<string>();
            Query(db,"PRAGMA table_info("+sessions+")",r=>cols.Add(StringAt(r,1)));
            bool fork=cols.Contains("fork_session_id");
            string where=!v2&&modern?" WHERE NOT EXISTS(SELECT 1 FROM session_v2 x WHERE x.id=s.id)":"";
            var seen=new Dictionary<string,Session>();var totals=new Dictionary<string,Count>();
            var includedReasoning=new Dictionary<string,long>();
            // Some database migrations added the rollup columns in separate steps.
            string extra="";
            foreach(string column in new[]{"time_created","time_updated","tokens_input","tokens_cache_write","tokens_cache_read","tokens_output","tokens_reasoning"})
                extra+=cols.Contains(column)?","+column:",0";
            string model=cols.Contains("model")?",CASE WHEN json_valid(model) THEN json_extract(model,'$.id') END":",NULL";
            string isFork=fork?",fork_session_id IS NOT NULL":",0";
            Query(db,"SELECT id"+extra+model+isFork+" FROM "+sessions+" s"+where,r=>{
                string id=StringAt(r,0);
                var session=new Session{Kind="OpenCode",Id=Store.Hash(id),Model=Index.Clean(StringAt(r,8))};
                session.Note(Time(sqlite3_column_int64(r,1)));
                session.Note(Time(sqlite3_column_int64(r,2)));
                // A fork's rollup can include the entire parent. Only its own
                // dated messages are safe to count, with no rollup backfill.
                if(N(r,9)==0){
                    try{
                        long think=N(r,7);
                        totals[id]=new Count{Fresh=N(r,3)+N(r,4),Read=N(r,5),Output=N(r,6)+think,Think=think};
                    }catch(InvalidDataException){session.Bad++;}
                }
                seen[id]=session;
            });
            if(tables.Contains(msgs)){
                string only=v2?"m.type='assistant'":"json_extract(m.data,'$.role')='assistant'";
                string key=v2?"$.model.id":"$.modelID";
                string providerKey=v2?"$.model.providerID":"$.providerID";
                string query="SELECT m.session_id,m.time_created,json_extract(m.data,'"+key+"'),json_extract(m.data,'"+providerKey+"'),"+
                    "json_extract(m.data,'$.tokens.input'),json_extract(m.data,'$.tokens.cache.write'),json_extract(m.data,'$.tokens.cache.read'),"+
                    "json_extract(m.data,'$.tokens.output'),json_extract(m.data,'$.tokens.reasoning'),json_extract(m.data,'$.tokens.total') "+
                    "FROM "+msgs+" m JOIN "+sessions+" s ON m.session_id=s.id WHERE CASE WHEN json_valid(m.data) THEN ("+only+" AND json_type(m.data,'$.tokens')='object') ELSE 0 END"+
                    (fork?" AND (s.fork_session_id IS NULL OR "+(cols.Contains("time_created")?"(s.time_created>0 AND m.time_created>=s.time_created)":"0")+")":"")+" ORDER BY m.time_created";
                Query(db,query,r=>{
                    Session session;
                    string id=StringAt(r,0);
                    if(!seen.TryGetValue(id,out session))return;
                    try{
                        long input=N(r,4)+N(r,5),read=N(r,6),output=N(r,7),think=N(r,8),reported=N(r,9);
                        if(!v2&&reported>0&&reported==input+read+output){
                            // Older v1 writers stored reasoning inside output.
                            // Undo the extra reasoning for these messages only.
                            long included;
                            includedReasoning.TryGetValue(id,out included);
                            includedReasoning[id]=included+Math.Min(output,think);
                        }else output+=think;
                        string provider=StringAt(r,3);
                        if(session.Backend!="other")session.Backend=provider=="lmstudio"||provider=="ollama"?"local":"other";
                        long at=Time(sqlite3_column_int64(r,1));
                        session.Record(at==0?session.Start:at,new Count{Fresh=input,Read=read,Output=output,Think=Math.Min(output,think)},Index.Clean(StringAt(r,2)));
                    }catch(InvalidDataException){session.Bad++;}
                });
            }
            foreach(var pair in seen){
                var s=pair.Value;
                entries.Add(s);
                Count full;
                if(!totals.TryGetValue(pair.Key,out full))continue;
                long included;
                if(includedReasoning.TryGetValue(pair.Key,out included))
                    full.Output-=Math.Min(included,full.Think);
                var detail=new Count();
                foreach(var row in s.Rows)detail.Add(row);
                if(full.Total>detail.Total){
                    var extraUsage=full.Minus(detail);
                    if(extraUsage.Fresh>=0&&extraUsage.Output>=0&&extraUsage.Read>=0&&extraUsage.Think>=0&&extraUsage.Think<=extraUsage.Output)
                        s.Record(s.End,extraUsage,s.Rows.Count==0?s.Model:"Unspecified");
                    else s.Bad++;
                }
            }
        }
    }
    public static void Update(Index old,Index next,ref int parsed){
        var path=Path.Combine(Index.Config("XDG_DATA_HOME",@".local\share"),@"opencode\opencode.db");
        try{
            if(!Store.SafePath(path)||!Store.SafePath(path+"-wal")){next.Errors++;return;}
            if(!File.Exists(path))return;
            var tag=Fingerprint(path);
            if(tag!=old.OpenTag||old.Zone!=next.Zone){
                var data=Image(path);
                if(tag!=Fingerprint(path))throw new IOException();
                var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                IntPtr db=IntPtr.Zero;
                var entries=new List<Session>();
                try{
                    if(sqlite3_open(":memory:",out db)!=0||sqlite3_deserialize(db,"main",pin.AddrOfPinnedObject(),data.Length,data.Length,4)!=0)throw new IOException();
                    ReadTables(db,entries);
                }finally{
                    if(db!=IntPtr.Zero)sqlite3_close(db);pin.Free();
                }
                next.OpenTag=tag;
                foreach(var s in entries)next.Files["oc:"+s.Id]=s;
                parsed++;return;
            }
        }catch(Exception ex){Store.Error(ex);next.Errors++;}
        next.OpenTag=old.OpenTag;
        foreach(var p in old.Files)if(p.Value.Kind=="OpenCode")next.Files[p.Key]=p.Value;
    }
}
