// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Penda.Contracts;

namespace Penda {
    // A single snapshot is displayed to the user, copied, and checked again before activation.
    // A digest detects changed bytes. Nothing here establishes the author's identity or trust.
    sealed class CoreImage {
        internal const string Name="Penda.Core.dll";
        internal readonly string Source, Digest;
        readonly byte[] bytes;
        static readonly Version V2=new Version(2,0,0,0);

        internal static string LocalPath(string path){
            path=Path.GetFullPath(path);
            if(path.Length<3||path[1]!=':'||path.IndexOf(':',2)>=0||
               path.IndexOfAny(new[]{'\r','\n'})>=0||path.StartsWith(@"\\"))
                throw new IOException("请使用本机磁盘上的普通文件。");
            var drive=new DriveInfo(path.Substring(0,3));
            if(drive.DriveType!=DriveType.Fixed&&drive.DriveType!=DriveType.Removable)
                throw new IOException("请将文件保存在本机磁盘上。");
            string current=path.Substring(0,3);
            foreach(string part in path.Substring(3).Split('\\')){
                current=Path.Combine(current,part);
                try{
                    if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                        throw new IOException("核心路径不能经过符号链接、重解析点或云占位文件。");
                }catch(FileNotFoundException){break;}catch(DirectoryNotFoundException){break;}
            }
            return path;
        }

        internal CoreImage(string path){
            Source=LocalPath(path);
            if(!String.Equals(Path.GetFileName(Source),Name,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("文件名应为 "+Name+"。");
            using(var input=File.OpenRead(Source)){
                if(input.Length==0||input.Length>32*1024*1024)throw new InvalidDataException("核心文件为空或超过 32 MB。");
                using(var reader=new BinaryReader(input))bytes=reader.ReadBytes((int)input.Length);
            }
            using(var hash=SHA256.Create())Digest=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
        }

        // Only inspect metadata during installation. API properties are executable code and
        // are therefore deferred until a confirmed custom selection is started in a new process.
        static Assembly ContractMetadata;
        static Assembly ResolveMetadata(object sender,ResolveEventArgs args){
            if(args.Name!=typeof(IPenCore).Assembly.FullName)return null;
            if(ContractMetadata==null)
                ContractMetadata=Assembly.ReflectionOnlyLoad(File.ReadAllBytes(typeof(IPenCore).Assembly.Location));
            return ContractMetadata;
        }
        // Reflection-only loading binds one image per assembly identity in a given
        // AppDomain. Validate in a fresh metadata context for each same-version DLL.
        void Validate(){
            var own=typeof(CoreImage).Assembly.Location;
            var domain=AppDomain.CreateDomain("Core metadata",null,new AppDomainSetup{ApplicationBase=Path.GetDirectoryName(own)});
            try{
                domain.SetData("candidate",bytes);
                domain.DoCallBack(Inspect);
            }finally{AppDomain.Unload(domain);}
        }
        static void Inspect(){
            var metadata=Assembly.ReflectionOnlyLoad((byte[])AppDomain.CurrentDomain.GetData("candidate"));
            var name=metadata.GetName();
            if(name.Name!="Penda.Core"||name.Version!=V2)
                throw new InvalidDataException("需要 Penda.Core 2.0.0.0 程序集。");
            if(!Array.Exists(metadata.GetReferencedAssemblies(),a=>a.FullName==typeof(IPenCore).Assembly.FullName))
                throw new InvalidDataException("核心未引用兼容的 Penda.Contracts 2.0.0.0。");
            AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve+=ResolveMetadata;
            try{
                var entry=metadata.GetType(Api.Entry,false,false);
                if(entry==null||!entry.IsPublic||!entry.IsSealed||entry.IsAbstract||entry.ContainsGenericParameters||
                   entry.GetConstructor(Type.EmptyTypes)==null||
                   !Array.Exists(entry.GetInterfaces(),t=>t.AssemblyQualifiedName==typeof(IPenCore).AssemblyQualifiedName))
                    throw new InvalidDataException("入口应为具有无参构造函数、实现 IPenCore 的公开密封类 "+Api.Entry+"。");
            }finally{AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve-=ResolveMetadata;}
        }
        internal Type Load(){
            Validate();
            // Load the verified snapshot, never a probed path or a same-named assembly already loaded by another plugin.
            var entry=Assembly.Load(bytes).GetType(Api.Entry,true,false);
            if(!typeof(IPenCore).IsAssignableFrom(entry))throw new InvalidDataException("核心接口不匹配。");
            return entry;
        }
        internal void Store(string path){
            Validate();
            Replace(path,bytes);
        }
        internal static void Replace(string path,byte[] data){
            path=LocalPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string scratch=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var f=new FileStream(scratch,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    f.Write(data,0,data.Length);
                    f.Flush(true);
                }
                if(File.Exists(path))File.Replace(scratch,path,null);else File.Move(scratch,path);
            }finally{if(File.Exists(scratch))File.Delete(scratch);}
        }
    }

    sealed class CoreHost {
        readonly string builtin,choice,marker;
        internal readonly string Data;
        internal readonly bool SafeMode;
        internal ExtensionState Extensions {get;private set;}
        internal string Id{get;private set;}
        internal string Reason{get;private set;}
        internal string PathLoaded{get;private set;}
        internal string Original{get;private set;}
        internal string Hash{get;private set;}
        internal bool Custom{get;private set;}
        internal string Label{get{return (Custom?"自定义":"内置")+" · "+Id;}}
        Type entry;
        bool pending,armed;
        internal CoreHost(string app,string data,bool safe){
            SafeMode=safe;
            Data=CoreImage.LocalPath(data);
            builtin=Path.Combine(app,"builtin",CoreImage.Name);
            choice=Path.Combine(Data,"selected-core.txt");
            marker=Path.Combine(Data,"custom-running.flag");
            if(safe||File.Exists(marker)){
                Forget(safe?"安全启动，已跳过自定义核心。":"上次自定义会话未正常结束，已跳过该核心。");
                try{if(File.Exists(marker))File.Delete(marker);}
                catch(Exception){Reason+=" 无法清除异常退出标记，修复写权限前会继续跳过自定义核心。";}
            }else if(File.Exists(choice)){
                try{
                    var record=new FileInfo(CoreImage.LocalPath(choice));
                    if(record.Length>4096)throw new InvalidDataException("核心选择记录过长。");
                    string[] lines=File.ReadAllLines(record.FullName);
                    if(lines.Length!=2||lines[0].Length!=64||!Array.TrueForAll(lines[0].ToCharArray(),Uri.IsHexDigit))
                        throw new InvalidDataException("核心选择记录已损坏。");
                    var image=new CoreImage(CustomPath(lines[0]));
                    if(image.Digest!=lines[0])throw new InvalidDataException("核心文件已更改，请重新确认来源。");
                    CoreImage.Replace(marker,Encoding.ASCII.GetBytes(image.Digest));
                    armed=true;
                    Activate(image,true,lines[1]);
                    return;
                }catch(Exception e){
                    Forget("自定义核心加载或初始化失败。"+Explain(e));
                }
            }
            Builtin();
        }
        internal static string Explain(Exception e){
            while(e is TargetInvocationException&&e.InnerException!=null)e=e.InnerException;
            if(e is FileNotFoundException||e is DirectoryNotFoundException)return "缺少所选文件。";
            if(e is BadImageFormatException)return "文件不是兼容的 .NET 程序集。";
            string s=e.Message;
            return s.Length<400?s:s.Substring(0,400)+"…";
        }
        string CustomPath(string digest){return Path.Combine(Data,"custom",digest,CoreImage.Name);}
        internal string Install(CoreImage image){
            string path=CustomPath(image.Digest);
            image.Store(path);
            CoreImage.Replace(choice,new UTF8Encoding(false).GetBytes(image.Digest+"\n"+image.Source));
            pending=true;
            return path;
        }
        internal void Restore(){
            if(File.Exists(choice))File.Delete(choice);
            pending=true;
        }
        void Forget(string reason){
            Reason=reason;
            try{if(!pending&&File.Exists(choice))File.Delete(choice);}
            catch(Exception){Reason+=" 无法清除选择记录，请检查目录写权限。";}
            Log("声音核心已回退。");
        }
        // Do not persist exception messages, arguments, input data or source paths.
        internal void LogFailure(string stage,Exception error){
            try{
                while(error is TargetInvocationException&&error.InnerException!=null)error=error.InnerException;
                var target=error.TargetSite;
                string where=target==null?"unknown":(target.DeclaringType==null?"":target.DeclaringType.FullName+".")+target.Name;
                Log(stage+" | "+error.GetType().FullName+" | "+where);
            }catch(Exception){Log(stage+" | exception");}
        }
        internal void Log(string text){
            try{
                Directory.CreateDirectory(Data);
                string path=CoreImage.LocalPath(Path.Combine(Data,"core.log"));
                string line=DateTime.UtcNow.ToString("o")+" "+text.Replace('\n',' ').Replace('\r',' ')+Environment.NewLine;
                if(File.Exists(path)&&new FileInfo(path).Length>128*1024)File.WriteAllText(path,line);
                else File.AppendAllText(path,line);
            }catch(Exception){}
        }
        void Activate(CoreImage image,bool custom,string source){
            entry=image.Load();
            Id=null;Extensions=null;
            using(var probe=Create(Api.Offline,new Parameters(3,.55,0,50,50))){
                CheckedPressure(probe.MapPressure(.5));
                probe.Stop();
            }
            Custom=custom;
            PathLoaded=image.Source;
            Original=source;
            Hash=image.Digest;
        }
        void Builtin(){
            try{Activate(new CoreImage(builtin),false,builtin);}
            catch(Exception e){
                throw new InvalidOperationException("内置核心无法启动。"+Explain(e)+" 请检查 "+builtin,e);
            }
        }
        static bool Displayable(string id){
            if(String.IsNullOrWhiteSpace(id))return false;
            foreach(char c in id)if(Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)return false;
            return true;
        }
        internal static double CheckedPressure(double p){
            if(!(p>=0&&p<=1))throw new InvalidDataException("核心返回的压感越界。");
            return p;
        }
        IPenCore Create(int mode,Parameters parameters){
            var engine=(IPenCore)Activator.CreateInstance(entry);
            try{
                if(engine.ApiVersion!=Api.Version)throw new InvalidDataException("需要 API v2。");
                string id=engine.Id;
                if(!Displayable(id)||(Id!=null&&id!=Id))throw new InvalidDataException("核心标识为空、含不可显示字符或不一致。");
                engine.Initialize(mode,OptionalSounds.Open);
                if(Extensions==null)Extensions=new ExtensionState(engine,Data,id);
                Extensions.Apply(engine);
                if(parameters.Slot>=Extensions.Brushes.Length)
                    parameters=new Parameters(0,parameters.Volume,parameters.StartX,parameters.X,parameters.Y,parameters.Impact,parameters.Space);
                engine.Update(parameters);
                if(engine.Failed)throw new InvalidOperationException("音频初始化失败。"+engine.Status);
                Id=id;
                return engine;
            }catch{
                try{engine.Dispose();}catch(Exception){}
                throw;
            }
        }
        internal IPenCore Open(int mode,Parameters parameters){
            try{return Create(mode,parameters);}
            catch(Exception e){
                if(!Custom)throw;
                Forget("自定义核心初始化失败。"+Explain(e));
                Builtin();
                return Create(mode,parameters);
            }
        }
        // A crash, kill or startup failure must leave the flag intact. No finalizer.
        internal void CleanExit(){
            if(armed){
                try{if(File.Exists(marker))File.Delete(marker);}
                catch(Exception){Log("异常退出标记无法清理，下次将安全启动。");}
            }
        }
    }
}
