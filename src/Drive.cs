using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Rislo {
public static class Drive {
    public static string Advice(Sample sample, bool stable, bool sameId, bool power, bool unchanged){
        if(!stable||!sameId||!power||!unchanged||(!sample.CadenceOnly&&(double.IsNaN(sample.Dropped)||sample.Dropped>1)))
            return "Condizioni non confermate • nessuna proposta";
        if(sample.Avg<45)return "Sotto 45 • puoi provare meno scala a gioco chiuso";
        if(sample.P99>1000.0/30)return "Picchi oltre 33 ms • verifica la regolarità";
        return "Media di almeno 45 • verifica la resa a schermo";
    }
}
public sealed partial class Pilot {
    ChangeLog events;
    Button drive,mark;
    Label live;
    string lastDrive="Nessuna misura in questa apertura",driveReport="",lastMark="";
    int marks;
    void MarkStage(){
        if(!Engine.Playing())throw new IOException("ACR non è più aperto.");
        var snap=engine.Inspect();
        string delta=anchor==null?"Primo riferimento manuale":snap.Compare(anchor);
        lastMark=DateTime.UtcNow.ToString("u")+" | "+(TrackProbe.Read()??"ID ignoto")+" | "+delta;
        marks++;
        if(snap.HashNow!=null){anchor=snap;marked=DateTime.UtcNow.ToString("u");}
        Dashboard();
    }
    void DrivePrompt(){
        if(!Engine.Playing()){
            MessageBox.Show(DeviceInfo.Read()+"\r\n\r\n"+events.Report+"\r\n\r\n"+lastDrive+"\r\n"+driveReport,"PC e ultima misura");return;
        }
        Rislo.Capture.Verify();
        bool elevate=!Rislo.Capture.HasTraceRole();
        string consent=elevate?"Windows chiederà il consenso per PresentMon. Verifica Intel Corporation. Torna in gioco entro 10 s dal consenso.":"Torna in gioco entro 10 secondi.";
        ShowStep("Un minuto durante la guida","Usa una speciale offline con generazione fotogrammi disattivata. Guida senza cambiare finestra o aprire menu. "+consent,
            "Salva il CSV sul PC. Nessuna modifica al gioco. La cadenza Present non dimostra i fotogrammi visualizzati. Pilot resta minimizzato.",
            "Confermo e avvio la misura",()=>DriveNow(elevate),"Indietro",Dashboard);
    }
    async void DriveNow(bool elevate){
        if(busy)return;
        busy=true;
        driveReport="";lastDrive="Misura in corso";
        try{
            using(var game=Rislo.Capture.Find()){
                if(game==null)throw new IOException("ACR non rilevato.");
                int pid=game.Id;
                string dir=Path.Combine(engine.Vault,"Guida",Guid.NewGuid().ToString("N"));
                Engine.SafeFolder(dir);
                string file=Path.Combine(dir,"present.csv");
                WindowState=FormWindowState.Minimized;
                Text=tray.Text="ACR Pilot • misura in corso";
                if(!elevate)await Task.Delay(10000);
                if(game.HasExited||(!elevate&&!IsGameFront(pid)))throw new IOException("ACR non è in primo piano.");
                var before=engine.Inspect();
                var power=SystemInformation.PowerStatus.PowerLineStatus;
                string field=TrackProbe.Read();
                long count=events.Count;
                bool stable=events.Active,powered=power!=PowerLineStatus.Unknown,same=field!=null;
                var task=Task.Run(()=>Rislo.Capture.RunCadence(pid,file,()=>!game.HasExited&&IsGameFront(pid),elevate));
                while(!task.IsCompleted){
                    await Task.WhenAny(task,Task.Delay(2000));
                    if(task.IsCompleted)break;
                    string seen=TrackProbe.Read();
                    same &= seen==field;
                    powered &= power==SystemInformation.PowerStatus.PowerLineStatus;
                    stable &= events.Active && count==events.Count;
                    watcher.Observe(!game.HasExited,seen,engine.Inspect(),DateTime.UtcNow);
                }
                Sample sample=await task;
                if(game.HasExited||!sample.Intact())throw new IOException("Gioco chiuso o CSV alterato.");
                var after=engine.Inspect();
                same &= field==TrackProbe.Read();
                powered &= power==SystemInformation.PowerStatus.PowerLineStatus;
                stable &= events.Active&&count==events.Count;
                bool unchanged=before.HashNow!=null&&before.HashNow==after.HashNow;
                string advice=Drive.Advice(sample,stable,same,powered,unchanged);
                lastDrive=string.Format("{0:F1} Present/s • P99 {1:F1} ms • {2}",sample.Avg,sample.P99,advice);
                driveReport=DateTime.UtcNow.ToString("u")+" | "+(field??"ID ignoto")+" | "+sample.Frames+" intervalli | "+sample.Seconds.ToString("F2")+" s | scarti e FPS visualizzati n.d. | INI iniziale "+before.HashNow+" | finale "+after.HashNow+" | CSV SHA-256 "+sample.Digest+
                   "\r\nControlli • alimentazione stabile "+powered+" | stesso ID osservato "+same+" | monitor senza eventi "+stable+" | INI identico "+unchanged+" | FG off dichiarato. Nessuna prova del guadagno.";
                File.WriteAllText(Path.Combine(dir,"esito.txt"),lastDrive+"\r\n"+driveReport);
            }
        }catch(Exception e){
            lastDrive="Misura non convalidata • vedi Copia stato";
            driveReport=e is IOException?e.Message:"Controlla il consenso, il primo piano e i permessi di cattura.";
        }finally{
            busy=false;Try(Dashboard);
        }
    }
}
}
