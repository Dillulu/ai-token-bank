using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

// Offline tests. The only writable SQLite connections here are brand-new
// fixture databases under the runner's temporary directory.
static class OpenCodeChecks {
    const string Sqlite="winsqlite3.dll";
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string path,out IntPtr db);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_close(IntPtr db);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_exec(IntPtr db,string sql,IntPtr callback,IntPtr argument,IntPtr error);
    static void Check(bool ok,string what){
        if(!ok)throw new InvalidOperationException("OpenCode "+what);
    }
    static Index Fixture(string root,string name,string sql){
        string dir=Path.Combine(root,name);
        Environment.SetEnvironmentVariable("XDG_DATA_HOME",dir);
        Directory.CreateDirectory(Path.Combine(dir,"opencode"));
        string path=Path.Combine(dir,"opencode","opencode.db");
        Check(!File.Exists(path)&&Store.SafePath(path),name+" fixture path");
        IntPtr db=IntPtr.Zero;
        try{
            Check(sqlite3_open16(path,out db)==0,name+" create");
            Check(sqlite3_exec(db,sql,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)==0,name+" SQL");
        }finally{if(db!=IntPtr.Zero)sqlite3_close(db);}
        byte[] before=File.ReadAllBytes(path);
        int changed=0;
        var ix=new Index();
        OpenCode.Update(new Index(),ix,ref changed);
        Check(changed==1&&ix.Errors==0,name+" initial import");
        changed=0;
        var cached=new Index();
        OpenCode.Update(ix,cached,ref changed);
        Check(changed==0&&cached.Errors==0&&ix.Files.Count==cached.Files.Count,name+" unchanged refresh");
        Check(before.SequenceEqual(File.ReadAllBytes(path))&&Directory.GetFiles(Path.GetDirectoryName(path)).Length==1,name+" read-only snapshot");
        return cached;
    }

    static byte[] SharedSnapshot(string file){
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var reader=new BinaryReader(stream))return reader.ReadBytes(checked((int)stream.Length));
    }
    static void LiveWal(string root){
        var dir=Path.Combine(root,"WAL with spaces");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME",dir);
        Directory.CreateDirectory(Path.Combine(dir,"opencode"));
        var path=Path.Combine(dir,"opencode","opencode.db");
        IntPtr writer=IntPtr.Zero;
        try{
            Check(sqlite3_open16(path,out writer)==0,"WAL open");
            const string sql=@"PRAGMA journal_mode=WAL;
                PRAGMA wal_autocheckpoint=0;
                CREATE TABLE session_v2(id TEXT,time_created INTEGER,tokens_input INTEGER);
                INSERT INTO session_v2 VALUES ('one',1700000000000,7);";
            Check(sqlite3_exec(writer,sql,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)==0,"WAL create");
            Check(File.Exists(path+"-wal"),"WAL exists");
            var ix=new Index();
            foreach(int expected in new[]{7,7,18}){
                string command=expected==18?"COMMIT":ix.Files.Count==0?"SELECT 1":"BEGIN IMMEDIATE; INSERT INTO session_v2 VALUES ('two',1700000000100,11)";
                Check(sqlite3_exec(writer,command,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)==0,"writer operation");
                var snapshot=SharedSnapshot(path+"-wal");
                var next=new Index();int changed=0;
                OpenCode.Update(ix,next,ref changed);
                Check(next.Errors==0&&next.Files.Values.Sum(s=>s.Sum())==expected,"only committed usage is visible");
                Check(snapshot.SequenceEqual(SharedSnapshot(path+"-wal")),"reader leaves WAL intact");
                ix=next;
            }
        }finally{if(writer!=IntPtr.Zero)sqlite3_close(writer);}
    }
    public static void RunSuite(){
        string xdg=Environment.GetEnvironmentVariable("XDG_DATA_HOME"),home=Store.Home,dir=Store.Dir;
        string root=Path.Combine(Path.GetTempPath(),"TokenBank-OpenCode-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            Store.Home=Store.Dir=root;
            var dllPolicy=(DefaultDllImportSearchPathsAttribute)Attribute.GetCustomAttribute(
                typeof(OpenCode).Assembly,typeof(DefaultDllImportSearchPathsAttribute));
            Check(dllPolicy!=null&&dllPolicy.Paths==DllImportSearchPath.System32,"System32 DLL scope");

            const string legacy=@"CREATE TABLE session(id TEXT,time_created INTEGER,time_updated INTEGER,
                tokens_input INTEGER,tokens_cache_read INTEGER,tokens_output INTEGER,tokens_reasoning INTEGER);
                CREATE TABLE message(session_id TEXT,time_created INTEGER,data TEXT);
                INSERT INTO session VALUES ('s',1700000000000,1700000000001,80,20,100,40);";
            var old=Fixture(root,"included",legacy+@"
                INSERT INTO message VALUES ('s',1700000000000,
                '{""role"":""assistant"",""providerID"":""ollama"",""modelID"":""llama3"",
                  ""tokens"":{""input"":80,""output"":100,""reasoning"":40,""cache"":{""read"":20},""total"":200}}');");
            var row=old.Files.Values.Single().Rows.Single();
            Check(row.Model=="llama3"&&row.Output==100&&row.Think==40&&row.Total==200,"v1 inclusive reasoning");
            Check(Limits.Build(old).Single(l=>l.Provider=="OpenCode").LocalOnly,"v1 local provider");
            var separate=Fixture(root,"separate",legacy+@"
                INSERT INTO message VALUES ('s',1700000000000,
                '{""role"":""assistant"",""providerID"":""remote"",""modelID"":""m"",
                  ""tokens"":{""input"":80,""output"":100,""reasoning"":40,""cache"":{""read"":20},""total"":240}}');");
            Check(separate.Files.Values.Single().Rows.Single().Total==240,"v1 separate reasoning");
            Check(!Limits.Build(separate).Single(l=>l.Provider=="OpenCode").LocalOnly,"v1 remote provider");
            var fork=Fixture(root,"fork",@"
                CREATE TABLE session_v2(id TEXT,time_created INTEGER,time_updated INTEGER,tokens_input INTEGER,fork_session_id TEXT);
                CREATE TABLE session_message(session_id TEXT,time_created INTEGER,type TEXT,data TEXT);
                INSERT INTO session_v2 VALUES ('parent',1700000000000,1700000000001,1000,NULL),
                    ('child',1700000001000,1700000001002,1500,'parent');
                INSERT INTO session_message VALUES
                    ('parent',1700000000001,'assistant','{""tokens"":{""input"":1000}}'),
                    ('child',1700000000001,'assistant','{""tokens"":{""input"":1000}}'),
                    ('child',1700000001001,'assistant','{""model"":{""id"":""m"",""providerID"":""lmstudio""},""tokens"":{""input"":500}}');");
            var child=fork.Files.Values.Single(s=>s.Id==Store.Hash("child"));
            Check(fork.Files.Values.Sum(s=>s.Sum())==1500&&child.Sum()==500&&child.Backend=="local","v2 inherited fork usage");
            var partial=Fixture(root,"partial",@"
                CREATE TABLE session_v2(id TEXT,time_created INTEGER,time_updated INTEGER,tokens_output INTEGER,tokens_cache_read INTEGER);
                CREATE TABLE session_message(session_id TEXT,time_created INTEGER,type TEXT,data TEXT);
                INSERT INTO session_v2 VALUES ('none',NULL,0,42,7),('dated',1700000000000,NULL,10,0);
                INSERT INTO session_message VALUES ('dated',NULL,'assistant','{""tokens"":{""output"":10}}');");
            var stats=new Stats(partial,"All time");
            Check(stats.All.Total==59&&stats.All.Read==7&&stats.Months.Single().Amount==10,"partial schema and undated usage");
            Check(partial.Files.Values.Single(s=>s.Id==Store.Hash("none")).Rows.Single().At==0,"missing date stays unassigned");
            Check(partial.Files.Values.Single(s=>s.Id==Store.Hash("dated")).Rows.Single().At>0,"missing message date uses session date");
            var migrated=Fixture(root,"migration",legacy+@"
                INSERT INTO session VALUES ('old',1700000000000,1700000000001,20,0,0,0);
                CREATE TABLE session_v2(id TEXT,time_created INTEGER,tokens_input INTEGER);
                INSERT INTO session_v2 VALUES ('s',1700000000000,30);
                CREATE TABLE session_message(session_id TEXT,time_created INTEGER,type TEXT,data TEXT);
                INSERT INTO session_message VALUES ('s',1700000000000,'assistant','malformed'),
                ('s',1700000000000,'assistant','{""tokens"":{""input"":-10}}');");
            Check(migrated.Files.Count==2&&migrated.Unique().Sum(s=>s.Sum())==50,"mixed migration deduplicates session ids");
            Check(migrated.Files.Values.Sum(s=>s.Bad)==1,"bad counter isolated");
            LiveWal(root);
            Console.WriteLine("PASS mixed migration, malformed rows and live WAL commit isolation");
            Console.WriteLine("PASS OpenCode SQL fixtures, v1 reasoning and providers, v2 fork, partial schema and missing dates");
        }finally{
            Store.Home=home;Store.Dir=dir;
            Environment.SetEnvironmentVariable("XDG_DATA_HOME",xdg);
            if(Path.GetDirectoryName(root)==Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)&&Store.SafePath(root))
                Directory.Delete(root,true);
        }
    }
}
