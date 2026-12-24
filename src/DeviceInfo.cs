using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Rislo {
public static class DeviceInfo {
    const string Unknown="n.d.";
    const string Bios=@"HARDWARE\DESCRIPTION\System\BIOS";
    static readonly Lazy<Task<string>> inventory=new Lazy<Task<string>>(()=>Task.Run(Collect));
    static readonly object sampleLock=new object();
    static long priorTime=-1;
    static double priorCpu;
    static string load=Unknown;

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Display {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string ReservedId;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string ReservedKey;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool EnumDisplayDevicesW(string name,uint index,ref Display display,uint flags);
    [DllImport("kernel32.dll")]
    static extern bool GetPhysicallyInstalledSystemMemory(out ulong kib);

    internal static string Clean(string value){
        if(string.IsNullOrWhiteSpace(value))return Unknown;
        var output=new StringBuilder();
        foreach(char c in value){
            if(output.Length>=72)break;
            if(char.IsSurrogate(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format)continue;
            if(char.IsControl(c)||char.IsWhiteSpace(c)||c=='|'){
                if(output.Length>0&&output[output.Length-1]!=' ')output.Append(' ');
            }else output.Append(c);
        }
        string name=output.ToString().Trim();
        if(name.Length==0||name.Equals("Default string",StringComparison.OrdinalIgnoreCase)||
           name.Equals("To be filled by O.E.M.",StringComparison.OrdinalIgnoreCase))return Unknown;
        return name;
    }
    static string Value(string key,string name){
        try{
            using(var k=Registry.LocalMachine.OpenSubKey(key,false)){
                return k==null?Unknown:Clean(k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string);
            }
        }catch(Exception){return Unknown;}
    }
    static string Adapter(){
        try{
            string fallback=Unknown;
            for(uint i=0;i<16;i++){
                var d=new Display{cb=Marshal.SizeOf(typeof(Display))};
                if(!EnumDisplayDevicesW(null,i,ref d,0))break;
                if((d.Flags&1)==0||(d.Flags&8)!=0)continue;
                string description=Clean(d.Description);
                if(description==Unknown)continue;
                if((d.Flags&4)!=0)return description;
                if(fallback==Unknown)fallback=description;
            }
            return fallback;
        }catch(Exception){return Unknown;}
    }
    static string InstalledRam(){
        try{
            ulong kb;
            if(GetPhysicallyInstalledSystemMemory(out kb)&&kb>0)
                return (kb/1048576.0).ToString("0.#",CultureInfo.InvariantCulture)+" GiB";
        }catch(Exception){}
        return Unknown;
    }
    static string Collect(){
        if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return "Inventario Windows n.d.";
        var maker=Value(Bios,"SystemManufacturer");
        var model=Value(Bios,"SystemProductName");
        var family=Value(Bios,"SystemFamily");
        string label=maker==Unknown?model:maker+(model==Unknown?"":" "+model);
        if(family!=Unknown&&label.IndexOf(family,StringComparison.OrdinalIgnoreCase)<0)label+=" ("+family+")";
        return label+" | CPU "+Value(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString")+
            " | GPU schermo "+Adapter()+" | RAM installata "+InstalledRam();
    }
    // A slow driver cannot block the UI. A later call can collect the completed result.
    public static string Read(){
        try{
            var work=inventory.Value;
            return work.IsCompleted?work.Result:"Inventario in corso";
        }catch(Exception){return "Inventario n.d.";}
    }
    internal static string CpuLoad(double seconds,double elapsed,int processors){
        if(seconds<0||elapsed<0.5||processors<1||double.IsNaN(seconds)||double.IsNaN(elapsed)||
            double.IsInfinity(seconds)||double.IsInfinity(elapsed))return Unknown;
        return Math.Min(100,100*seconds/elapsed/processors).ToString("0.0",CultureInfo.InvariantCulture)+"%";
    }
    public static string Usage(){
        try{
            lock(sampleLock){
                using(var current=Process.GetCurrentProcess()){
                    double cpu=current.TotalProcessorTime.TotalSeconds;
                    long now=Stopwatch.GetTimestamp();
                    double elapsed=(now-priorTime)/(double)Stopwatch.Frequency;
                    if(priorTime<0||elapsed>=0.5){
                        if(priorTime>=0)load=CpuLoad(cpu-priorCpu,elapsed,Environment.ProcessorCount);
                        priorCpu=cpu;
                        priorTime=now;
                    }
                    return "Pilot | CPU "+load+" | RAM "+(current.WorkingSet64/1048576.0).ToString("0.0",CultureInfo.InvariantCulture)+" MiB";
                }
            }
        }catch(Exception){return "Pilot | CPU n.d. | RAM n.d.";}
    }
}
}
