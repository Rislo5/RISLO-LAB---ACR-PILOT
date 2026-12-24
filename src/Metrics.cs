using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
namespace Rislo {
public class Sample{
    public double Avg,Low,P99,Long,Seconds;
    public int Frames;
    public double Dropped;
    public bool CadenceOnly;
    public string FilePath;
    public bool Intact(){
        var info=new FileInfo(FilePath);
        return info.Exists&&info.Length<=33554432&&Engine.Hash(File.ReadAllBytes(FilePath))==Digest;
    }
    public string Digest,App,Ini,Tag;
    public static Sample Read(string file,int processId){
        var fi=new FileInfo(file);
        if(!fi.Exists||fi.Length>32*1024*1024||fi.Length<10)throw new IOException("CSV mancante o fuori limite. Controlla i permessi ETW.");
        var data=File.ReadAllBytes(file);
        using(var reader=new StringReader(new UTF8Encoding(false,true).GetString(data).TrimStart('\ufeff'))){
            var header=reader.ReadLine().Split(',').Select(s=>s.Trim().ToLowerInvariant()).ToList();
            int a=header.IndexOf("application"),p=header.IndexOf("processid"),sidx=header.IndexOf("swapchainaddress"),t=header.IndexOf("msbetweenpresents");
            int d=header.IndexOf("dropped"),ts=header.IndexOf("timeinseconds"),dropped=0;
            double priorTime=0;
            if(d<0||ts<0||header.Distinct().Count()!=header.Count||Math.Min(Math.Min(a,p),Math.Min(sidx,t))<0)throw new IOException("Formato PresentMon v1 inatteso.");
            string line,swap=null,app=null;
            var times=new List<double>();
            while((line=reader.ReadLine())!=null){
                if(line=="")continue;
                var r=line.Split(',');
                int pid;double value;
                if(r.Length!=header.Count||!int.TryParse(r[p],out pid)||pid!=processId||pid<=0||
                   !Regex.IsMatch(r[a],@"(?i)^acr(?:-win64-shipping)?\.exe$")||!Regex.IsMatch(r[sidx],@"(?i)^(0x)?[0-9a-f]{1,16}$"))
                    throw new IOException("Processo o tracciato non riconosciuto.");
                double stamp;
                if((r[d]!="0"&&r[d]!="1")||!double.TryParse(r[ts],NumberStyles.Float,CultureInfo.InvariantCulture,out stamp)||double.IsNaN(stamp)||double.IsInfinity(stamp))throw new IOException("Tempo o fotogrammi scartati non verificabili.");
                if(app==null){app=r[a];swap=r[sidx];priorTime=stamp;continue;}
                if(r[d]=="1")dropped++;
                if(app!=r[a]||swap!=r[sidx])throw new IOException("Più flussi grafici. Chiudi gli overlay e ripeti.");
                if(!double.TryParse(r[t],NumberStyles.Float,CultureInfo.InvariantCulture,out value)||!(value>0&&value<=10000)||times.Count>=150000)
                    throw new IOException("Intervalli incompleti o pausa superiore a 10 s.");
                if(stamp<=priorTime||Math.Abs((stamp-priorTime)*1000-value)>.1)throw new IOException("Tempi PresentMon incoerenti.");
                priorTime=stamp;times.Add(value);
            }
            int n=times.Count; double sec=times.Sum()/1000;
            if(n<300||sec<57||sec>63)throw new IOException("Cattura incompleta. Guida per l'intero minuto senza uscire dalla speciale.");
            if(dropped==n)throw new IOException("Nessuna presentazione confermata. Controlla la cattura.");
            times.Sort();
            return new Sample{Dropped=100.0*dropped/n,FilePath=file,Avg=n/sec,Low=1000/times.Skip(n-(n+99)/100).Average(),P99=times[(n*99+99)/100-1],Frames=n,Seconds=sec,Long=100.0*times.Count(x=>x>1000.0/30)/n,Digest=Engine.Hash(data),App=app};
        }
    }
}
public class Series {
    public const string Order="ABBAAB";
    public List<Sample> Items=new List<Sample>();
    public string Next{get{return Items.Count==6?"":Order.Substring(Items.Count,1);}}
    public void Add(Sample s){
        if(s.CadenceOnly||double.IsNaN(s.Dropped)||Items.Count>=6||s.Tag!=Next||Items.Any(x=>x.Digest==s.Digest||x.App!=s.App||x.Tag==s.Tag&&x.Ini!=s.Ini))
            throw new IOException("Prova duplicata o configurazione incoerente. Sessione da verificare.");
        Items.Add(s);
    }
    public string Decide(int vision,out string detail){
        if(Items.Count!=6||vision<0||vision>2)throw new InvalidOperationException("Serie incompleta.");
        var lines=new List<string>();
        bool down=false,up=false,noisy=false;
        for(int i=0;i<3;i++){
            Func<Sample,double> get=x=>i==0?x.Avg:i==1?x.Low:x.P99;
            Func<string,double[]> group=k=>Items.Where(x=>x.Tag==k).Select(get).OrderBy(x=>x).ToArray();
            var a=group("A");var b=group("B");
            double limit=Math.Max(.03,Math.Max((a[2]-a[0])/a[1],(b[2]-b[0])/b[1]));
            double delta=(b[1]/a[1]-1)*(i==2?-1:1);
            down|=delta< -limit-1e-10;up|=delta>limit+1e-10;noisy|=limit>.10+1e-10;
            lines.Add(string.Format("{0}   {1:F1} → {2:F1}",new[]{"FPS","1% low","P99 ms"}[i],a[1],b[1]));
        }
        detail=string.Join("     ",lines);
        if(vision==2)return "Preferisci A. Con B hai percepito un peggioramento.";
        if(Items.Any(x=>x.Dropped>1.0))return "Esito incerto. Oltre 1% scartato in almeno una prova.";
        if(noisy)return "Esito incerto. Variabilità oltre il 10%. Ripeti la serie.";
        if(Items.Any(x=>x.Ini=="manuale"))return "Misura descrittiva. Cambio manuale del profilo non verificato.";
        if(down)return "Meglio A. B peggiora almeno una misura oltre la soglia.";
        if(up)return "B promettente. Conferma anche su una speciale più pesante.";
        if(vision==0)return "B preferito per la grafica. Vantaggio prestazionale incerto.";
        return "Vantaggio non dimostrato. Mantieni A.";
    }
}
public static class Capture {
    public const string Pin="809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";
    public static string Running(){
        var procs=Process.GetProcessesByName("PresentMon-2.6.1-x64");
        try{return string.Join(",",procs.Select(p=>p.Id.ToString(CultureInfo.InvariantCulture)));}
        finally{foreach(var p in procs)p.Dispose();}
    }
    public static string Verify(string root=null){
        string path=Path.Combine(root??AppDomain.CurrentDomain.BaseDirectory,"componenti","PresentMon-2.6.1-x64.exe");
        if(!File.Exists(path)||new FileInfo(path).Length!=980320||Engine.Hash(File.ReadAllBytes(path))!=Pin)
            throw new IOException("PresentMon assente o diverso dall'originale. Controlla il pacchetto installato.");
        return path;
    }
    public static Process Find(){
        foreach(string name in new[]{"acr-Win64-Shipping","acr"}){
            var found=Process.GetProcessesByName(name);
            if(found.Length==1)return found[0];
            if(found.Length>1){foreach(var p in found)p.Dispose();throw new IOException("Più istanze ACR aperte.");}
        }
        return null;
    }
    public static string Args(int pid,string path){
        if(path.Contains("\"")||pid<=0)throw new IOException("Percorso di cattura non valido.");
        return "--v1_metrics --process_id "+pid+" --timed 60 --terminate_after_timed --session_name Rislo"+Guid.NewGuid().ToString("N")+" --no_console_stats --no_track_gpu --no_track_input --output_file \""+path+"\"";
    }
    public static bool HasTraceRole(){
        using(var user=System.Security.Principal.WindowsIdentity.GetCurrent()){
            var p=new System.Security.Principal.WindowsPrincipal(user);
            return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)||p.IsInRole(new System.Security.Principal.SecurityIdentifier("S-1-5-32-559"));
        }
    }
    public static Sample Run(int pid,string path,Func<bool> focused,bool needUac){
        return Record(pid,path,focused,needUac,false);
    }
    public static Sample RunCadence(int pid,string path,Func<bool> focused,bool needUac){
        return Record(pid,path,focused,needUac,true);
    }
    internal static string Command(int pid,string path,bool cadenceOnly){
        return Args(pid,path)+(cadenceOnly?" --no_track_display":"");
    }
    static Sample Record(int pid,string path,Func<bool> focused,bool needUac,bool cadenceOnly){
        if(File.Exists(path))throw new IOException("Percorso di cattura non disponibile.");
        string exe=Verify();
        if(Running()!="")throw new IOException("PresentMon già rilevato. Attendi che termini prima di riprovare.");
        var info=new ProcessStartInfo(exe,Command(pid,path,cadenceOnly)){CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)};
        if(needUac){
            info.UseShellExecute=true;info.Verb="runas";info.WindowStyle=ProcessWindowStyle.Minimized;info.Arguments+=" --delay 10";
        }
        using(var task=Process.Start(info)){
            bool lost=false,signal=!needUac;var sw=Stopwatch.StartNew();
            while(!task.WaitForExit(350)){
                if(sw.Elapsed.TotalSeconds>90){if(!needUac&&!task.HasExited)task.Kill();throw new IOException("Timeout acquisizione. Controlla se PresentMon è ancora attivo, PID "+task.Id+".");}
                if(!signal&&sw.Elapsed.TotalSeconds>=10){System.Media.SystemSounds.Asterisk.Play();signal=true;}
                if(signal&&!focused())lost=true;
            }
            if(task.ExitCode!=0)throw new IOException("Cattura non riuscita (PresentMon "+task.ExitCode+"). Verifica permessi ETW e altre sessioni. Nessun dato accettato.");
            if(lost)throw new IOException("ACR ha perso il primo piano durante la prova. Ripeti senza cambiare finestra.");
        }
        return ValidateFile(path,pid,cadenceOnly);
    }
    internal static Sample ValidateFile(string path,int pid,bool cadenceOnly){
        var sample=Sample.Read(path,pid);
        string header;
        using(var reader=File.OpenText(path))header=reader.ReadLine();
        bool display=header!=null&&header.Split(',').Contains("msUntilDisplayed");
        if(cadenceOnly==display||!sample.Intact())throw new IOException("Modalità CSV inattesa o file modificato.");
        if(cadenceOnly){
            sample.CadenceOnly=true;
            sample.Dropped=double.NaN;
        }
        return sample;
    }
}
}
namespace Rislo {
public static class JsonResult {
    static string Quote(string s){
        return "\""+Regex.Replace(s,@"[\x00-\x1f""\\]",m=>"\\u"+((int)m.Value[0]).ToString("x4"))+"\"";
    }
    public static string Render(Series series,string change,int vision,string outcome,bool manual){
        if(series.Items.Count!=6)throw new InvalidOperationException();
        var rows=series.Items.Select(x=>string.Format(CultureInfo.InvariantCulture,
            "{{\"profile\":{0},\"fps\":{1:F4},\"low1\":{2:F4},\"p99ms\":{3:F4},\"over33msPct\":{4:F4},\"seconds\":{5:F4},\"frames\":{6},\"csvSHA256\":{7},\"iniSHA256\":{8},\"droppedPct\":{9:F4},\"file\":{10}}}",
             Quote(x.Tag),x.Avg,x.Low,x.P99,x.Long,x.Seconds,x.Frames,Quote(x.Digest),manual?"null":Quote(x.Ini),x.Dropped,Quote(Path.GetFileName(x.FilePath))));
        return "{\"version\":\"0.4.0-rc3\",\"utc\":"+Quote(DateTime.UtcNow.ToString("o"))+",\"mode\":"+Quote(manual?"manual":"assisted")+",\"condition\":"+Quote(change)+",\"visualB\":"+Quote(new[]{"better","equal","worse"}[vision])+",\"presentMonSHA256\":"+Quote(Capture.Pin)+",\"outcome\":"+Quote(outcome)+",\"runs\":["+string.Join(",",rows)+"]}";
    }
}
}
