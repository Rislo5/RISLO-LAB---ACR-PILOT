using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Media;
using Microsoft.Win32;
namespace Rislo {
public sealed partial class Pilot: Form {
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
    [StructLayout(LayoutKind.Sequential)]struct Pad {public uint Packet;public ushort Buttons;public byte L,R;public short X,Y,RX,RY;}
    [DllImport("xinput1_4.dll")]static extern uint XInputGetState(uint index,out Pad state);
    static bool IsGameFront(int pid){uint id; GetWindowThreadProcessId(GetForegroundWindow(),out id);return id==pid;}
    static bool Sticks(){try{Pad p;for(uint i=0;i<4;i++){if(XInputGetState(i,out p)==0&&(p.Buttons&192)==192)return true;}return false;}catch{return false;}}
    static Color Ink=Color.FromArgb(16,39,34),Mint=Color.FromArgb(199,244,106),Paper=Color.FromArgb(244,246,241);
    Engine engine; Trial plan;Series series=new Series();string folder,key=Engine.Texture,expected,profile="A",description,cpu;
    bool manual,busy,started,needUac;int hold=0,armed=0;
    Timer timer=new Timer(){Interval=200};
    Label heading,info,hint,top;
    Button primary,alt,extra,status;
    Engine.Snapshot anchor;
    string marked;
    void CopyText(string data,Button b){
        try{Clipboard.SetText(data);b.Text="Copiato";}catch{MessageBox.Show("Appunti non disponibili. Riprova.");}
    }
    readonly Timer monitor=new Timer{Interval=4000};
    readonly Observer watcher=new Observer();
    readonly NotifyIcon tray=new NotifyIcon{Icon=SystemIcons.Application,Text="ACR Pilot"};
    string lastAction="",lastNotification="";
    void Quick(string setting){
        Trial t;
        try{t=engine.Plan(setting);}
        catch(IOException ex){
            ShowStep("Profilo non applicato",ex.Message,"La configurazione del gioco è rimasta invariata.",
                     "Torna al controllo",Dashboard,setting==Engine.Scale?"Verifica texture":"Verifica scala",
                     ()=>Quick(setting==Engine.Scale?Engine.Texture:Engine.Scale));
            return;
        }
        if(t.Active){Dashboard();return;}
        string explanation=setting==Engine.Scale?"Scala di rendering ridotta di cinque punti. L’immagine può risultare meno nitida.":"Texture più dettagliate. Il carico può aumentare.";
        ShowStep("Conferma una sola modifica",t.Diff+"\n"+explanation,
          "Il file originale sarà salvato. Il profilo resta sul disco per tutte le mappe finché non viene cambiato. Controlla il menu di ACR.",
          "Applica e verifica",()=>{
              string result=engine.Commit(t);
              var read=engine.Inspect();
              if(read.HashNow!=t.After||read.ExpectedHash!=t.After)throw new IOException("Scrittura da ricontrollare. Aggiorna lo stato.");
              lastAction=DateTime.UtcNow.ToString("u")+" "+t.Diff+" | "+result;
              Dashboard();
          },"Annulla",Dashboard,setting==Engine.Scale?"Proponi texture":"Proponi fluidità",()=>Quick(setting==Engine.Scale?Engine.Texture:Engine.Scale));
    }
    void Options(){
        monitor.Stop();
        var s=engine.Inspect();
        if(s.Conflict){
            if(Engine.Playing()){MessageBox.Show("Chiudi ACR e aggiorna.");Dashboard();return;}
            if(MessageBox.Show("La voce è diversa sia da A sia da B. Archiviare il backup senza toccare il gioco? La copia resterà sul PC, ma il ripristino automatico della prova non sarà più disponibile.","Archivia prova",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)engine.ArchiveConflict(s);
            Dashboard();return;
        }
        Home();
    }
    void Dashboard(){RefreshPanel(false);}
    void RefreshPanel(bool copy){
        started=false;manual=false;plan=null;events.EnsureWatching();
        var s=engine.Inspect();
        bool playing=Engine.Playing();
        string pm=Rislo.Capture.Running();
        var now=DateTime.UtcNow;
        watcher.Observe(playing,playing?TrackProbe.Read():null,s,now);
        string id=playing?(watcher.Current??"non confermato"):"gioco non rilevato";
        string check=watcher.DisplayCheck(s,anchor);
        string display=id.Length>43?id.Substring(0,40)+"…":id;
        string title=playing?"ACR aperto • controllo attivo":"ACR non rilevato • controllo attivo";
        string use=DeviceInfo.Usage();
        string details="ACR Pilot 0.4.0-rc3 | "+now.ToString("u")+"\r\n"+title+"\r\n"+s.Values+"\r\n"+s.State+"\r\nStorico • "+s.Receipt+
          "\r\nSHA-256 ora "+(s.HashNow??"n.d.")+"\r\nSHA-256 A "+(s.PriorHash??"n.d.")+"\r\nSHA-256 B previsto "+(s.ExpectedHash??"n.d.")+
          "\r\nID telemetrico indicativo, anche condiviso • "+id+"\r\nCambi ID nella sessione attiva "+watcher.Switches+"\r\n"+(watcher.LastCompleted??(watcher.Transition==null?"Nessuna transizione confermata.":"Al cambio (storico) "+watcher.Transition))+
          "\r\n"+check+"\r\n"+(anchor==null?"":"Riferimento manuale "+marked+" "+anchor.Values+"\r\n")+
          "PresentMon "+(pm==""?"non rilevato":"PID "+pm)+"\r\nUltimo confronto facoltativo | "+s.History+
          "\r\n"+lastAction+"\r\nUltimi eventi in memoria\r\n"+watcher.Timeline+
          "\r\nCampioni ogni 4 s in dashboard. ID anche condivisi. Resa e origine mod non verificate."+
          "\r\n"+events.Report+"\r\nSegnalazioni manuali di questa apertura "+marks+" | ultima "+lastMark+
          "\r\n"+DeviceInfo.Read()+"\r\n"+use+"\r\n"+lastDrive+"\r\n"+driveReport;
        if(!s.Conflict&&!s.State.Contains("Ora A"))lastNotification="";
        string label=playing?"Minimizza e continua il controllo":s.Active?"Controlla ripristino o conflitto":"Profilo rapido • fluidità o dettaglio";
        Action go=playing?(Action)(()=>WindowState=FormWindowState.Minimized):s.Active?(Action)Options:()=>Quick(Engine.Scale);
        ShowStep(title,s.Values+"\n"+s.State+"\n"+"Storico • "+s.Receipt,
          "ID • "+display+"   |   Cambi ID "+watcher.Switches+"\n"+check+"\n"+DateTime.Now.ToString("HH:mm:ss")+"  •  "+(pm==""?"PresentMon non rilevato":"PresentMon PID "+pm)+"  •  Profilo comune alle mappe",
          label,go,anchor==null?"Salva riferimento":"Sostituisci riferimento",()=>{
              var fresh=engine.Inspect();
              if(fresh.HashNow==null){MessageBox.Show("INI non disponibile.");return;}
              anchor=fresh;marked=DateTime.UtcNow.ToString("u");Dashboard();
          },s.Active?"Aggiorna stato":"Confronto facoltativo",s.Active?(Action)Dashboard:Options);
        status.Text="Copia stato";status.Visible=true;status.BringToFront();status.Tag=(Action)(()=>RefreshPanel(true));
        Text="ACR Pilot • controllo attivo";
        tray.Text=playing?"ACR Pilot • ACR aperto • verifica ogni 4 s":"ACR Pilot • in attesa di ACR";
        if(s.Active && s.HashNow!=null && s.ExpectedHash!=null && (s.Conflict||s.State.Contains("Ora A")) && lastNotification!=s.HashNow){
            lastNotification=s.HashNow;
            tray.ShowBalloonTip(4000,"ACR Pilot","Il valore salvato non coincide con B. Nessuna riscrittura automatica.",ToolTipIcon.Warning);
        }
        live.Text=events.Status+"   |   "+use+"\n"+lastDrive;
        drive.Text=playing?"Misura 60 s in guida":"PC e ultima misura";
        mark.Text="Segna cambio mappa ("+marks+")";
        mark.Visible=playing;drive.Visible=live.Visible=true;
        monitor.Start();
        if(copy)CopyText(details,status);
    }
    Action first,second,third;
    Sample pending;
    PowerLineStatus startPower;
    string storage,summary;
    string ReportDevice(){return cpu+" | "+(plan==null?"valori indicati dal giocatore":plan.Size)+" | "+(SystemInformation.PowerStatus.PowerLineStatus.ToString());}
    public Pilot(){
        Text="RISLO LAB   /   Assetto Corsa Rally";BackColor=Paper;ForeColor=Ink;AutoScaleMode=AutoScaleMode.None;
        Font=new Font("Segoe UI",11);StartPosition=FormStartPosition.CenterScreen;
        var area=Screen.PrimaryScreen.WorkingArea;
        ClientSize=new Size(Math.Min(694,area.Width-32),Math.Min(530,area.Height-56));AutoScroll=true;AutoScrollMinSize=new Size(694,530);
        top=L(0,0,694,48,11,true);top.BackColor=Ink;top.ForeColor=Mint;
        heading=L(22,52,650,51,19,true);info=L(24,105,642,88,12,false);
        hint=L(24,197,642,79,10,false);hint.ForeColor=Color.FromArgb(60,85,76);
        primary=B(24,282,646,54,true);alt=B(24,346,316,46,false);extra=B(352,346,318,46,false);
        status=B(514,5,157,38,false);status.Click+=(s,e)=>Try(status.Tag as Action);
        live=L(24,396,646,68,10,false);
        drive=B(24,469,316,44,false);mark=B(352,469,318,44,false);
        drive.Click+=(s,e)=>Try(DrivePrompt);mark.Click+=(s,e)=>Try(MarkStage);
        primary.Click+=(s,e)=>Try(first);alt.Click+=(s,e)=>Try(second);extra.Click+=(s,e)=>Try(third);
        timer.Tick+=(s,e)=>Poll();FormClosing+=(s,e)=>{if(busy){e.Cancel=true;return;}if(started&&series.Items.Count<6&&MessageBox.Show("Interrompere il confronto? I dati restano sul PC. In modalità assistita puoi ripristinare A riaprendo l’app a gioco chiuso. In manuale usa il menu del gioco.","Interrompi",MessageBoxButtons.YesNo)!=DialogResult.Yes)e.Cancel=true;};
        storage=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        engine=new Engine(storage,Engine.Playing);events=new ChangeLog(engine.FileName);
        cpu="CPU non rilevata";
        try{cpu=(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",null) as string??cpu).Trim();}catch{}
        monitor.Tick+=(s,e)=>Try(Dashboard);
        tray.DoubleClick+=(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();};
        tray.Visible=true;
        FormClosed+=(s,e)=>{events.Dispose();monitor.Dispose();timer.Dispose();tray.Visible=false;tray.Dispose();};
        Try(Dashboard);
    }
    Label L(int x,int y,int w,int h,float size,bool bold){
        var a=new Label{Bounds=new Rectangle(x,y,w,h),TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),UseMnemonic=false};Controls.Add(a);return a;
    }
    Button B(int x,int y,int w,int h,bool main){
        var b=new Button{Bounds=new Rectangle(x,y,w,h),BackColor=main?Mint:Color.White,ForeColor=Ink,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",main?12:10,FontStyle.Bold),UseMnemonic=false};
        b.FlatAppearance.BorderSize=0;Controls.Add(b);return b;
    }
    void ShowStep(string title,string body,string foot,string one,Action a,string two="",Action b=null,string three="",Action c=null){
        drive.Visible=mark.Visible=live.Visible=false;monitor.Stop();timer.Stop();tray.Text="ACR Pilot • verifica periodica sospesa";Text="ACR Pilot • procedura guidata";status.Visible=false;status.Tag=null;armed=hold=0;top.Text="      RISLO LAB      /      ACR    0.4.0-rc3                       "+(started?("PROVE VALIDE     "+series.Items.Count+" / 6"):"WINDOWS 11");
        heading.Text=title;info.Text=body;hint.Text=foot;
        primary.Text=one;first=a;primary.Enabled=a!=null;alt.Text=two;second=b;alt.Visible=b!=null;extra.Text=three;third=c;extra.Visible=c!=null;
    }
    void Try(Action a){
        if(a==null||busy)return;
        try{a();}catch(Exception ex){Error(ex);}
    }
    void Error(Exception ex){
        timer.Stop();
        string txt=ex.Message;if(txt.Length>165)txt=txt.Substring(0,162)+"…";
        ShowStep("Verifica lo stato",txt,"Non disattivare le protezioni di Windows. Le prove incomplete non entrano nel confronto.",
          started?"Riprova":"Aggiorna",started?(Action)Next:Dashboard,
          "Interrompi e verifica",Recovery,"Chiudi",Close);
    }
    void Recovery(){

        if(started&&series.Items.Count<6&&MessageBox.Show("Interrompere il confronto? Per ripartire servirà una nuova serie. I dati restano sul PC.","Conferma",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        started=false;series=new Series();pending=null;Dashboard();
    }
    void Home(){

        if(engine.Inspect().Active && Engine.Playing()){MessageBox.Show("Chiudi il gioco e aggiorna per verificare il ripristino.");Dashboard();return;}
        if(Engine.Playing()){
            if(Directory.Exists(engine.Vault)&&Directory.GetFiles(engine.Vault,"test-*.ini").Length>0){
                ShowStep("Prova precedente","Chiudi ACR per controllare la prova attiva e ripristinare il valore iniziale.","Le copie restano sul PC.","Stato",Dashboard);return;}
            ShowStep("ACR è già aperto","Puoi completare il confronto senza riavvii. Cambia una sola voce dal menu quando te lo chiederò.",
             "Profilo B • "+(key==Engine.Texture?"Texture Quality +1 livello":"Scala di rendering −5 punti")+". Per la prova assistita chiudi ACR e riapri il confronto.",
             "Continua senza riavvii",ManualSetup,"Cambia obiettivo",Toggle,"Stato",Dashboard);return;}
        manual=false;
        try{plan=engine.Plan(key);}
        catch(IOException ex){
            if(Directory.Exists(engine.Vault)&&Directory.GetFiles(engine.Vault,"test-*.ini").Length>0)throw;
            manual=true;plan=null;description=key==Engine.Texture?"Texture Quality +1 livello":"Scala di rendering −5 punti";
            ShowStep("Regolazione dal menu",ex.Message+" La misura resta automatica.","B • "+description+". Se non disponibile, cambia obiettivo. Nessuna scrittura sul gioco in questa modalità.","Inizia dal profilo attuale",BeginSeries,"Cambia obiettivo",Toggle,"Stato",Dashboard);return;
        }
        if(plan.Active){
            ShowStep("Prova precedente rilevata",plan.Same?"La voce è già al valore iniziale. Puoi archiviare la prova.":"Ripristino proposto   "+plan.Diff,
             "Verrà controllata solo la voce in prova. Le altre modifiche saranno conservate.",plan.Same?"Archivia prova":"Ripristina il valore iniziale",Restore,"Stato",Dashboard,"Lascia così e chiudi",Close);return;
        }
        description=plan.Diff;
        ShowStep(key==Engine.Texture?"Più dettaglio sulla strada":"Riduci il carico grafico",
           "A   Impostazioni attuali, "+plan.Size+"\nB   "+description+"    ·    una sola variazione",
           cpu+"\nSei passaggi da 60 s. Il backup precede ogni modifica. Il gioco può ignorare i valori Unreal, controllali nel menu.",
           "Prepara il confronto",BeginSeries,key==Engine.Texture?"Preferisco più fluidità":"Preferisco più dettaglio",Toggle,"Senza riavvii",ManualSetup);
    }
    void ManualSetup(){
        manual=true;plan=null;
        description=key==Engine.Texture?"Texture Quality +1 livello":"Scala di rendering −5 punti";
        BeginSeries();
    }
    void Toggle(){key=key==Engine.Texture?Engine.Scale:Engine.Texture;Home();}
    void Restore(){
        if(Engine.Playing())throw new IOException("Chiudi ACR prima di ripristinare.");
        var t=engine.Plan(key);if(!t.Active)throw new IOException("Nessuna prova attiva.");
        if(plan!=null&&plan.Active&&(plan.Before!=t.Before||plan.Backup!=t.Backup||plan.Key!=t.Key||plan.FullHash!=t.FullHash))throw new IOException("Configurazione cambiata. Aggiorna la schermata.");
        string result=engine.Commit(t);lastAction=DateTime.UtcNow.ToString("u")+" "+t.Diff+" | "+result;started=false;series=new Series();pending=null;
        ShowStep("Controllo completato",result,"Le copie restano in %LOCALAPPDATA%\\RISLO-LAB\\ACR-Quick-02.","Chiudi",Close,"Verifica stato",Dashboard);
    }
    void BeginSeries(){
        ShowStep("Prima di partire","Usa la stessa speciale offline, auto, visuale, meteo e alimentazione. Disattiva la generazione dei fotogrammi nel gioco e nel driver prima della serie.",
         (manual?"Segna il valore iniziale. B • "+description+". ":"") +"Fai un passaggio di riscaldamento per profilo. Ordine A B B A A B. L3 + R3 attivano la misura.",
         "Confermo le condizioni e inizio",Start,"Indietro",Dashboard);
    }
    void Start(){
        Rislo.Capture.Verify();
        needUac=!Rislo.Capture.HasTraceRole();
        if(needUac){
            ShowStep("Permesso per le misure","Questo account potrebbe richiedere il consenso Windows per Intel PresentMon a ogni passaggio. Verifica che Windows indichi Intel Corporation.",
              "Dopo la conferma torna ad ACR entro 10 s. Attendi il segnale prima di guidare. L’app e il gioco restano senza elevazione.",
              "Consenti la richiesta per PresentMon",StartReady,"Annulla",Dashboard,"Riprova accesso",Start);return;
        }
        StartReady();
    }
    void StartReady(){
        if(!manual){var p=engine.Plan(key);if(p.Active||p.Before!=plan.Before)throw new IOException("Le impostazioni sono cambiate. Aggiorna prima del test.");expected=p.Before;}
        startPower=SystemInformation.PowerStatus.PowerLineStatus;
        folder=Path.Combine(engine.Vault,"Misure",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Engine.SafeFolder(folder);
        series=new Series();profile="A";started=true;pending=null;
        Record("ACR 0.4.0-rc3 | "+ReportDevice()+" | "+description+" | "+(manual?"manuale":"assistito")+" | ordine ABBAAB | FG off dichiarato | PM "+Rislo.Capture.Pin);
        Next();
    }
    void Record(string line){File.AppendAllText(Path.Combine(folder,"registro.txt"),DateTime.UtcNow.ToString("o")+"  "+line+Environment.NewLine,Encoding.UTF8);}
    void Next(){
        if(series.Items.Count==6){Judge();return;}
        if(pending!=null){Confirm();return;}
        string target=series.Next;
        if(target!=profile){
            if(manual){
                ShowStep("Seleziona il profilo "+target,target=="B"?"Nel menu modifica solo questa voce rispetto ad A. "+description+".":"Rimetti la voce al valore iniziale nel menu di gioco.",
                  "Conferma solo dopo aver verificato il valore nel gioco.","Ho impostato "+target,()=>{profile=target;Record("Profilo dichiarato "+profile);Next();});return;
            }
            if(Engine.Playing()){
                ShowStep("Cambio profilo   "+profile+" → "+target,"Esci da ACR dal suo menu. L’app controllerà il file prima della modifica.","Per evitare conflitti la modifica avviene solo a gioco chiuso.","Ho chiuso il gioco",Next);return;
            }
            var p=engine.Plan(key);
            if(p.Active!=(target=="A")||p.Same||p.Before!=expected)throw new IOException("Configurazione riscritta dal gioco. Interrompi e verifica il ripristino.");
            ShowStep("Passa al profilo "+target,p.Diff,"Backup e verifica SHA-256 automatici. L’app aggiorna una sola voce e richiede a Steam di riaprire ACR.",
            "Applica "+target+" e avvia ACR",()=>{engine.Commit(p);profile=target;expected=p.After;Record("Cambio "+profile+" "+expected);Next();Launch();});return;
        }
        string title="Passaggio "+(series.Items.Count+1)+" di 6   /   "+profile;
        ShowStep(title,"Alla partenza, tieni premuti insieme i due stick per un secondo. Al segnale guida per 60 secondi, senza aprire menu. Al secondo segnale torna qui.",
          needUac?"Dopo il consenso per PresentMon torna ad ACR entro 10 s. Poi attendi il segnale.":"Controlla il profilo nel gioco. Se i due stick non rispondono, usa il pulsante con conto alla rovescia e torna al gioco entro 10 s.",
          Engine.Playing()?"Registra tra 10 secondi":"Avvia Assetto Corsa Rally",StartOrLaunch,
          "Rileva gioco",Next,"Interrompi e verifica",Recovery);
        armed=1;timer.Start();
    }
    void StartOrLaunch(){if(Engine.Playing())Measure(10);else Launch();}
    void Launch(){
        try{Process.Start(new ProcessStartInfo("steam://rungameid/3917090"){UseShellExecute=true});primary.Text="Registra tra 10 secondi";}
        catch{MessageBox.Show("Apri ACR da Steam. Il rilevamento è automatico.");}
    }
    void Poll(){
        if(armed==0||busy)return;
        if(!Sticks()){hold=0;return;}
        if(++hold<6)return;
        hold=0;
        try{using(var game=Rislo.Capture.Find()){if(game!=null&&IsGameFront(game.Id))Measure(2);}}catch(Exception e){Error(e);}
    }
    async void Measure(int countdown){
        if(busy)return;
        busy=true;timer.Stop();armed=0;
        try{
            using(var game=Rislo.Capture.Find()){
                if(game==null)throw new IOException("Avvia ACR da Steam e riprova.");
                int pid=game.Id;
                string file=Path.Combine(folder,profile+"-"+(series.Items.Count+1)+"-"+Guid.NewGuid().ToString("N")+".csv");
                ShowStep("Pronti alla partenza","Torna al gioco. La registrazione inizia tra "+countdown+" secondi.","Guida per un minuto senza cambiare finestra.","In attesa…",null);
                Text="ACR Pilot • Registrazione in preparazione";WindowState=FormWindowState.Minimized;
                await Task.Delay(countdown*1000);
                if(game.HasExited||!IsGameFront(pid))throw new IOException("ACR non è in primo piano. Riporta il gioco sullo schermo.");
                if(startPower!=SystemInformation.PowerStatus.PowerLineStatus)throw new IOException("Ripristina l’alimentazione iniziale.");
                string before=manual?"manuale":engine.LiveHash();
                if(!manual&&before!=expected)throw new IOException("Configurazione cambiata dal gioco. Rileggi il file prima di proseguire.");
                if(!needUac)SystemSounds.Asterisk.Play();
                var supply=SystemInformation.PowerStatus.PowerLineStatus;
                Text="ACR Pilot • Misura da 60 s";var sample=await Task.Run(()=>Rislo.Capture.Run(pid,file,()=>IsGameFront(pid),needUac));
                if(supply!=SystemInformation.PowerStatus.PowerLineStatus||supply!=startPower)throw new IOException("Alimentazione cambiata. Ripristina la condizione iniziale.");
                if(game.HasExited||(!manual&&engine.LiveHash()!=before))throw new IOException("Profilo cambiato durante la prova.");
                sample.Tag=profile;sample.Ini=before;pending=sample;
                Record("Acquisita "+Path.GetFileName(file)+" SHA256 "+sample.Digest+" INI "+before);
                Confirm();
            }
        }catch(Exception e){try{Record("Errore "+e.GetType().Name+" passaggio "+(series.Items.Count+1));}catch{} Error(e);}
        finally{Text="RISLO LAB   /   Assetto Corsa Rally";busy=false;SystemSounds.Exclamation.Play();WindowState=FormWindowState.Normal;Activate();}
    }
    void Confirm(){
        ShowStep("Passaggio registrato","Hai percorso lo stesso tratto con il profilo "+profile+" corretto, senza pause, incidenti o cambi di meteo?",
        "Conserva i rallentamenti reali. Ripeti solo se il percorso o le condizioni erano diversi. Gli FPS restano nascosti fino al giudizio visivo.",
        "Sì, continua",()=>{var chosen=pending;pending=null;series.Add(chosen);Record("Valida "+series.Items.Count);Next();},
        "Condizioni diverse, ripeti",()=>{Record("Esclusa "+pending.Digest+" condizioni diverse");pending=null;Next();});
    }
    void Judge(){ShowStep("Come ti è sembrato B?","Confronta la leggibilità del fondo e delle curve e la risposta dei comandi. Scegli prima di vedere gli FPS.",
        description,"Meglio di A",()=>Finish(0),"Uguale",()=>Finish(1),"Peggio di A",()=>Finish(2));}
    void Finish(int vision){
        foreach(var sample in series.Items){

            if(!sample.Intact())
                throw new IOException("CSV mancante o modificato. Esito bloccato.");
        }
        string line;string decision=series.Decide(vision,out line);
        var report=new StringBuilder("RISLO LAB  /  ACR 0.4.0-rc3   "+DateTime.UtcNow.ToString("u")+"\r\n"+ReportDevice()+"\r\n"+description+"  "+(manual?"manuale":"assistito")+"\r\nB percepito "+new[]{"migliore","uguale","peggiore"}[vision]+"\r\n"+decision+"\r\nMediane A → B   "+line+"\r\n");
        report.AppendLine("Intel PresentMon 2.6.1 x64 "+Rislo.Capture.Pin+" | FG off dichiarato, condizioni confermate");
        foreach(var s in series.Items)report.AppendLine(string.Format("{0}  {1:F2} FPS  1% low {2:F2}  P99 {3:F2} ms  oltre 33,33 ms {4:F2}%  {5:F2} s  N={6}  CSV {7}  INI {8}  Scartati {9:F3}%  {10}",s.Tag,s.Avg,s.Low,s.P99,s.Long,s.Seconds,s.Frames,s.Digest,s.Ini,s.Dropped,Path.GetFileName(s.FilePath)));
        report.AppendLine("Misure Present, non latenza o FPS visualizzati. Tre prove per profilo. Conferma su altra speciale. Soglia per metrica = max(3%, intervallo/mediana di A e B). Oltre 10% di dispersione o oltre 1% scartato in un passaggio, esito tecnico incerto.");
        string json=JsonResult.Render(series,description,vision,decision,manual);
        File.WriteAllText(Path.Combine(folder,"Risultato.json"),json,new UTF8Encoding(false));
        summary=report.ToString();File.WriteAllText(Path.Combine(folder,"Risultato.txt"),summary,Encoding.UTF8);
        ShowStep("Confronto completato",decision+"\n"+line,
            "Mediane A → B. Un P99 più basso è migliore. "+(manual?"Per ripristinare A usa il menu di ACR.":"Ultimo profilo B. Per tornare ad A chiudi ACR e premi Verifica stato."),
            "Copia risultato",()=>{CopyText("ACR Pilot 0.4.0-rc3 | "+description+" | "+(manual?"manuale":"assistito")+"\r\n"+line+"\r\n"+decision+"\r\n"+ReportDevice(),primary);},
            "Verifica stato",Dashboard,"Apri risultati",()=>Process.Start("explorer.exe","\""+folder+"\""));
    }
    [STAThread] public static void Main(){
        using(var user=System.Security.Principal.WindowsIdentity.GetCurrent()){
            if(new System.Security.Principal.WindowsPrincipal(user).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)){
                MessageBox.Show("Apri ACR Pilot con un doppio clic normale, senza privilegi di amministratore.");return;
            }
        }
        using(var gate=new System.Threading.Mutex(false,"RisloACRPilot02")){
            bool acquired;
            try{acquired=gate.WaitOne(0);}catch(System.Threading.AbandonedMutexException){acquired=true;}
            if(!acquired){MessageBox.Show("ACR Pilot è già aperto.");return;}
            try{Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Pilot());}finally{gate.ReleaseMutex();}
        }
    }
}
}
