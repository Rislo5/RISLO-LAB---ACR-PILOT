using System;
using System.IO.MemoryMappedFiles;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Rislo {
public static class TrackProbe {
    // Read only the two track strings and length in the observed telemetry layout.
    internal static string Decode(byte[] raw) {
        if(raw==null||raw.Length!=66)return null;
        int n=0;while(n<66&&(raw[n]!=0||raw[n+1]!=0))n+=2;
        if(n==66)return null;
        string v;
        try{v=new UnicodeEncoding(false,false,true).GetString(raw,0,n).Trim();}
        catch(DecoderFallbackException){return null;}
        if(!Regex.IsMatch(v,@"^[\p{L}\p{N}_. '()\/\-]{1,32}$")||
            Regex.IsMatch(v,@"(?i)^(none|null|default|unknown|n/?a|track|stage|0+|-+)$"))return null;
        return v;
    }
    static string ReadField(MemoryMappedViewAccessor view,long offset) {
        byte[] bytes=new byte[66];
        return view.ReadArray(offset,bytes,0,66)==66?Decode(bytes):null;
    }
    internal static string Compose(string name,string variant,float distance){
        if(name==null)return null;
        string length=distance>=100&&distance<=150000?" • "+Math.Round(distance).ToString(System.Globalization.CultureInfo.InvariantCulture)+" m":"";
        return name+(variant!=null&&variant!=name?" / "+variant:"")+length;
    }
    internal static string ReadView(MemoryMappedViewAccessor view){
        if(view.Capacity<590)return null;
        return Compose(ReadField(view,134),ReadField(view,524),view.ReadSingle(520));
    }
    public static string Read() {
        try {
            foreach(var name in new[]{"acs","acs_x86","AC2-Win64-Shipping","AC2","AssettoCorsaEVO","ACE","ACE-Win64-Shipping"}){
                var list=Process.GetProcessesByName(name);
                foreach(var p in list)p.Dispose();
                if(list.Length>0)return null;
            }
            using(var game=Capture.Find()){
                if(game==null||game.HasExited)return null;
                using(var map=MemoryMappedFile.OpenExisting(@"Local\acpmf_static",MemoryMappedFileRights.Read))
                using(var view=map.CreateViewAccessor(0,590,MemoryMappedFileAccess.Read)){
                    string label=ReadView(view);
                    return game.HasExited?null:label;
                }
            }
        } catch(Exception){return null;}
    }
}
public sealed class Observer {
    public string Current,Last,Transition,LastCheck,Delta;
    public int Switches;
    string candidate,priorEvent;
    DateTime first;
    readonly Queue<string> recent=new Queue<string>();
    Engine.Snapshot initial;
    public string Timeline{get{return string.Join("\r\n",recent.ToArray());}}
    public void Observe(bool playing,string field,Engine.Snapshot s,DateTime utc){
        string time=utc.ToString("yyyy-MM-dd HH:mm:ss")+" UTC";
        if(!playing||string.IsNullOrEmpty(field)){
            Current=null;candidate=null;
            if(!playing){Last=null;initial=null;}
        }else if(candidate!=field){
            candidate=field;first=utc;Current=null;
        }else if(utc-first>=TimeSpan.FromSeconds(2)){
            Current=field;
            if(Last!=null&&Current!=Last){
                Switches++;
                Delta=s.Compare(initial);
                Transition=Last+" → "+Current+" | "+Delta;
            }
            if(Last!=Current){initial=s;Last=Current;}
        }
        LastCheck=initial==null?"Nessun riferimento automatico.":s.Compare(initial);
        string label=playing?(Current??"ID non confermato"):"ACR non rilevato";
        string entry=label+" | "+s.State+" | "+(s.HashNow??"INI assente");
        if(priorEvent!=entry){
            if(recent.Count>=20)recent.Dequeue();
            recent.Enqueue(time+" | "+entry);
            priorEvent=entry;
        }
    }
}
}
