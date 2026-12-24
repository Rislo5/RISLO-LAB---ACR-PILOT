using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Diagnostics;
namespace Rislo {
public class Trial {
    public string Key, From, To, Before, After, Backup, FullHash, CurrentHash, Size;
    public byte[] Source, Target;
    public bool Active, Same, OtherEdits;
    public string Title { get {return Key=="sg.TextureQuality" ? "Texture" : "Scala di rendering";} }
    public string Diff { get {return Title+"   "+Short(From)+"   →   "+Short(To);} }
    static string Short(string s){return decimal.Parse(s,CultureInfo.InvariantCulture).ToString("0.######",CultureInfo.InvariantCulture);}
}
public sealed class Engine {
    public string LiveHash(){return Hash(Read(FileName));}
    public static void SafeFolder(string path){Check(path);Directory.CreateDirectory(path);Check(path);}
    public const string Texture="sg.TextureQuality", Scale="sg.ResolutionQuality";
    public readonly string FileName, Vault;
    readonly Func<bool> running;
    public Engine(string local, Func<bool> game) {
        if(string.IsNullOrEmpty(local)||!Path.IsPathRooted(local)||local.StartsWith(@"\\"))throw new IOException("Cartella locale non disponibile.");
        FileName=Path.Combine(local,"acr","Saved","Config","Windows","GameUserSettings.ini");
        Vault=Path.Combine(local,"RISLO-LAB","ACR-Quick-02");
        running=game;
    }
    public static bool Playing(){
        foreach(string app in new[]{"acr","acr-Win64-Shipping"}) {
            var procs=Process.GetProcessesByName(app);
            foreach(var p in procs)p.Dispose();
            if(procs.Length!=0)return true;
        }
        return false;
    }
    void Closed(){if(running())throw new IOException("Chiudi ACR e premi Aggiorna. Il file va modificato a gioco chiuso.");}
    internal static void Check(string file){
        for(string p=Path.GetFullPath(file);p!=null;){
            try {if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Collegamento nel percorso. Usa il menu del gioco.");}
            catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
            var up=Directory.GetParent(p);p=up==null?null:up.FullName;
        }
    }
    static byte[] Read(string file,bool passive=false){
        Check(file);
        using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,passive?(FileShare.ReadWrite|FileShare.Delete):FileShare.Read)){
            if(f.Length<4||f.Length>2097152)throw new IOException("File vuoto o troppo grande.");
            using(var br=new BinaryReader(f)){int n=(int)f.Length;var b=br.ReadBytes(n);if(b.Length!=n)throw new IOException("Lettura incompleta.");return b;}
        }
    }
    public static string Hash(byte[] data){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(data)).Replace("-","");
    }
    static void SaveNew(string path,byte[] b){
        Check(path);
        using(var fs=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){fs.Write(b,0,b.Length);fs.Flush(true);}
        if(!Read(path).SequenceEqual(b))throw new IOException("Copia di sicurezza non verificata.");
    }
    sealed class Ini {
        readonly Encoding enc;
        readonly string raw;
        public Ini(byte[] b){
            enc=b[0]==255&&b[1]==254?(Encoding)new UnicodeEncoding(false,false,true):new UTF8Encoding(false,true);
            raw=enc.GetString(b);
            if(raw.IndexOf('\0')!=-1||!b.SequenceEqual(enc.GetBytes(raw)))throw new IOException("Codifica non supportata.");
        }
        public string Size(){
            var x=Regex.Matches(raw,@"(?im)^[ \t]*ResolutionSizeX[ \t]*=[ \t]*(\d{3,5})[ \t]*\r?$");
            var y=Regex.Matches(raw,@"(?im)^[ \t]*ResolutionSizeY[ \t]*=[ \t]*(\d{3,5})[ \t]*\r?$");
            return x.Count==1&&y.Count==1?x[0].Groups[1].Value+" × "+y[0].Groups[1].Value:"da verificare nel gioco";
        }
        public Group Value(string key){
            if(key!=Texture&&key!=Scale)throw new IOException("Obiettivo non previsto.");
            string pat=@"(?im)^[\uFEFF \t]*[+.!-]?"+Regex.Escape(key)+@"[ \t]*=";
            var hits=Regex.Matches(raw,pat);
            if(hits.Count!=1)throw new IOException("Voce assente o duplicata. Usa il menu del gioco.");
            var headings=Regex.Matches(raw,@"(?m)^[\uFEFF \t]*\[[^\r\n]*");
            int count=0;bool ok=false;
            foreach(Match m in headings){
                bool isGroup=Regex.IsMatch(m.Value,@"(?i)^[\uFEFF \t]*\[ScalabilityGroups\][ \t]*$");
                if(isGroup)count++;
                if(m.Index<hits[0].Index)ok=isGroup;
            }
            var val=Regex.Match(raw,@"(?im)^[ \t]*"+Regex.Escape(key)+@"[ \t]*=[ \t]*([0-9]{1,3}(?:\.[0-9]{1,6})?)[ \t]*\r?$");
            if(count!=1||!ok||!val.Success||val.Index!=hits[0].Index)throw new IOException("Formato inatteso. Regola la voce dal gioco.");
            return val.Groups[1];
        }
        public byte[] Change(Group g,string to){return enc.GetBytes(raw.Substring(0,g.Index)+to+raw.Substring(g.Index+g.Length));}
    }
    static string Next(string key,string was){
        if(key==Texture){
            if(was!="0"&&was!="1")throw new IOException("Le texture non sono ai livelli 0 o 1. Nessun aumento automatico.");
            return was=="0"?"1":"2";
        }
        var n=decimal.Parse(was,CultureInfo.InvariantCulture);
        if(n<55||n>100)throw new IOException("Scala fuori dal campo di prova 55–100. Usa il menu del gioco.");
        return (n-5).ToString(CultureInfo.InvariantCulture);
    }
    string ActiveFile(){
        Check(Vault);
        if(!Directory.Exists(Vault))return null;
        var files=Directory.GetFiles(Vault,"test-*.ini");
        if(files.Length>1)throw new IOException("Più prove attive. Conserva le copie e usa il menu di ACR.");
        return files.FirstOrDefault();
    }
    public sealed class Snapshot {
        public string Receipt="Nessuna ricevuta attiva.", ExpectedHash, HashNow, Size, TextureNow, ScaleNow, State="Nessuna copia attiva. Modifica non dimostrata.", History, Backup, PriorHash, TargetKey;
        public bool Active,Conflict;
        public string Values {get{return HashNow==null?"INI non disponibile o illeggibile.":"Texture "+TextureNow+"    •    Scala "+ScaleNow+"    •    "+Size;}}
        public string Compare(Snapshot previous){
            if(previous==null)return "Per confrontare due mappe salva prima un riferimento.";
            if(previous.HashNow==null||HashNow==null)return "Confronto impossibile. File non leggibile.";
            if(HashNow==previous.HashNow)return "File identico al riferimento (SHA-256).";
            if(previous.TextureNow=="?"||TextureNow=="?"||previous.ScaleNow=="?"||ScaleNow=="?")return "File diverso. Alcune voci non sono verificabili.";
            if(previous.ScaleNow==ScaleNow&&previous.TextureNow==TextureNow)return "File diverso, texture e scala invariate.";
            return "Texture "+previous.TextureNow+" → "+TextureNow+"   •   Scala "+previous.ScaleNow+" → "+ScaleNow;
        }
    }
    static string SafeValue(Ini doc,string key){
        try{return decimal.Parse(doc.Value(key).Value,CultureInfo.InvariantCulture).ToString("0.######",CultureInfo.InvariantCulture);}catch(IOException){return "?";}
    }
    static string LogText(string path){return new UTF8Encoding(false,true).GetString(Read(path)).TrimStart('﻿');}
    string LastSession(Snapshot s){
        string dir=Path.Combine(Vault,"Misure");
        Check(dir);
        if(!Directory.Exists(dir))return "Nessuna sessione trovata.";
        string last=Directory.EnumerateDirectories(dir).Where(d=>Regex.IsMatch(Path.GetFileName(d),@"^[0-9]{8}-[0-9]{6}-[a-f0-9]{8}$")).OrderByDescending(d=>d,StringComparer.Ordinal).FirstOrDefault();
        if(last==null)return "Nessuna sessione trovata.";
        Check(last);
        string log=LogText(Path.Combine(last,"registro.txt"));
        string head=log.Split('\n')[0];
        bool manual=head.Contains(" | manuale | ordine ABBAAB |"),assist=head.Contains(" | assistito | ordine ABBAAB |");
        if(manual==assist)return "Ultima modalità non verificabile.";
        string when=Path.GetFileName(last);
        string label=when.Substring(6,2)+"/"+when.Substring(4,2)+"/"+when.Substring(0,4)+" "+when.Substring(9,2)+":"+when.Substring(11,2)+" UTC   ";
        string report=Path.Combine(last,"Risultato.txt");
        string result=File.Exists(report)&&File.Exists(Path.Combine(last,"Risultato.json"))?"report presente":"report incompleto";
        if(manual)return label+"Manuale • "+result+"\r\nNessuna scrittura di Pilot in questa modalità.";
        var matches=Regex.Matches(log,@"(?m)^\S+  Cambio ([AB]) ([A-F0-9]{64})\r?$");
        string change="Nessun cambio registrato.";
        if(matches.Count!=0){
            var m=matches[matches.Count-1];
            change="Ultimo cambio registrato "+m.Groups[1].Value+" • "+(s.HashNow==null?"file non disponibile":s.HashNow==m.Groups[2].Value?"file identico (SHA-256)":"file ora diverso");
        }
        return label+"Assistita • "+result+"\r\n"+change;
    }
    static string Tag(string key,string hash,string id){
        return Hash(Encoding.ASCII.GetBytes("pilot04|"+key+"|"+hash+"|"+id)).Substring(0,16);
    }
    static Match Identity(string path){
        var m=Regex.Match(Path.GetFileName(path),@"^test-([TS])-([A-F0-9]{64})(?:-([a-f0-9]{32})-([A-F0-9]{16}))?\.ini$");
        if(!m.Success || (m.Groups[3].Success && Tag(m.Groups[1].Value,m.Groups[2].Value,m.Groups[3].Value)!=m.Groups[4].Value))
            throw new IOException("Identità backup non verificabile.");
        return m;
    }
    static string Evidence(string key,string before,string after,string readBack){
        return "ACR04|"+key+"|"+before+"|"+after+"|"+readBack+"|";
    }
    static void CheckLegacy(Match match,Ini origin,string key,string now){
        if(match.Groups[3].Success||now==null)return;
        string other=key==Texture?Scale:Texture;
        string alternate=null;
        try{
            var value=origin.Value(other);
            alternate=Hash(origin.Change(value,Next(other,value.Value)));
        }catch(IOException){return;}
        if(now==alternate)throw new IOException("Chiave legacy ambigua. Controlla entrambe le voci dal gioco.");
    }
    public Snapshot Inspect(){
        var s=new Snapshot();Ini now=null;
        try{
            byte[] cur=Read(FileName,true);now=new Ini(cur);s.HashNow=Hash(cur);
            s.TextureNow=SafeValue(now,Texture);s.ScaleNow=SafeValue(now,Scale);s.Size=now.Size();
        }catch(Exception ex) when(ex is IOException||ex is DecoderFallbackException||ex is UnauthorizedAccessException){}
        try{
            string active=ActiveFile();
            if(active!=null){
                var match=Identity(active);
                var original=Read(active);
                if(!match.Success||Hash(original)!=match.Groups[2].Value)throw new IOException();
                string k=match.Groups[1].Value=="T"?Texture:Scale;
                string av=new Ini(original).Value(k).Value,bv=Next(k,av);
                string a=decimal.Parse(av,CultureInfo.InvariantCulture).ToString("0.######",CultureInfo.InvariantCulture);
                string b=decimal.Parse(bv,CultureInfo.InvariantCulture).ToString("0.######",CultureInfo.InvariantCulture);
                string live=now==null?"?":SafeValue(now,k);
                s.Active=true;s.Backup=active;s.PriorHash=Hash(original);s.TargetKey=k;
                var origin=new Ini(original);
                CheckLegacy(match,origin,k,s.HashNow);
                s.ExpectedHash=Hash(origin.Change(origin.Value(k),bv));
                s.Receipt="Copia precedente, scrittura non attestata.";
                if(match.Groups[3].Success){
                    var ticket=Path.Combine(Vault,match.Groups[3].Value+".receipt");
                    s.Receipt="Scrittura senza ricevuta valida.";
                    try{if(File.Exists(ticket)){
                        string entry=LogText(ticket);
                        string prefix=Evidence(k,s.PriorHash,s.ExpectedHash,s.ExpectedHash);
                        DateTime date;
                        if(entry.StartsWith(prefix,StringComparison.Ordinal)&&DateTime.TryParseExact(entry.Substring(prefix.Length),"o",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out date)&&date.Kind==DateTimeKind.Utc)
                            s.Receipt="B scritto e riletto "+date.ToString("yyyy-MM-dd HH:mm:ss")+" UTC.";
                    }}catch(Exception ex) when(ex is IOException||ex is DecoderFallbackException||ex is UnauthorizedAccessException){
                        s.Receipt="Ricevuta illeggibile. Copia valida.";
                    }
                }
                s.Conflict=live!="?"&&live!=a&&live!=b;
                s.State=(k==Texture?"Texture":"Scala")+"   A "+a+" → B "+b+"   •   "+(live==a?"Ora A":live==b?"Ora B":live=="?"?"Dato incerto":"Altro valore "+live);
            }
        }catch(Exception ex) when(ex is IOException||ex is DecoderFallbackException||ex is UnauthorizedAccessException){
            s.Active=true;s.Conflict=false;s.Receipt="Ricevuta non verificabile.";s.State="Backup non verificabile. Nessuna scrittura.";
        }
        try{s.History=LastSession(s);}
        catch(Exception ex) when(ex is IOException||ex is DecoderFallbackException||ex is UnauthorizedAccessException){s.History="Ultimo registro non verificabile.";}
        return s;
    }
    public void ArchiveConflict(Snapshot shown){
        Closed();
        var now=Inspect();
        if(!shown.Conflict||!now.Conflict||shown.HashNow!=now.HashNow||shown.PriorHash!=now.PriorHash||shown.Backup!=now.Backup)throw new IOException("Stato cambiato. Aggiorna.");
        Closed();
        File.Move(now.Backup,Path.Combine(Vault,"archivio-"+Guid.NewGuid().ToString("N")+"-"+now.PriorHash+".ini"));
    }
    public Trial Plan(string key){
        Closed();
        if(!File.Exists(FileName))throw new IOException("Apri ACR almeno una volta, salva le opzioni e chiudilo. Poi premi Aggiorna.");
        byte[] current=Read(FileName);
        if((File.GetAttributes(FileName)&FileAttributes.ReadOnly)!=0)throw new IOException("Configurazione in sola lettura. Usa il menu di ACR.");
        var doc=new Ini(current);
        string active=ActiveFile();
        var t=new Trial{Source=current,CurrentHash=Hash(current),Size=doc.Size(),Active=active!=null,Backup=active};
        if(active!=null){
            var m=Identity(active);
            if(!m.Success)throw new IOException("Nome del backup non valido.");
            key=m.Groups[1].Value=="T"?Texture:Scale;
            var bytes=Read(active);
            if(Hash(bytes)!=m.Groups[2].Value)throw new IOException("Backup alterato. Ripristino bloccato.");
            var original=new Ini(bytes);
            CheckLegacy(m,original,key,t.CurrentHash);
            var prior=original.Value(key);
            string proposed=Next(key,prior.Value);
            var v=doc.Value(key);
            t.FullHash=Hash(bytes);
            var n=decimal.Parse(v.Value,CultureInfo.InvariantCulture);
            t.Same=n==decimal.Parse(prior.Value,CultureInfo.InvariantCulture);
            if(!t.Same&&n!=decimal.Parse(proposed,CultureInfo.InvariantCulture))throw new IOException("Voce cambiata da ACR o da un'altra app. Per sicurezza usa il menu del gioco.");
            t.Key=key;t.From=v.Value;t.To=prior.Value;
            t.Target=t.Same?current:doc.Change(v,t.To);
            t.OtherEdits=Hash(t.Target)!=t.FullHash;
        }else{
            var v=doc.Value(key);
            t.Key=key;t.From=v.Value;t.To=Next(key,t.From);
            t.Target=doc.Change(v,t.To);
            t.FullHash=t.CurrentHash;
        }
        t.Before=t.CurrentHash;t.After=Hash(t.Target);return t;
    }
    public string Commit(Trial shown){
        Closed();
        var t=Plan(shown.Key);
        if(t.Key!=shown.Key||t.Before!=shown.Before||t.After!=shown.After||t.Active!=shown.Active||t.FullHash!=shown.FullHash||t.Backup!=shown.Backup)throw new IOException("Configurazione cambiata. Premi Aggiorna.");
        string id=Guid.NewGuid().ToString("N");
        string tmp=FileName+"."+id+".tmp",bak=FileName+"."+id+".bak";
        Check(Vault);Directory.CreateDirectory(Vault);Check(Vault);
        if(!t.Active){
            string kind=t.Key==Texture?"T":"S";
            string dest=Path.Combine(Vault,"test-"+kind+"-"+t.Before+"-"+id+"-"+Tag(kind,t.Before,id)+".ini");
            string stage=Path.Combine(Vault,id+".tmp");
            SaveNew(stage,t.Source);File.Move(stage,dest);
            if(Hash(Read(dest))!=t.Before)throw new IOException("Verifica del backup fallita.");
        }else if(!t.Same)SaveNew(Path.Combine(Vault,"prima-"+id+"-"+t.Before+".ini"),t.Source);
        if(!t.Same){
            SaveNew(tmp,t.Target);
            try {
                Closed();
                if(Hash(Read(tmp))!=t.After||Hash(Read(FileName))!=t.Before)throw new IOException("File cambiato durante la prova. Premi Aggiorna.");
                File.Replace(tmp,FileName,bak);
                if(Hash(Read(bak))!=t.Before||Hash(Read(FileName))!=t.After)
                    throw new IOException("Verifica finale fallita. Conserva il file .bak accanto alle impostazioni.");
                if(!t.Active){
                    string seen=Hash(Read(FileName));
                    if(seen!=t.After)throw new IOException("Il gioco ha riscritto la configurazione. Aggiorna lo stato.");
                    SaveNew(Path.Combine(Vault,id+".receipt"),Encoding.UTF8.GetBytes(Evidence(t.Key,t.Before,t.After,seen)+DateTime.UtcNow.ToString("o")));
                }
                try{File.Delete(bak);}catch(IOException){return "Scrittura verificata. Copia .bak conservata, controlla lo stato.";}
                catch(UnauthorizedAccessException){return "Scrittura verificata. Copia .bak conservata, controlla lo stato.";}
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        if(t.Active){
            if(Hash(Read(t.Backup))!=t.FullHash||Hash(Read(FileName))!=t.After)throw new IOException("Stato cambiato. Premi Aggiorna.");
            File.Move(t.Backup,Path.Combine(Vault,"archivio-"+id+"-"+t.FullHash+".ini"));
        }
        return t.Same?"La voce era già tornata al valore iniziale. Prova archiviata.":t.Active?"Valore iniziale ripristinato.":"Modifica salvata. Avvia ACR e verifica il menu.";
    }
}
}
