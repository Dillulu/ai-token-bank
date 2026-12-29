using System;
using System.IO;
using System.Linq;
using System.Text;

static class IntegrationChecks {
    static int count;
    static void Require(bool ok,string scenario){
        if(!ok)throw new InvalidOperationException("Integration check failed: "+scenario);
        count++;
    }
    public static void RunSuite(){
        var now=DateTime.UtcNow;
        var ag=ProviderSync.ParsePanel(new[]{"Gemini Models","five hour LIMIT Remaining","72%","Refresh in 3h 20m",
            "Weekly Limit Remaining","6d 11h","35%","Unknown models","Weekly Limit Remaining","23%"},now);
        Require(ag.Count==1&&ag[0].Short.Reset==now.AddMinutes(200).Ticks&&ag[0].Short.Left=="72%","percentage first");
        Require(ag[0].Week.Reset==now.AddHours(155).Ticks&&ag[0].Week.Left=="35%","short units");
        ag=ProviderSync.ParsePanel(new[]{"Gemini Models","Weekly Limit Remaining","Reset in ٣ days","52%"},now);
        Require(ag.Count==1&&ag[0].Week.Reset==0,"unrecognized digits");
        Require(ProviderSync.Claude("{bad",false)==2,"bad status JSON");
        var epoch=(now.Ticks-621355968000000000L)/10000000L+7200;
        Require(ProviderSync.Claude("{\"rate_limits\":{\"five_hour\":{\"used_percentage\":35,\"resets_at\":"+epoch+".0}}}",false)==0,"integer-valued decimal timestamp");
        using(var b=new MemoryStream(new byte[1048579]))Require(ProviderSync.ReadInput(b)==null&&b.Position<=1048577,"stdin limit");
        using(var b=new MemoryStream(Encoding.UTF8.GetBytes("{}")))Require(ProviderSync.ReadInput(b)=="{}","short input");
        Require(Bank.ArrowTarget(264,375,true,0,7,1)==50&&Bank.ArrowTarget(342,375,true,0,7,1)==51,"account arrow centers");
        foreach(int x in new[]{241,245,278,303,328,356,360})Require(Bank.ArrowTarget(x,375,true,0,7,1)<0,"non-button click");
        Require(Bank.ArrowTarget(141,590,false,0,7,4)<0&&Bank.ArrowTarget(235,590,false,1,7,4)<0,"page bounds");
        Require(Bank.ArrowTarget(188,590,false,0,7,4)<0&&Bank.ArrowTarget(235,590,false,0,7,4)==21,"page counter");
        var home=Store.Home;var dir=Store.Dir;
        try{
            Demo.Isolate();string path=Store.Dir;
            try{Demo.Backdrop();Demo.Create();}finally{Demo.Cleanup();}
            Require(!Directory.Exists(path),"demo cleanup");
        }finally{Store.Home=home;Store.Dir=dir;}
        Console.WriteLine("PASS {0} provider, navigation and cleanup checks",count);
    }
}
