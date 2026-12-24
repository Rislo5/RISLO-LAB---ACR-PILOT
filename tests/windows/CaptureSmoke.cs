// Runs from out/ on an isolated GitHub Windows runner. No game, controls or UAC tested.
using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
class CaptureSmoke {
    static int Main(){
        var product=Assembly.LoadFile(Path.GetFullPath("ACR Pilot.exe"));
        var run=product.GetType("Rislo.Capture",true).GetMethod("Run");
        string path=Path.GetFullPath("fixture.csv");
        using(var render=Process.Start(new ProcessStartInfo(Path.GetFullPath("acr.exe")){UseShellExecute=false})){
            try{
                if(render.WaitForExit(2000))throw new Exception("Synthetic fixture stopped: "+render.ExitCode);
                Func<bool> running=delegate{return !render.HasExited;};
                object sample=run.Invoke(null,new object[]{render.Id,path,running,false});
                Type t=sample.GetType();
                Console.WriteLine("PASS WARP + ETW + PresentMon + product CSV parser. Frames {0}, seconds {1}, dropped pct {2}",
                  t.GetField("Frames").GetValue(sample),t.GetField("Seconds").GetValue(sample),t.GetField("Dropped").GetValue(sample));
                return 0;
            }catch(Exception e){
                Console.Error.WriteLine(e.GetBaseException().Message);
                if(File.Exists(path))using(var reader=File.OpenText(path)){
                    for(int i=0;i<3;i++)Console.WriteLine(reader.ReadLine());
                }
                if(!File.Exists(path)){
                    // Headless runners can emit DXGI events without reporting display completions.
                    var tool=Path.GetFullPath(@"componenti\PresentMon-2.6.1-x64.exe");
                    using(var probe=Process.Start(new ProcessStartInfo(tool,"--process_id "+render.Id+" --session_name RisloDiagnostic --timed 6 --terminate_after_timed --no_track_gpu --no_track_display --no_track_input --no_console_stats --v1_metrics --output_file probe.csv"){UseShellExecute=false})){
                        probe.WaitForExit(12000);
                        if(File.Exists("probe.csv"))using(var rd=File.OpenText("probe.csv")){
                            Console.WriteLine("DIAGNOSTIC DXGI only, NOT visible frames");
                            for(int i=0;i<3;i++)Console.WriteLine(rd.ReadLine());
                        }
                    }
                }
                return 1;
            }finally{if(!render.HasExited){render.Kill();render.WaitForExit(4000);}}
        }
    }
}
