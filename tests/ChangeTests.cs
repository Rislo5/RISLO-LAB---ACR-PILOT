using System;
using System.IO;
using System.Threading;
using Rislo;
public static class ChangeTests {
    public static void Run(Action<bool,string> check){
        string root=Path.Combine(Path.GetTempPath(),"PilotFileQA_"+Guid.NewGuid().ToString("N"));
        string path=Path.Combine(root,"GameUserSettings.ini");
        try{
            using(var log=new ChangeLog(path)){
                check(!log.Active&&log.Incomplete&&!Directory.Exists(root),"inactive until folder exists, no creation");
                Directory.CreateDirectory(root);
                File.WriteAllText(path,"B=75\n");
                log.EnsureWatching();
                check(log.Active&&log.Incomplete,"watch starts after folder appears, gap remains explicit");
                check(log.IsTarget("gameusersettings.INI")&&!log.IsTarget("GameUserSettings.ini.bak"),"exact name, case insensitive");
                File.WriteAllText(path+".bak","irrelevant");
                Thread.Sleep(200);
                check(log.Count==0,"ignore sidecar file in watched directory");
                // No reads or polling between writes. At least one notification is sufficient.
                File.WriteAllText(path,"A=80\n");
                File.WriteAllText(path,"B=75\n");
                bool seen=SpinWait.SpinUntil(()=>log.Count>0,5000);
                check(seen&&File.ReadAllText(path)=="B=75\n","real B-A-B sequence signalled despite identical final bytes");
                check(!log.Report.Contains(root)&&log.Report.Contains(" UTC | "),"no local path in report, timestamps UTC");
                log.Invalidate(new InternalBufferOverflowException());
                check(!log.Active&&log.Incomplete&&log.Status.Contains("buffer"),"overflow invalidates monitor");
                log.EnsureWatching();
                check(log.Active&&log.Incomplete,"re-arm retains coverage gap");
                long before=log.Count;
                File.Move(path,path+".old");
                check(SpinWait.SpinUntil(()=>log.Count>before,5000),"rename out of target");
                before=log.Count;
                File.Move(path+".old",path);
                check(SpinWait.SpinUntil(()=>log.Count>before,5000),"rename into target");
                log.Dispose();log.EnsureWatching();
                check(!log.Active,"dispose prevents restart");
            }
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
