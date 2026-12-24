using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Diagnostics;
using System.Windows;

namespace SkaffaCast {
internal static class Installer {
    internal static readonly string Exe=Assembly.GetExecutingAssembly().Location;
    internal static readonly string Home=Path.GetDirectoryName(Exe);
    internal const string App="SkaffaCast.exe", Helper="Installer.exe", Archive="release.zip";
    const string Prefix=".SkaffaCast-update-";
    static readonly string[] Files={@"FFmpeg-info\GPL-3.txt",@"FFmpeg-info\README.txt","Read me.txt","Lees mij.txt","ffmpeg.exe","ffprobe.exe",App};
    internal static string Stage(string home,Guid id){return Path.Combine(home,Prefix+id.ToString("N"));}
    static string Signal(Guid id){return @"Local\SkaffaCast-update-"+id.ToString("N");}
    static void CheckFolder(string dir){
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
    }
    static void CheckDestination(string root){
        CheckFolder(root);
        var info=Path.Combine(root,"FFmpeg-info");
        if(Directory.Exists(info))CheckFolder(info);
        foreach(var name in Files){
            string path=Path.Combine(root,name);
            if(Directory.Exists(path)||(File.Exists(path)&&(File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.ReadOnly))!=0))
                throw new IOException();
        }
    }
    internal static void Extract(string stage,Version version,CancellationToken cancel){
        string dest=Path.Combine(stage,"new");
        Directory.CreateDirectory(Path.Combine(dest,"FFmpeg-info"));
        using(var input=ZipFile.OpenRead(Path.Combine(stage,Archive))){
            if(input.Entries.Count>128)throw new InvalidDataException();
            var app=input.Entries.SingleOrDefault(x=>x.FullName.EndsWith("/"+App,StringComparison.Ordinal));
            if(app==null)throw new InvalidDataException();
            string folder=app.FullName.Substring(0,app.FullName.Length-App.Length);
            if(folder!="SkaffaCast PS3 Edition "+version+"/"&&folder!="SkaffaCast "+version+"/")throw new InvalidDataException();
            // Only write fixed local filenames. Never use an archive path as a destination.
            foreach(var name in Files){
                cancel.ThrowIfCancellationRequested();
                var entry=input.Entries.SingleOrDefault(x=>x.FullName==folder+name.Replace('\\','/'));
                long limit=name.EndsWith(".exe")?300L*1024*1024:4L*1024*1024;
                if(entry==null||entry.Length<=0||entry.Length>limit)throw new InvalidDataException();
                using(var src=entry.Open())
                using(var output=new FileStream(Path.Combine(dest,name),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] data=new byte[81920];int n;
                    while((n=src.Read(data,0,data.Length))>0){
                        cancel.ThrowIfCancellationRequested();
                        if(output.Length+n>entry.Length)throw new InvalidDataException();
                        output.Write(data,0,n);
                    }
                    if(output.Length!=entry.Length)throw new InvalidDataException();
                }
            }
        }
        Validate(dest,version);
    }
    static void Validate(string dir,Version version){
        CheckDestination(dir);
        foreach(var name in Files)if(!File.Exists(Path.Combine(dir,name)))throw new InvalidDataException();
        var binary=AssemblyName.GetAssemblyName(Path.Combine(dir,App));
        if(binary.Name!=Path.GetFileNameWithoutExtension(App)||Release.Three(binary.Version)!=version)throw new InvalidDataException();
    }
    internal static void CheckWritable(){
        if(!String.Equals(Path.GetFileName(Exe),App,StringComparison.OrdinalIgnoreCase))throw new IOException();
        CheckDestination(Home);
    }
    internal static void Handoff(Guid id,Version version,string locale){
        var stage=Stage(Home,id);
        var helper=Path.Combine(stage,Helper);
        File.Copy(Exe,helper,false);
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(id))){
            var args="--apply-release "+Process.GetCurrentProcess().Id+" "+version+" "+L.Valid(locale);
            using(var child=Process.Start(new ProcessStartInfo(helper,args){UseShellExecute=false,WorkingDirectory=stage})){
                if(child==null||!ready.WaitOne(15000))throw new IOException();
            }
        }
    }
    // A copy of the running executable waits outside the install folder's live files.
    internal static int Apply(string[] args){
        Guid id;int pid;Version version;
        string folder=Path.GetFileName(Home);
        if(args.Length!=4||!folder.StartsWith(Prefix,StringComparison.Ordinal)||
          !Guid.TryParseExact(folder.Substring(Prefix.Length),"N",out id)||Path.GetFileName(Exe)!=Helper||
          !Int32.TryParse(args[1],out pid)||!Version.TryParse(args[2],out version)||version<=Release.Installed)return 1;
        string root=Path.GetDirectoryName(Home),target=Path.Combine(root,App);
        try{
            using(var parent=Process.GetProcessById(pid))
            using(var ready=EventWaitHandle.OpenExisting(Signal(id))){
                if(!String.Equals(parent.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))return 1;
                CheckFolder(Home);
                Validate(Path.Combine(Home,"new"),version);
                ready.Set();
                if(!parent.WaitForExit(60000))return 1;
            }
        }catch(Exception){return 1;}
        try{
            Swap(root,Home,()=>Restart(target,"--updated",id));
            return 0;
        }catch(Exception){
            // Preserve the backup if a locked file also prevented rollback.
            try{
                if(!Files.Any(n=>File.Exists(Path.Combine(Home,"old",n)))){
                    Restart(target,"--update-failed",id);return 1;
                }
            }catch(Exception){}
            MessageBox.Show(L.For(args[3],"recover")+"\n"+Home,"SkaffaCast",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 1;
        }
    }
    static void Restart(string path,string status,Guid id){
        using(var process=Process.Start(new ProcessStartInfo(path,status+" "+id.ToString("N")){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false})){
            if(process==null)throw new IOException();
        }
    }
    internal static void Swap(string root,string stage,Action launch){
        CheckDestination(root);
        var backup=Path.Combine(stage,"old");
        Directory.CreateDirectory(Path.Combine(backup,"FFmpeg-info"));
        Directory.CreateDirectory(Path.Combine(root,"FFmpeg-info"));
        var changed=new System.Collections.Generic.List<string>();
        try{
            // The executable goes last, after its companion files.
            foreach(string name in Files){
                string source=Path.Combine(stage,"new",name),target=Path.Combine(root,name);
                if(File.Exists(target))File.Replace(source,target,Path.Combine(backup,name));
                else File.Move(source,target);
                changed.Add(name);
            }
            launch();
        }catch{
            changed.Reverse();
            foreach(string name in changed){
                string old=Path.Combine(backup,name),target=Path.Combine(root,name);
                try{if(File.Exists(old))File.Replace(old,target,null);else File.Delete(target);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            throw;
        }
    }
    internal static bool Clean(string stage){
        // Never recursively delete an install directory or an unfamiliar file.
        try{
            if(!Directory.Exists(stage))return true;
            CheckFolder(stage);
            foreach(string part in new[]{"new","old"}){
                var dir=Path.Combine(stage,part);
                if(!Directory.Exists(dir))continue;
                CheckFolder(dir);
                string info=Path.Combine(dir,"FFmpeg-info");
                if(Directory.Exists(info))CheckFolder(info);
                foreach(var name in Files)File.Delete(Path.Combine(dir,name));
                if(Directory.Exists(info))Directory.Delete(info);
                Directory.Delete(dir);
            }
            File.Delete(Path.Combine(stage,Archive));
            File.Delete(Path.Combine(stage,Helper));
            Directory.Delete(stage);
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    internal static void Finish(Guid id){
        string stage=Stage(Home,id);
        for(int i=0;i<30&&!Clean(stage);i++)Thread.Sleep(250);
    }
}
}
