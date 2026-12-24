using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Rislo {
/// <summary>In-memory file notifications. Counts are hints, not a count of distinct edits.</summary>
public sealed class ChangeLog : IDisposable {
    readonly object gate=new object();
    readonly string folder, leaf;
    readonly Queue<string> recent=new Queue<string>();
    FileSystemWatcher active;
    long count;
    bool stopped, incomplete, restart;
    string state="in attesa";
    public ChangeLog(string file){
        if(string.IsNullOrEmpty(file)||!Path.IsPathRooted(file))throw new ArgumentException("Percorso INI non valido.");
        string full=Path.GetFullPath(file);
        folder=Path.GetDirectoryName(full);leaf=Path.GetFileName(full);
        if(string.IsNullOrEmpty(folder)||string.IsNullOrEmpty(leaf))throw new ArgumentException("Destinazione INI non valida.");
        EnsureWatching();
    }
    public long Count {get{lock(gate)return count;}}
    public bool Active {get{lock(gate)return !stopped && active!=null && !restart;}}
    public bool Incomplete {get{lock(gate)return incomplete;}}
    public string Status {get{lock(gate)return "INI "+state+" • "+count+" notifiche"+(incomplete?" • storico incompleto":"");}}
    public string Report {get{lock(gate)return Status+
        "\r\nNotifiche del file, anche duplicate o accorpate. Non provano valori o autore. Eventi recenti in UTC."+
        (recent.Count==0?"":"\r\n"+string.Join("\r\n",recent.ToArray()));}}
    void Log(string kind){
        if(recent.Count>=20)recent.Dequeue();
        recent.Enqueue(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture)+" UTC | "+kind);
    }
    internal bool IsTarget(string name){
        return string.Equals(name,leaf,StringComparison.OrdinalIgnoreCase);
    }
    void Handle(object sender,FileSystemEventArgs e){
        var renamed=e as RenamedEventArgs;
        if(!IsTarget(e.Name)&&(renamed==null||!IsTarget(renamed.OldName)))return;
        lock(gate){
            if(stopped||restart||!ReferenceEquals(active,sender))return;
            count++;
            Log(renamed==null?e.ChangeType.ToString():IsTarget(e.Name)?"Rinomina in ingresso":"Rinomina in uscita");
        }
    }
    // Never block a callback by disposing the watcher from its own event thread.
    void OnError(object sender,ErrorEventArgs e){
        lock(gate){
            if(!stopped&&ReferenceEquals(active,sender))Invalidate(e.GetException());
        }
    }
    internal void Invalidate(Exception ex){
        lock(gate){
            if(stopped)return;
            string reason=ex is InternalBufferOverflowException?"buffer esaurito":
                ex is DirectoryNotFoundException?"cartella assente":"monitor non disponibile";
            if(!restart||state!=reason)Log(reason+" • intervallo non verificabile");
            state=reason;restart=true;incomplete=true;
        }
    }
    public void EnsureWatching(){
        FileSystemWatcher old=null,failed=null;
        lock(gate){
            if(stopped)return;
            try{
                if(!Directory.Exists(folder))throw new DirectoryNotFoundException();
                Engine.Check(folder);
                if(active!=null&&!restart&&active.EnableRaisingEvents)return;
                old=active;active=null;
                active=new FileSystemWatcher(folder,"*");
                active.IncludeSubdirectories=false;
                active.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
                active.Changed+=Handle;active.Created+=Handle;active.Deleted+=Handle;
                active.Renamed+=Handle;active.Error+=OnError;
                restart=false;
                active.EnableRaisingEvents=true;
                if(!restart){state="in ascolto";Log(state);}
            }catch(Exception e){
                failed=active;active=null;Invalidate(e);
            }
        }
        if(old!=null)old.Dispose();
        if(failed!=null)failed.Dispose();
    }
    public void Dispose(){
        FileSystemWatcher old;
        lock(gate){
            if(stopped)return;
            stopped=true;state="fermo";old=active;active=null;
        }
        if(old!=null)old.Dispose();
    }
}
}
