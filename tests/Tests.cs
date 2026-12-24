using Rislo;
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
class Tests{
 static int n;
 static void Check(bool test,string name){if(!test)throw new Exception(name);Console.WriteLine("OK "+(++n)+"  "+name);}
 static void Reject(Action a,string label){try{a();}catch{Check(true,label);return;}throw new Exception("accepted "+label);}
 static string Raw(int id,int ms,string name="acr.exe"){
   string header="Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped,TimeInSeconds,msInPresentAPI,msBetweenPresents\r\n";
   string pre=name+","+id+",0x000000000132AEFF,DXGI,0,0,0,";
   var s=new StringBuilder(header);for(int i=0;i<=60000/ms;i++)s.Append(pre+(i*ms/1000.0).ToString("F6",CultureInfo.InvariantCulture)+",0.03,"+(i==0?"NA":ms.ToString())+"\r\n");return s.ToString();
 }
 static Series Create(double a,double b){
   var s=new Series();int i=0;
   foreach(char c in Series.Order){double x=c=='A'?a:b;s.Add(new Sample{Digest=(++i).ToString(),Tag=c.ToString(),App="acr.exe",Ini=c.ToString(),Avg=x,Low=x*.8,P99=1000/x});}return s;
 }
 public static void Main(){
   var root=Path.Combine(Path.GetTempPath(),"QA [test] "+Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(root);
   try{
    bool running=false;var e=new Engine(root,()=>running);
    string file=e.FileName;Directory.CreateDirectory(Path.GetDirectoryName(file));
    string text="; è\r\n[ScalabilityGroups]\r\nsg.TextureQuality=0\r\nsg.ResolutionQuality=80.000000\r\n[/Script/Engine.GameUserSettings]\r\nResolutionSizeX=1280\r\nResolutionSizeY=850\r\n";
    Action<string> write=x=>File.WriteAllText(file,x,new UTF8Encoding(true));
    Reject(()=>e.Plan(Engine.Texture),"missing configuration");
    foreach(var enc in new Encoding[]{new UTF8Encoding(false),new UTF8Encoding(true),new UnicodeEncoding(false,true)}){
       File.WriteAllText(file,text,enc);var original=File.ReadAllBytes(file);
       var t=e.Plan(Engine.Texture);Check(t.Size=="1280 × 850"&&t.From=="0"&&t.To=="1"&&!t.Active,"preserve reported 850, "+enc.WebName);
       e.Commit(t);Check(File.ReadAllText(file)==text.Replace("TextureQuality=0","TextureQuality=1"),"only texture changes");
       var r=e.Plan(Engine.Texture);Check(r.Active&&File.Exists(r.Backup),"backup and state recovered"); e.Commit(r);
       Check(original.SequenceEqual(File.ReadAllBytes(file)),"exact rollback "+enc.WebName);
    }
    write(text);var stale=e.Plan(Engine.Texture);write(text+";other");
    Reject(()=>e.Commit(stale),"concurrent write before commit");
    Check(File.ReadAllText(file).EndsWith("other"),"existing change preserved");
    running=true;Reject(()=>e.Plan(Engine.Scale),"game running");running=false;
    write(text);var s=e.Plan(Engine.Scale);Check(s.To=="75.000000","scale decreases by five");
    e.Commit(s);File.AppendAllText(file,";NEW");var rev=e.Plan(Engine.Scale);Check(rev.OtherEdits,"detect external change");e.Commit(rev);
    Check(File.ReadAllText(file)==text+";NEW","rollback preserves unrelated data");
    write(text);e.Commit(e.Plan(Engine.Texture));var rev2=e.Plan(Engine.Texture);
    write(text.Replace("TextureQuality=0","TextureQuality=2"));Reject(()=>e.Plan(Engine.Texture),"conflicting key");
    write(text);var reset=e.Plan(Engine.Texture);Check(reset.Same,"game restored original");e.Commit(reset);
    foreach(var x in new[]{"-1","false","3","2","0.1","0 ;comment","", "0\r\nSG.TextureQuality=1","0\r\n[ScalabilityGroups]"}){
      write(text.Replace("TextureQuality=0","TextureQuality="+x));Reject(()=>e.Plan(Engine.Texture),"unexpected value or duplicate "+(x==""?"(empty)":x).Replace("\r\n"," / "));
    }
    write(text.Replace("ScalabilityGroups","Other"));Reject(()=>e.Plan(Engine.Texture),"wrong group");
    write(text.Replace("80.000000","48"));Reject(()=>e.Plan(Engine.Scale),"low scale");
    write(text);e.Commit(e.Plan(Engine.Texture));var corrupt=e.Plan(Engine.Texture);File.AppendAllText(corrupt.Backup,"damage");Reject(()=>e.Commit(corrupt),"corrupted backup");
    Check(File.ReadAllText(file).Contains("TextureQuality=1"),"damage does not propagate");
    string csv=Path.Combine(root,"test.csv");
    Func<string,Sample> read=x=>{File.WriteAllText(csv,x);return Sample.Read(csv,32);};
    string valid=Raw(32,20);
    foreach(string culture in new[]{"it-IT","en-US"}){
      CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(culture);
      var m=read(valid);Check(m.Avg==50&&m.Low==50&&m.P99==20&&m.Frames==3000&&m.Long==0&&m.Seconds==60,"v1 "+culture);
    }
    var a=valid.TrimEnd().Split('\n');for(int i=1;i<=3000;i++){
      var row=a[i+1].Split(',');row[7]=((i+Math.Min(i,30))*.02).ToString("F6",CultureInfo.InvariantCulture);
      if(i<=30)row[9]="40\r";a[i+1]=string.Join(",",row);
    }
    var z=read(string.Join("\n",a));Check(z.Low==25&&z.P99==20&&z.Long==1,"tail exact 1 percent");
    Reject(()=>read(valid.Replace("acr.exe","malformed")),"other process");
    Reject(()=>read(Raw(33,20)),"wrong PID");
    Reject(()=>read(valid.Substring(0,2000)),"too short");
    Reject(()=>read(valid+"acr.exe,32,0xF,DXGI,0,0,0,2,0.03,20\r\n"),"swapchain changed");
    foreach(string val in new[]{"NaN","-1","Infinity","0","10001","NA"})Reject(()=>read(valid.Replace(",0.03,20\r\n",",0.03,"+val+"\r\n")),"bad time "+val);
    var test=new Series();string d;
    Reject(()=>test.Decide(0,out d),"partial series");
    Reject(()=>test.Add(new Sample{Tag="B"}),"wrong order");
    test.Add(new Sample{Tag="A",Digest="1",Ini="A"});
    Reject(()=>test.Add(new Sample{Tag="B",Digest="1"}),"duplicate");
    test.Add(new Sample{Tag="B",Digest="2",Ini="B"});
    Reject(()=>test.Add(new Sample{Tag="B",Digest="3",Ini="C"}),"config mismatch");
    Check(Create(40,50).Decide(1,out d).StartsWith("B promettente"),"consistent improvement");
    Check(Create(50,40).Decide(1,out d).StartsWith("Meglio A"),"regression");
    Check(Create(50,50).Decide(1,out d).Contains("non dimostrato"),"tie");
    Check(Create(50,50).Decide(0,out d).Contains("grafica"),"visual only");
    Check(Create(40,50).Decide(2,out d).StartsWith("Preferisci A"),"perceived regression");
    var noisy=Create(50,60);noisy.Items[0].Avg=30;
    Check(noisy.Decide(0,out d).Contains("incerto"),"dispersion");
    var mixed=Create(40,50);foreach(var x in mixed.Items.Where(q=>q.Tag=="B"))x.P99=40;
    Check(mixed.Decide(0,out d).StartsWith("Meglio A"),"tradeoff P99");
    string arg=Capture.Args(200,csv);Check(arg.Contains("--timed 60 ")&&arg.Contains("--process_id 200 ")&&arg.Contains("--v1_metrics")&&!arg.Contains("restart_as_admin"),"PM arguments");
    var pm=Capture.Verify();Check(File.Exists(pm),"PM verified");
    Reject(()=>Capture.Args(4,"path\"x"),"invalid path");
    // Serie completa riprodotta con file reali temporanei e dati sintetici.
    var sim=new Engine(Path.Combine(root,"session"),()=>false);Directory.CreateDirectory(Path.GetDirectoryName(sim.FileName));
    File.WriteAllText(sim.FileName,text);var series=new Series();string prev="A";
    for(int i=0;i<6;i++){
      string next=series.Next;
      if(next!=prev){var trial=sim.Plan(Engine.Texture);sim.Commit(trial);prev=next;}
      Check(File.ReadAllText(sim.FileName).Contains("sg.TextureQuality="+(next=="A"?0:1)),"ABBAAB step "+(i+1));
      var item=read(Raw(32,next=="A"?20:16).Replace("0x000000000132AEFF","0x000000000132AEF"+i));
      item.Ini=sim.LiveHash();item.Tag=next;series.Add(item);
    }
    string outcome=series.Decide(1,out d);
    Check(outcome.Contains("promettente"),"end to end evaluation");
    File.WriteAllText("synthetic.json",JsonResult.Render(series,"test \"è\"\r\n",1,outcome,false));
    sim.Commit(sim.Plan(Engine.Texture));Check(File.ReadAllText(sim.FileName)==text,"end to end rollback");

    Reject(()=>read(valid.Replace("DXGI,0,0,0,","DXGI,0,0,1,")),"all dropped");
    Reject(()=>read(valid.Replace("Dropped","Unknown")),"missing dropped");
    Reject(()=>read(valid.Replace("DXGI,0,0,0,","DXGI,0,0,2,")),"invalid dropped");
    Reject(()=>read(valid.Replace(",0.020000,",",0.010000,")),"inconsistent time");
    var part=read(valid.Replace("DXGI,0,0,0,0.","DXGI,0,0,1,0."));
    Check(part.Dropped>1&&part.Dropped<2,"partial drops percentage");
    var dr=Create(40,50);dr.Items[1].Dropped=part.Dropped;Check(dr.Decide(1,out d).Contains("incerto"),"drop veto");
    Check(Create(100,103).Decide(1,out d).Contains("non dimostrato"),"strict 3 percent");
    Check(Create(100,103.1).Decide(1,out d).Contains("promettente"),"above 3 percent");
    Check(part.Intact(),"CSV match");File.Move(csv,csv+".copy");Check(!part.Intact(),"reject renamed trace");
    var dev=new Engine(Path.Combine(root,"dashboard"),()=>running);
    Check(dev.Inspect().HashNow==null&&!Directory.Exists(dev.Vault),"read only if absent");
    Directory.CreateDirectory(Path.GetDirectoryName(dev.FileName));
    File.WriteAllText(dev.FileName,text);
    var initial=dev.Inspect();
    Check(initial.TextureNow=="0"&&initial.ScaleNow=="80"&&initial.Size=="1280 × 850"&&!Directory.Exists(dev.Vault),"no session snapshot");
    Check(initial.Compare(dev.Inspect()).Contains("identico"),"unchanged map");
    dev.Commit(dev.Plan(Engine.Texture));
    running=true;var b=dev.Inspect();
    Check(b.State.Contains("Ora B")&&b.Compare(initial).Contains("0 → 1")&&b.Active,"read B while playing");
    string folder=Path.Combine(dev.Vault,"Misure","20261223-084311-0123abcd");
    Directory.CreateDirectory(folder);
    string log=Path.Combine(folder,"registro.txt");
    File.WriteAllText(log,"time  ACR 0.2 | test | assistito | ordine ABBAAB | FG off dichiarato\r\ntime  Cambio B "+b.HashNow+"\r\n");
    Check(dev.Inspect().History.Contains("file identico")&&dev.Inspect().History.Contains("incompleto"),"0.2 assisted log");
    File.AppendAllText(dev.FileName,"; override");
    var updated=dev.Inspect();
    Check(updated.State.Contains("Ora B")&&updated.Compare(b).Contains("invariate")&&updated.History.Contains("ora diverso"),"unrelated edit");
    File.WriteAllText(dev.FileName,text.Replace("TextureQuality=0","TextureQuality=3"));
    var conflict=dev.Inspect();Check(conflict.Conflict&&conflict.State.Contains("Altro valore 3"),"foreign profile");
    Reject(()=>dev.ArchiveConflict(conflict),"block archive while playing");
    running=false;File.AppendAllText(dev.FileName,"; changed");
    Reject(()=>dev.ArchiveConflict(conflict),"stale archive");
    var latest=dev.Inspect();dev.ArchiveConflict(latest);
    Check(dev.LiveHash()==latest.HashNow&&!dev.Inspect().Active&&Directory.GetFiles(dev.Vault,"archivio-*").Length==1,"archive without writing game");
    File.WriteAllText(log,"time  ACR 0.2 | test | manuale | ordine ABBAAB | FG off dichiarato\r\n");
    File.WriteAllText(Path.Combine(folder,"Risultato.txt"),"test");File.WriteAllText(Path.Combine(folder,"Risultato.json"),"{}");
    Check(dev.Inspect().History.Contains("Manuale")&&dev.Inspect().History.Contains("report presente"),"0.2 manual report presence only");
    Check(e.Inspect().State.Contains("non verificabile"),"damaged backup");
    File.WriteAllText(dev.FileName,text);dev.Commit(dev.Plan(Engine.Scale));
    Check(dev.Inspect().State.Contains("A 80 → B 75")&&dev.Inspect().ScaleNow=="75","scale change");
    File.WriteAllText(dev.FileName,text);Check(dev.Inspect().State.Contains("Ora A"),"returned to A");
    File.WriteAllText(dev.FileName,text+"[ScalabilityGroups]\n");Check(dev.Inspect().State.Contains("incerto"),"ambiguous values");
    Reject(()=>Capture.Verify(root),"missing component");File.WriteAllText(dev.FileName,text.Replace("80.000000","75.000000"));dev.Commit(dev.Plan(Engine.Scale));Check(File.ReadAllText(dev.FileName)==text,"rollback without PresentMon");
    MoreTests.Run(root,text,Check,Reject);
    ChangeTests.Run(Check);DeviceTests.Run(Check);
    var drive=new Sample{Avg=44.9,P99=29};
    Check(Drive.Advice(drive,true,true,true,true).Contains("meno scala"),"single drive below 45");
    for(int missing=0;missing<4;missing++)Check(Drive.Advice(drive,missing!=0,missing!=1,missing!=2,missing!=3).Contains("nessuna proposta"),"reject uncertain drive input "+missing);
    drive.Dropped=1.1;Check(Drive.Advice(drive,true,true,true,true).Contains("nessuna proposta"),"reject noisy drive");
    drive.Dropped=0;drive.Avg=45;Check(Drive.Advice(drive,true,true,true,true).Contains("almeno 45"),"target floor");
    drive.P99=40;Check(Drive.Advice(drive,true,true,true,true).Contains("Picchi"),"spikes at target");
    File.WriteAllText(csv,valid);
    var cadence=Capture.ValidateFile(csv,32,true);
    Check(cadence.CadenceOnly&&double.IsNaN(cadence.Dropped)&&cadence.Avg==50,"DXGI cadence never claims zero drops");
    cadence.Tag="A";Reject(()=>new Series().Add(cadence),"cadence excluded from comparative series");
    Reject(()=>Capture.ValidateFile(csv,32,false),"display field required by comparative mode");
    File.WriteAllText(csv,valid.Replace("msBetweenPresents","msBetweenPresents,msUntilDisplayed").Replace("NA\r\n","NA,0\r\n").Replace(",20\r\n",",20,0\r\n"));
    Check(!Capture.ValidateFile(csv,32,false).CadenceOnly,"display tracking schema accepted");
    Reject(()=>Capture.ValidateFile(csv,32,true),"cadence schema mismatch rejected");
    Check(Capture.Command(1,csv,true).Contains("--no_track_gpu")&&Capture.Command(1,csv,true).Contains("--no_track_display")&&!Capture.Command(1,csv,false).Contains("--no_track_display"),"separate capture modes");
    Console.WriteLine("PASS "+n);
   }finally{Directory.Delete(root,true);}
 }
}
