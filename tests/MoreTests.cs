using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using Rislo;
class MoreTests {
    public static void Run(string root,string text,Action<bool,string> check,Action<Action,string> reject){
        Func<string,byte[]> raw=s=>Encoding.Unicode.GetBytes(s.PadRight(33,'\0'));
        check(TrackProbe.Decode(raw("Monte Carlo"))=="Monte Carlo","track ID decoding");
        foreach(string value in new[]{"","unknown","default","N/A","abc\nx","..\\x","0",new string('a',33)})
            check(TrackProbe.Decode(raw(value))==null,"reject missing or unsafe telemetry");
        check(TrackProbe.Decode(new byte[64])==null,"short telemetry");
        var bad=new byte[66];bad[1]=0xd8;check(TrackProbe.Decode(bad)==null,"invalid UTF16");
        check(TrackProbe.Compose(null,"mod",12000)==null,"no attribution from length alone");
        check(TrackProbe.Compose("Rally","Reverse",2025.4f)=="Rally / Reverse • 2025 m","telemetry display and rounding");
        check(TrackProbe.Compose("Rally","Rally",float.NaN)=="Rally","ignore nonfinite length");
        byte[] signal=new byte[590];
        raw("Valley").CopyTo(signal,134);
        raw("Private Name").CopyTo(signal,200);
        raw("Reverse").CopyTo(signal,524);
        BitConverter.GetBytes(4150.1f).CopyTo(signal,520);
        string record=Path.Combine(root,"synthetic-track");
        File.WriteAllBytes(record,signal);
        using(var map=MemoryMappedFile.CreateFromFile(record,FileMode.Open,null,0,MemoryMappedFileAccess.Read)){
            using(var view=map.CreateViewAccessor(0,590,MemoryMappedFileAccess.Read))
                check(TrackProbe.ReadView(view)=="Valley / Reverse • 4150 m","read-only mapped field isolation");
            using(var view=map.CreateViewAccessor(0,240,MemoryMappedFileAccess.Read))
                check(TrackProbe.ReadView(view)==null,"incomplete mapped layout");
        }
        check(File.ReadAllBytes(record).SequenceEqual(signal),"no telemetry writes");
        var obs=new Observer();var when=DateTime.UtcNow;
        var a=new Engine.Snapshot{HashNow="test1",TextureNow="0",ScaleNow="75"};
        var b=new Engine.Snapshot{HashNow="test2",TextureNow="0",ScaleNow="90"};
        obs.Observe(true,"First",a,when);
        obs.Observe(true,"First",a,when.AddMilliseconds(10));
        check(obs.Current==null,"copy does not force stable sample");
        obs.Observe(true,"First",a,when.AddSeconds(4));check(obs.Current=="First"&&obs.Switches==0,"stable track");
        obs.Observe(true,null,a,when.AddSeconds(8));check(obs.Current==null,"no stale display on loss");
        obs.Observe(true,"Second",b,when.AddSeconds(12));check(obs.Switches==0,"ignore transient ID");
        obs.Observe(true,"Second",b,when.AddSeconds(16));
        check(obs.Switches==1&&obs.Transition.Contains("75 → 90"),"track switch plus config delta");
        obs.Observe(true,"Second",b,when.AddSeconds(20));
        check(obs.Switches==1,"same ID no counter increment");
        obs.Observe(false,null,a,when.AddSeconds(24));check(obs.Last==null&&obs.Current==null,"reset when closed");
        for(int i=0;i<60;i++)obs.Observe(true,null,i%2==0?a:b,when.AddSeconds(40+i));
        check(obs.Timeline.Split('\n').Length==20,"bounded timeline");
        var hw=new Engine(Path.Combine(root,"relaunch"),()=>false);
        Directory.CreateDirectory(Path.GetDirectoryName(hw.FileName));
        File.WriteAllText(hw.FileName,text);
        var plan=hw.Plan(Engine.Scale);hw.Commit(plan);
        var restart=new Engine(Path.Combine(root,"relaunch"),()=>true);
        var s=restart.Inspect();
        check(s.Receipt.StartsWith("B scritto")&&s.ExpectedHash==s.HashNow&&s.PriorHash==plan.Before,"receipt and current hash after restart");
        reject(()=>restart.Plan(Engine.Scale),"no write with game running");
        var fake=s.Backup.Replace("test-S-","test-T-");
        File.Move(s.Backup,fake);
        check(hw.Inspect().State.Contains("non verificabile"),"renamed backup key detected");
        reject(()=>hw.Plan(Engine.Texture),"block recovery after key swap");
        File.Move(fake,s.Backup);
        var receipt=Directory.GetFiles(hw.Vault,"*.receipt").Single();
        File.WriteAllText(receipt,"invalid");
        check(hw.Inspect().Receipt.Contains("senza"),"damaged receipt never accepted");
        File.Delete(receipt);
        check(hw.Inspect().Receipt.Contains("senza"),"missing receipt never accepted");
        string old=Path.Combine(hw.Vault,"test-S-"+s.PriorHash+".ini");
        File.Move(s.Backup,old);
        check(hw.Inspect().Receipt.Contains("precedente")&&hw.Inspect().State.Contains("Ora B"),"legacy status distinguished");
        hw.Commit(hw.Plan(Engine.Scale));check(hw.LiveHash()==s.PriorHash,"legacy rollback");
        string local=Path.Combine(root,"per user");
        var files=Payload.Files();string exe=Install.Deploy(local,files,Payload.Hashes);
        check(File.Exists(exe)&&Engine.Hash(File.ReadAllBytes(exe))==Payload.Hashes[0],"verified application deployed");
        check(Capture.Verify(Path.GetDirectoryName(exe)).EndsWith(".exe"),"verified Intel file deployed");
        check(Directory.GetFiles(Path.GetDirectoryName(exe),"*",SearchOption.AllDirectories).Length==4,"only four product files");
        check(Install.Deploy(local,files,Payload.Hashes)==exe,"idempotent repeat");
        File.AppendAllText(exe,"different");
        reject(()=>Install.Deploy(local,files,Payload.Hashes),"existing changed file blocked");
        check(File.ReadAllBytes(exe).Length>files[0].Length,"unknown changes preserved");
        files[1][200]^=1;string dest=Path.Combine(root,"tamper");
        reject(()=>Install.Deploy(dest,files,Payload.Hashes),"invalid payload rejected");
        check(!Directory.Exists(dest),"no partial deploy of corrupt data");
        reject(()=>Install.Deploy("relative",Payload.Files(),Payload.Hashes),"no relative path");
    }
}
