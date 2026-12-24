using System;
using System.IO;

using System.Security.Cryptography;


using System.Linq;
#if !QA
using System.Windows.Forms;
using System.Security.Principal;
using System.Diagnostics;
using System.Reflection;
#endif
namespace Rislo {
public static class Install {
    static readonly string[] Names={"ACR Pilot.exe","componenti/PresentMon-2.6.1-x64.exe","componenti/LICENZA-PresentMon.txt","GUIDA.txt"};
    static void CheckPath(string p){
        if(!Path.IsPathRooted(p)||p.StartsWith(@"\\")||p.StartsWith("//"))throw new IOException("Percorso non locale.");
        for(var dir=new DirectoryInfo(p);dir!=null;dir=dir.Parent){
            try{
                if((File.GetAttributes(dir.FullName)&FileAttributes.ReparsePoint)!=0)throw new IOException("Collegamento nel percorso.");
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    static string Digest(byte[] a){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(a)).Replace("-","");
    }
    static void Verify(string root,byte[][] bytes){
        for(int i=0;i<Names.Length;i++){
            string f=Path.Combine(root,Names[i]);
            CheckPath(f);
            if(!File.Exists(f)||new FileInfo(f).Length!=bytes[i].Length||!File.ReadAllBytes(f).SequenceEqual(bytes[i]))
                throw new IOException("Installazione incompleta o differente. Nessun file esistente sovrascritto.");
        }
    }
    internal static string Deploy(string local,byte[][] bytes,string[] hashes){
        if(string.IsNullOrEmpty(local)||bytes.Length!=Names.Length||hashes.Length!=Names.Length)throw new IOException("Pacchetto non valido.");
        CheckPath(local);
        for(int i=0;i<Names.Length;i++)
            if(bytes[i].Length==0||Digest(bytes[i])!=hashes[i])throw new IOException("Integrità del pacchetto non verificata.");
        string parent=Path.Combine(local,"Programs","RISLO LAB","ACR Pilot");
        string dest=Path.Combine(parent,"0.4.0-rc1");
        CheckPath(dest);
        if(!Directory.Exists(dest)){
            string stage=Path.Combine(parent,"stage-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(stage,"componenti"));
            CheckPath(Path.Combine(stage,"componenti"));
            for(int i=0;i<Names.Length;i++){
                using(var fs=new FileStream(Path.Combine(stage,Names[i]),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    fs.Write(bytes[i],0,bytes[i].Length);fs.Flush(true);
                }
            }
            Verify(stage,bytes);
            Directory.Move(stage,dest);
        }
        Verify(dest,bytes);
        return Path.Combine(dest,Names[0]);
    }
#if !QA
    static void Link(string exe){
        string programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        if(string.IsNullOrEmpty(programs))throw new IOException();
        CheckPath(programs);
        string file=Path.Combine(programs,"ACR Pilot 0.4 RC1.lnk");
        CheckPath(file);
        var shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        var link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});
        if(File.Exists(file)){
            var current=link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null) as string;
            if(!string.Equals(current,exe,StringComparison.OrdinalIgnoreCase))throw new IOException();
            return;
        }
        link.GetType().InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{exe});
        link.GetType().InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(exe)});
        link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
    }
    [STAThread] public static void Main(){
        try{
            using(var user=WindowsIdentity.GetCurrent())
                if(new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))throw new IOException("Avvia con doppio clic normale, senza privilegi elevati.");
            string path;
            using(var gate=new System.Threading.Mutex(false,"RisloACRPilot02")){
                if(!gate.WaitOne(0))throw new IOException("Chiudi ACR Pilot e riapri il programma di installazione.");
                try{
                    if(MessageBox.Show("Installare e aprire ACR Pilot 0.4 RC1 per questo utente? Include Intel PresentMon. Nessun avvio automatico con Windows e nessuna modifica al gioco durante l’installazione.","RISLO LAB",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                    path=Deploy(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Payload.Files(),Payload.Hashes);
                    try{Link(path);}catch{MessageBox.Show("Collegamento Start non disponibile. Per riaprire Pilot usa lo stesso installer oppure "+path);}
                }finally{gate.ReleaseMutex();}
            }
            Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false});
        }catch(Exception ex){MessageBox.Show(ex.Message,"ACR Pilot • verifica installazione");}
    }
#endif
}
}
