// Runs from out/ on an isolated GitHub Windows runner. No game, controls or UAC tested.
using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
class CaptureSmoke {
    static int Main(){
        var product=Assembly.LoadFile(Path.GetFullPath("ACR Pilot.exe"));
        var run=product.GetType("Rislo.Capture",true).GetMethod("RunCadence");
        string path=Path.GetFullPath("fixture.csv");
        using(var render=Process.Start(new ProcessStartInfo(Path.GetFullPath("acr.exe")){UseShellExecute=false})){
            try{
                if(render.WaitForExit(2000))throw new Exception("Synthetic fixture stopped: "+render.ExitCode);
                Func<bool> running=delegate{return !render.HasExited;};
                object sample=run.Invoke(null,new object[]{render.Id,path,running,false});
                Type t=sample.GetType();
                if(!(bool)t.GetField("CadenceOnly").GetValue(sample)||!double.IsNaN((double)t.GetField("Dropped").GetValue(sample)))
                    throw new Exception("Invalid visibility claim");
                Console.WriteLine("PASS WARP + ETW + PresentMon + product CSV parser. Present intervals {0}, seconds {1}. No display or drop claim.",
                  t.GetField("Frames").GetValue(sample),t.GetField("Seconds").GetValue(sample));
                return 0;
            }catch(Exception e){
                Console.Error.WriteLine(e.GetBaseException().Message);
                if(File.Exists(path))using(var reader=File.OpenText(path)){
                    for(int i=0;i<3;i++)Console.WriteLine(reader.ReadLine());
                }
                return 1;
            }finally{if(!render.HasExited){render.Kill();render.WaitForExit(4000);}}
        }
    }
}
