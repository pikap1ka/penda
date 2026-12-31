// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Penda.Contracts;

namespace Penda {
    // Desktop host. The adapter has a separate choice, snapshot and failure guard.
    sealed class AdapterManager : IDisposable {
        internal const string Library="Penda.Device.dll", Profile="pen.pendadevice";
        const string Entry="Penda.Device.Decoder";
        internal readonly string Folder;
        readonly string builtin,selection,marker;
        readonly CoreHost owner;
        IDeviceAdapter decoder;
        bool armed,changed;
        internal static AdapterManager Current;
        internal string Label="内置识别",Source="",Reason="",Next="";
        internal int Decoded,Unmatched;
        internal bool SawPressure;
        internal sealed class Selection {
            internal readonly string Origin,Hash,Name;
            internal readonly byte[] Data;
            internal Selection(string path,bool config) {
                Origin=CoreImage.LocalPath(path);
                Name=config?Profile:Library;
                if(config?!Path.GetExtension(Origin).Equals(".pendadevice",StringComparison.OrdinalIgnoreCase):
                    !Path.GetFileName(Origin).Equals(Library,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("请选择 .pendadevice 配置或 Penda.Device.dll 模块。");
                using(var s=File.OpenRead(Origin)){
                    if(s.Length<1||s.Length>(config?8192:8388608))throw new InvalidDataException("配置应在 8 KB 内，模块应在 8 MB 内。");
                    using(var r=new BinaryReader(s))Data=r.ReadBytes((int)s.Length);
                }
                using(var sha=SHA256.Create())Hash=BitConverter.ToString(sha.ComputeHash(Data)).Replace("-","");
            }
        }
        internal AdapterManager(CoreHost host,string app){
            owner=host;
            Folder=CoreImage.LocalPath(Path.Combine(host.Data,"device"));
            selection=Path.Combine(Folder,"selection.txt");
            marker=Path.Combine(Folder,"running.flag");
            builtin=Path.Combine(app,"builtin",Library);
            if(host.SafeMode||File.Exists(marker)){
                Disarm(host.SafeMode?"已安全启动，跳过设备适配。":"上次适配会话异常结束，已恢复内置识别。");
                RemoveFlag();
                return;
            }
            if(!File.Exists(selection))return;
            try{
                if(new FileInfo(CoreImage.LocalPath(selection)).Length>4096)throw new InvalidDataException("设备选择记录过长。");
                var a=File.ReadAllLines(selection);
                if(a.Length!=3||(a[0]!=Library&&a[0]!=Profile)||a[1].Length!=64||
                    !Array.TrueForAll(a[1].ToCharArray(),Uri.IsHexDigit))throw new InvalidDataException("设备选择记录无效。");
                var selected=new Selection(Path.Combine(Folder,a[1],a[0]),a[0]==Profile);
                if(a[1]!=selected.Hash)throw new InvalidDataException("设备适配文件已变化，请重新选择。");
                CoreImage.Replace(marker,Encoding.ASCII.GetBytes(a[1])); armed=true;
                decoder=Create(selected);
                Label=(a[0]==Profile?"配置 · ":"模块 · ")+decoder.Id;
                Source=a[2];
            }catch(Exception e){Disarm("设备适配启动失败，已恢复内置识别。"+CoreHost.Explain(e));}
        }
        // Metadata checks run in a new domain to allow same-identity updates.
        static Assembly Resolve(object sender,ResolveEventArgs args){
            if(args.Name==typeof(IDeviceAdapter).Assembly.FullName)return Assembly.ReflectionOnlyLoadFrom(typeof(IDeviceAdapter).Assembly.Location);
            return null;
        }
        static void Inspect(){
            var a=Assembly.ReflectionOnlyLoad((byte[])AppDomain.CurrentDomain.GetData("bytes"));
            if(a.GetName().Name!="Penda.Device"||a.GetName().Version!=new Version(1,0,0,0)||
               !Array.Exists(a.GetReferencedAssemblies(),r=>r.FullName==typeof(IDeviceAdapter).Assembly.FullName))
                throw new InvalidDataException("不是兼容的设备模块。需要 Penda.Device 1.0.0.0。");
            AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve+=Resolve;
            try{
                var t=a.GetType(Entry,false,false);
                if(t==null||!t.IsPublic||!t.IsSealed||t.IsAbstract||t.ContainsGenericParameters||
                    t.GetConstructor(Type.EmptyTypes)==null||!Array.Exists(t.GetInterfaces(),i=>i.AssemblyQualifiedName==typeof(IDeviceAdapter).AssemblyQualifiedName))
                    throw new InvalidDataException("设备模块缺少 Penda.Device.Decoder 入口。");
            }finally{AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve-=Resolve;}
        }
        static void Check(Selection f){
            var d=AppDomain.CreateDomain("Device metadata",null,new AppDomainSetup{ApplicationBase=Path.GetDirectoryName(typeof(AdapterManager).Assembly.Location)});
            try{d.SetData("bytes",f.Data);d.DoCallBack(Inspect);}finally{AppDomain.Unload(d);}
        }
        IDeviceAdapter Create(Selection item){
            bool config=item.Name==Profile;
            var dll=config?new Selection(builtin,false):item;
            Check(dll);
            var type=Assembly.Load(dll.Data).GetType(Entry,true,false);
            if(!typeof(IDeviceAdapter).IsAssignableFrom(type))throw new InvalidDataException("设备接口类型不一致。");
            var plugin=(IDeviceAdapter)Activator.CreateInstance(type);
            try{
                if(plugin.ApiVersion!=1)throw new InvalidDataException("需要设备 API 1。");
                using(var stream=config?new MemoryStream(item.Data,false):null)plugin.Initialize(stream);
                string id=plugin.Id;
                if(String.IsNullOrWhiteSpace(id)||id.Length>96||Array.Exists(id.ToCharArray(),Char.IsControl))
                    throw new InvalidDataException("设备模块标识无效。");
                return plugin;
            }catch{try{plugin.Dispose();}catch{}throw;}
        }
        internal void Install(Selection item){
            if(item.Name==Library)Check(item);
            else using(Create(item)){} // Validate data now, exclusively with the bundled parser.
            CoreImage.Replace(Path.Combine(Folder,item.Hash,item.Name),item.Data);
            CoreImage.Replace(selection,Encoding.UTF8.GetBytes(item.Name+"\n"+item.Hash+"\n"+item.Origin));
            changed=true;Next="已保存 "+Path.GetFileName(item.Origin)+"，重启后生效。";
        }
        internal void Restore(){
            if(File.Exists(selection))File.Delete(selection);
            changed=true;Next="重启后使用内置识别。声音核心不变。";
        }
        void Disarm(string message){
            Reason=message;
            if(!changed)try{if(File.Exists(selection))File.Delete(selection);}catch{Reason+=" 选择记录未清除，请检查写权限。";}
            var d=decoder;decoder=null;
            if(d!=null)try{d.Dispose();}catch{}
            Label="内置识别";Source="";
            if(!owner.SafeMode)owner.Log("设备适配已回退。");
        }
        static bool Unit(double v){return v>=0&&v<=1;}
        internal bool Accepts(DeviceInfo d){
            if(decoder==null||d.Page!=13||(d.Usage!=1&&d.Usage!=2)||d.Length<8||d.Length>1024||
               d.Vendor<1||d.Vendor>65535||d.Product<0||d.Product>65535)return false;
            try{return decoder.Supports(d);}
            catch(Exception e){Disarm("适配器未能识别设备，已恢复内置。"+CoreHost.Explain(e));return false;}
        }
        internal bool Decode(DeviceInfo d,IntPtr pointer,uint count,out DecodedPen pen){
            pen=default(DecodedPen);
            if(pointer==IntPtr.Zero||count!=d.Length||!Accepts(d))return false;
            try{
                var bytes=new byte[d.Length];
                Marshal.Copy(pointer,bytes,0,bytes.Length);
                DecodedPen sample;
                if(!decoder.TryDecode(d,bytes,out sample)){Unmatched++;return false;}
                var x=sample.Extras;
                if(!Unit(sample.X)||!Unit(sample.Y)||!Unit(sample.Pressure)||
                     !(Math.Abs(x.TiltX)<=90&&Math.Abs(x.TiltY)<=90&&x.Rotation>=0&&x.Rotation<=360)||
                     (x.Buttons&~3)!=0||((int)x.Available&~15)!=0)throw new InvalidDataException("适配器读数越界。");
                if((x.Available&PenFeatures.Tilt)==0)x.TiltX=x.TiltY=0;
                if((x.Available&PenFeatures.Rotation)==0)x.Rotation=0;
                if((x.Available&PenFeatures.Buttons)==0)x.Buttons=0;
                if((x.Available&PenFeatures.Eraser)==0)x.Eraser=false;
                sample.Extras=x;
                pen=sample;Decoded++;SawPressure|=sample.Pressure>0;
                return true;
            }catch(Exception e){Disarm("设备解码异常，已恢复内置识别。"+CoreHost.Explain(e));return false;}
        }
        void RemoveFlag(){try{if(File.Exists(marker))File.Delete(marker);}catch{owner.Log("无法清除设备恢复标记。");}}
        public void Dispose(){
            if(Current==this)Current=null;
            var d=decoder;decoder=null;
            if(d!=null)try{d.Dispose();}catch(Exception e){owner.LogFailure("device-dispose",e);}
            if(armed)RemoveFlag();
        }
    }
}
