using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

// Only invoked by the startup menu. Never change registrations at process launch.
static class Startup {
    const string Name="AI Token Bank", RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Marker="AI Token Bank - current user desktop widget";
    static string Sid {get{using(var user=WindowsIdentity.GetCurrent())return user.User.Value;}}
    internal static string TaskName {get{return Name+" - "+Sid;}}
    static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static bool RunEnabled(string exe){
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey))
            return key!=null&&Same(key.GetValue(Name) as string,"\""+exe+"\"");
    }
    static dynamic Service(){
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        return service;
    }
    static dynamic Existing(dynamic root){
        try{return root.GetTask(TaskName);}
        catch(COMException e){if(e.ErrorCode==unchecked((int)0x80070002))return null;throw;}
        catch(FileNotFoundException){return null;}
    }
    static bool Own(dynamic task,string exe){
        if(task==null)return false;
        dynamic d=task.Definition;
        if(d.RegistrationInfo.Description!=Marker||d.Actions.Count!=1||d.Triggers.Count!=1)return false;
        dynamic a=d.Actions[1];
        return (int)a.Type==0&&Same((string)a.Path,exe)&&a.Arguments=="--login"&&
            (int)d.Principal.RunLevel==0&&(int)d.Principal.LogonType==3&&(int)d.Triggers[1].Type==9;
    }
    internal static bool Enabled(string exe){
        try{if(RunEnabled(exe))return true;
            dynamic task=Existing(Service().GetFolder(@"\"));
            return Own(task,exe)&&task.Enabled;
        }catch{return false;}
    }
    static void ClearRun(string exe){
        if(RunEnabled(exe))using(var key=Registry.CurrentUser.OpenSubKey(RunKey,true)){
            if(key!=null&&Same(key.GetValue(Name) as string,"\""+exe+"\""))key.DeleteValue(Name,false);
        }
    }
    internal static void Disable(string exe){
        bool legacy=RunEnabled(exe);
        try{
            dynamic root=Service().GetFolder(@"\");
            dynamic task=Existing(root);
            if(Own(task,exe))root.DeleteTask(TaskName,0);
        }catch{if(!legacy)throw;}
        ClearRun(exe);
    }
    // No credentials, no elevation, only the signed-in user's own session.
    internal static bool Enable(string exe){
        if(!Path.IsPathRooted(exe)||!File.Exists(exe)||!Same(Path.GetFileName(exe),"TokenBank.exe"))
            throw new IOException("Invalid widget executable");
        try{
            dynamic service=Service(),root=service.GetFolder(@"\");
            dynamic previous=Existing(root);
            if(previous!=null&&!Own(previous,exe))throw new IOException("Existing registration differs");
            dynamic d=service.NewTask(0);
            string sid=Sid;
            d.RegistrationInfo.Description=Marker;
            d.Principal.UserId=sid;
            d.Principal.LogonType=3;
            d.Principal.RunLevel=0;
            dynamic settings=d.Settings;
            settings.DisallowStartIfOnBatteries=false;
            settings.StopIfGoingOnBatteries=false;
            settings.ExecutionTimeLimit="PT0S";
            settings.MultipleInstances=2;
            settings.AllowDemandStart=true;
            settings.Priority=5;
            dynamic trigger=d.Triggers.Create(9);
            trigger.UserId=sid;
            dynamic action=d.Actions.Create(0);
            action.Path=exe;
            action.Arguments="--login";
            action.WorkingDirectory=Path.GetDirectoryName(exe);
            dynamic task=root.RegisterTaskDefinition(TaskName,d,previous==null?2:4,sid,null,3);
            if(!Own(task,exe)||!task.Enabled)throw new IOException("Startup verification failed");
        }catch{
            // Keep the ordinary per-user Run entry on machines that restrict scheduling.
            if(!RunEnabled(exe))using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
                if(key.GetValue(Name)!=null)throw new IOException("Startup name already in use");
                key.SetValue(Name,"\""+exe+"\"");
            }
            return false;
        }
        ClearRun(exe);
        return true;
    }
}
