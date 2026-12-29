using System;
using System.IO;
using System.Threading;
using System.Globalization;
class Runner {
    static int Main(){
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        string previous=Environment.CurrentDirectory;
        string root=Path.Combine(Path.GetTempPath(),"TokenBank QA "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.CurrentDirectory=root;
        Store.Home=Store.Dir=root;
        foreach(string key in new[]{"CODEX_HOME","CLAUDE_CONFIG_DIR","XDG_DATA_HOME"})Environment.SetEnvironmentVariable(key,null);
        try{
            AccountingChecks.RunSuite();
            OpenCodeChecks.RunSuite();
            Environment.CurrentDirectory=root;
            foreach(string key in new[]{"CODEX_HOME","CLAUDE_CONFIG_DIR","XDG_DATA_HOME"})Environment.SetEnvironmentVariable(key,null);
            ParserChecks.RunSuite();
            QuotaChecks.RunSuite();
            CopyChecks.RunSuite();
            FuzzChecks.RunSuite();
            Console.WriteLine("PASS parser, quota, copy and incremental-write suites");
            return 0;
        }catch(Exception e){Console.Error.WriteLine("FAILED: "+e.Message);return 1;}
        finally{
            Environment.CurrentDirectory=previous;
            // This directory was generated for this process only.
            if(Path.GetDirectoryName(root)==Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)
                &&(File.GetAttributes(root)&FileAttributes.ReparsePoint)==0)Directory.Delete(root,true);
        }
    }
}
