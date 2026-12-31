// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Penda {
    // Digitizer, pen and the Wacom professional digitizer collection.
    sealed partial class PenInput : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Registration {
            public ushort Page, Usage;
            public uint Flags;
            public IntPtr Target;
        }
        [StructLayout(LayoutKind.Sequential)] struct Device {
            public IntPtr Handle;
            public uint Type;
        }
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Registration[] ids,uint count,uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] Device[] list,ref uint count,uint size);
        [DllImport("user32.dll",EntryPoint="GetRawInputDeviceInfoW")] static extern uint Info(IntPtr h,uint cmd,IntPtr data,ref uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h,uint cmd,IntPtr data,ref uint size,uint header);
        [DllImport("hid.dll")] static extern int HidP_GetSpecificValueCaps(int type,ushort page,ushort link,ushort usage,IntPtr caps,ref ushort count,IntPtr descriptor);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data,IntPtr caps);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type,ushort page,ushort link,ushort usage,out uint value,IntPtr descriptor,IntPtr report,uint length);
        const int Success=0x110000;
        internal enum Format { Ignore, Standard, ProUsb, ProBluetooth, Profile }
        internal static Format Classify(int vendor,int product,int page,int usage){
            // All vendors may expose a standard digitizer or pen. Never open
            // a touchscreen, mouse or arbitrary vendor collection.
            if(page==13&&(usage==1||usage==2))return Format.Standard;
            if(vendor==0x056a){
                if(product==0x03f7&&page==0xff00&&usage==10)return Format.ProUsb;
                if(product==0x03f8&&page==0xff0d&&usage==1)return Format.ProBluetooth;
            }
            return Tablet.IsVendorPen(vendor,product,page,usage)||Tablet.Candidate(vendor,product,page,usage)?Format.Profile:Format.Ignore;
        }
        internal sealed class Axis {
            public ushort Page,Usage,Link;
            public byte Report;
            public ushort Bits;
            public int Min,Max;
            public bool Normalize(uint raw,out double value){
                value=0;
                long sample=raw;
                if(Min<0&&Bits>0&&Bits<=32){
                    int shift=32-Bits;
                    sample=unchecked((int)(raw<<shift))>>shift;
                }
                if(sample<Min||sample>Max||Max<=Min)return false;
                value=(sample-(double)Min)/(Max-(double)Min);
                return true;
            }
            public bool Read(IntPtr data,IntPtr report,uint length,out double value){
                PenReject ignore=PenReject.Field;
                return ReadTracked(data,report,length,out value,PenReject.Field,ref ignore);
            }
            public bool ReadTracked(IntPtr data,IntPtr report,uint length,out double value,PenReject invalid,ref PenReject cause){
                uint raw;
                value=0;
                if(HidP_GetUsageValue(0,Page,Link,Usage,out raw,data,report,length)!=Success)return false;
                if(Normalize(raw,out value))return true;
                cause=invalid;return false;
            }
            public static Axis Match(List<Axis> axes,Axis pressure){
                Axis unique=null;
                int count=0;
                foreach(var a in axes)if(a.Report==pressure.Report){
                    if(a.Link==pressure.Link)return a;
                    unique=a;count++;
                }
                return count==1?unique:null;
            }
        }
        sealed class Layout {
            public Axis X,Y,P;
        }
        sealed class Pen : IDisposable {
            public IntPtr Data;
            public Format Kind;
            public Tablet Profile,Alternate;
            public long RawCount,SharedCount,DecodedCount,DuplicateCount,PositiveCount;
            public int OpenError;
            public TrialPackets TrialPrevious;
            public bool TrialReady;
            public string TrialName;
            public HidStats Stats;
            internal PressureRange Range;
            internal InputCounts Issues;
            internal void Reject(PenReject reason){
                Issues.Reject(reason);
                if(Stats!=null)Stats.issues.Reject(reason);
            }
            public int Slot;
            public uint ReportBytes;
            public IntPtr Handle;
            public string Path,Label,Key,Model; public int Vendor,Product,Collection,Page;
            public LocalPenProfile Packet;
            public string Binding;
            public int Bytes;
            public bool Learned {get{return Packet!=null&&Packet.Learned;}}
            public SharedPen Reader;
            public int Retry;
            public double RetryAt;
            public bool Received,Pressed,Custom,Adapted;
            public Action<IntPtr,uint> Consume;
            public double LastShared=-1000,LastPositive=-1,LastSharedPressure=-1000,RawPressureAt=-1000;
            public int LastReport=-1;
            public int PositiveReport;
            public readonly List<Layout> Layouts=new List<Layout>();
            public void Close(){
                if(Reader!=null){Reader.Dispose();Reader=null;}
                LastShared=LastSharedPressure=RawPressureAt=-1000;
            }
            public void Dispose(){Close();Marshal.FreeHGlobal(Data);Data=IntPtr.Zero;}
            public List<Axis> Find(ushort page,ushort usage){
                var found=new List<Axis>();
                ushort count=64;
                var caps=Marshal.AllocHGlobal(72*count);
                try{
                    if(HidP_GetSpecificValueCaps(0,page,0,usage,caps,ref count,Data)!=Success)return found;
                    for(int i=0;i<count;i++){
                        var c=IntPtr.Add(caps,72*i);
                        int min=Marshal.ReadInt32(c,40),max=Marshal.ReadInt32(c,44);
                        if(max<=min)continue;
                        found.Add(new Axis{Page=page,Usage=usage,Link=(ushort)Marshal.ReadInt16(c,6),
                            Report=Marshal.ReadByte(c,2),Bits=(ushort)Marshal.ReadInt16(c,18),Min=min,Max=max});
                    }
                    return found;
                }finally{Marshal.FreeHGlobal(caps);}
            }
            public static Pen Open(IntPtr handle,List<Tablet> identified=null,LocalPenProfile custom=null,bool scan=false,bool inspect=false){
                Format kind;
                int vendor,product,page,usage;
                uint n=32;
                var info=Marshal.AllocHGlobal(32);
                try{
                    Marshal.WriteInt32(info,32);
                    if(Info(handle,0x2000000b,info,ref n)!=32)return null;
                    page=(ushort)Marshal.ReadInt16(info,20);
                    usage=(ushort)Marshal.ReadInt16(info,22);
                    vendor=Marshal.ReadInt32(info,8);product=Marshal.ReadInt32(info,12);
                    kind=Classify(vendor,product,page,usage);
                    if(kind==Format.Ignore){
                        // A supported model can expose its identity without
                        // granting a usable pen interface. Never read that collection.
                        if(identified!=null){
                            var known=Tablet.Find(vendor,product);
                            if(known!=null&&!identified.Contains(known))identified.Add(known);
                        }
                        return null;
                    }
                }finally{Marshal.FreeHGlobal(info);}
                n=0;
                if(Info(handle,0x20000005,IntPtr.Zero,ref n)!=0||n==0||n>1048576)return null;
                string path=DevicePath(handle);
                var pen=new Pen{Data=Marshal.AllocHGlobal((int)n),Kind=kind,Handle=handle,Path=path,Vendor=vendor,Product=product,Page=page,Collection=usage,Key=DeviceChoice.Key("hid",path)};
                if(Info(handle,0x20000005,pen.Data,ref n)==uint.MaxValue){pen.Dispose();return null;}
                int bytes=0;
                var headerCaps=Marshal.AllocHGlobal(128);
                try{if(HidP_GetCaps(pen.Data,headerCaps)==Success)bytes=(ushort)Marshal.ReadInt16(headerCaps,4);}
                finally{Marshal.FreeHGlobal(headerCaps);}
                string firmware;
                var profile=Tablet.Resolve(vendor,product,path,bytes,out pen.Alternate,out firmware);
                if(pen.Alternate!=null){
                    pen.Alternate=Tablet.ForCollection(pen.Alternate,vendor,product,page,usage);
                    profile=pen.Alternate;
                }
                if(vendor==0x256c&&product==0x8251&&kind==Format.Standard&&usage==2&&bytes==10){
                    var axesX=pen.Find(1,48);var axesY=pen.Find(1,49);var ps=pen.Find(13,48);
                    if(axesX.Count==1&&axesY.Count==1&&ps.Count==1&&ps[0].Report==2&&
                       axesX[0].Report==2&&axesY[0].Report==2&&axesX[0].Link==ps[0].Link&&axesY[0].Link==ps[0].Link)
                        profile=Tablet.Frego(axesX[0].Max,axesY[0].Max,ps[0].Max);
                }
                if(kind==Format.Profile&&pen.Alternate!=null&&!pen.Alternate.AcceptsCollection(vendor,product,page,usage)){
                    pen.Dispose();return null;
                }
                if(kind==Format.Standard&&Tablet.Q8W!=null&&vendor==0x28bd&&product==0x946){
                    var ps=pen.Find(13,48);
                    if(ps.Count==1&&ps[0].Max>1&&Tablet.IsQ8W(vendor,product,page,usage,bytes,ps[0].Report))profile=Tablet.Q8W;
                }
                if(identified!=null&&profile!=null&&!identified.Contains(profile))identified.Add(profile);
                pen.Bytes=bytes;
                if(!inspect&&!scan&&kind==Format.Standard&&AdapterManager.Current!=null)
                    pen.Adapted=AdapterManager.Current.Accepts(new Penda.Contracts.DeviceInfo(vendor,product,page,usage,bytes));
                bool wantsLearned=custom!=null&&custom.Learned&&custom.Matches(vendor,product,page,usage);
                if(inspect||wantsLearned){
                    if(kind==Format.Profile&&pen.Alternate==null&&page==0xff00&&vendor==0x256c&&bytes==12)
                        pen.Binding=LocalPenProfile.PenFamily(vendor,product,page,usage,bytes,firmware);
                    if(kind==Format.Standard&&usage==2&&profile==null&&vendor>0&&product>0&&bytes>=8&&bytes<=32)
                        pen.Binding=LocalPenProfile.DescriptorKey(pen.Data,(int)n);
                }
                if(wantsLearned&&custom.Bound(vendor,product,page,usage,bytes,pen.Binding)){
                    pen.Packet=custom;pen.Custom=true;
                }
                if(kind==Format.Profile&&(profile==null||profile.Layout==0||profile.Passive&&pen.Alternate==null)&&
                    !pen.Learned&&!(inspect&&pen.Binding!=null)){pen.Dispose();return null;}
                string label=kind==Format.ProBluetooth?"Wacom 蓝牙":kind==Format.ProUsb?"Wacom USB":
                    path!=null&&path.IndexOf("{00001812-",StringComparison.OrdinalIgnoreCase)>=0?"蓝牙 HID":"HID";
                string model=String.Format("{0:X4}:{1:X4}",vendor,product);
                if(profile!=null&&kind!=Format.ProUsb&&kind!=Format.ProBluetooth)label=profile.Model;
                pen.Profile=profile;pen.Label=label;pen.Model=model;
                if(kind==Format.Profile)pen.Range=PressureRange.For(vendor,product,page,usage,profile,pen.Alternate);
                {
                    if(inspect)return pen;
                    if(pen.Learned){pen.Label+=" · 五步配置";return pen;}
                    if(kind!=Format.Standard){
                        if(custom!=null&&custom.Packet&&!custom.Learned&&custom.Matches(vendor,product,page,usage)&&custom.ValidPacket(profile)){
                            var caps=Marshal.AllocHGlobal(128);
                            try{
                                if(HidP_GetCaps(pen.Data,caps)==Success&&(ushort)Marshal.ReadInt16(caps,4)==custom.Length){
                                    pen.Packet=custom;pen.Custom=true;pen.Label+=" · 本地笔压";
                                }
                            }finally{Marshal.FreeHGlobal(caps);}
                        }
                        return pen;
                    }
                    if(custom!=null&&!custom.Packet&&custom.Matches(vendor,product,page,usage)){
                        var x=custom.Select(pen.Find(custom.X.Page,custom.X.Usage),custom.X);
                        var y=custom.Select(pen.Find(custom.Y.Page,custom.Y.Usage),custom.Y);
                        var pressure=custom.Select(pen.Find(custom.Pressure.Page,custom.Pressure.Usage),custom.Pressure);
                        if(x!=null&&y!=null&&pressure!=null&&(long)pressure.Max-pressure.Min>1){
                            pen.Layouts.Add(new Layout{X=x,Y=y,P=pressure});pen.Custom=true;pen.Label="已导入设备配置";return pen;
                        }
                    }
                    var xs=pen.Find(1,48);var ys=pen.Find(1,49);
                    foreach(var pressure in pen.Find(13,48)){
                        if(scan){
                            // Offer distinct linked axis pairs even if automatic matching is ambiguous.
                            foreach(var horizontal in xs)foreach(var vertical in ys){
                                if(horizontal.Report==pressure.Report&&vertical.Report==pressure.Report&&
                                   horizontal.Link==vertical.Link&&pen.Layouts.Count<64)
                                    pen.Layouts.Add(new Layout{X=horizontal,Y=vertical,P=pressure});
                            }
                        }
                        var x=Axis.Match(xs,pressure);var y=Axis.Match(ys,pressure);
                        if(x!=null&&y!=null&&(long)pressure.Max-pressure.Min>1)
                            pen.Layouts.Add(new Layout{X=x,Y=y,P=pressure});
                    }
                    if(pen.Layouts.Count>0||pen.Adapted)return pen;
                    if(profile!=null&&profile.Layout!=0&&(!profile.Passive||pen.Alternate!=null)){
                        pen.Kind=Format.Profile;return pen;
                    }
                }
                pen.Dispose();return null;
            }
        }
        readonly Dictionary<IntPtr,Pen> pens=new Dictionary<IntPtr,Pen>();
        readonly HashSet<IntPtr> removed=new HashSet<IntPtr>();
        readonly HwndSource source;
        readonly uint header=(uint)(8+2*IntPtr.Size);
        IntPtr buffer=IntPtr.Zero;
        uint capacity;
        bool registered;
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();

        bool proRegistered,btRegistered,xpRegistered,vendorRegistered;
        static bool VendorStream(Pen p){
            if(p.Learned)return p.Kind==Format.Profile&&p.Page==0xff00&&p.Collection==1&&p.Binding!=null;
            return p.Kind==Format.Profile&&p.Page==0xff00&&p.Collection==1&&p.Alternate!=null&&
                   p.Profile==p.Alternate&&p.Profile.AcceptsCollection(p.Vendor,p.Product,p.Page,p.Collection);
        }
        // This is a process-local TLC subscription, not a device mode change.
        // Register only when an enumerated, selected pen matches the full layout.
        void RefreshVendorStream(){
            if(!registered&&(analysis==null||!analysis.PreviewRegistration))return;
            bool needed=analysis!=null&&analysis.NeedsVendor;
            foreach(var p in pens.Values)if(VendorStream(p)){needed=true;break;}
            if(needed==vendorRegistered)return;
            if(Extra(needed?source.Handle:IntPtr.Zero,needed?0x2100u:1u,0xff00,1))vendorRegistered=needed;
        }
        public string Selected;
        internal List<LocalPenProfile> LocalProfiles(){
            var result=new List<LocalPenProfile>();
            uint n=0,size=(uint)Marshal.SizeOf(typeof(Device));
            if(GetRawInputDeviceList(null,ref n,size)!=0||n==0||n>8192)return result;
            var devices=new Device[n];
            uint found=GetRawInputDeviceList(devices,ref n,size);
            if(found>devices.Length)return result;
            for(int i=0;i<found;i++)if(devices[i].Type==2){
                using(var p=Pen.Open(devices[i].Handle,null,null,true)){
                    if(p==null||p.Kind!=Format.Standard||p.Key==null)continue;
                    // The generator describes fields advertised by Windows. It does not infer a private packet layout.
                    foreach(var layout in p.Layouts){
                        var profile=LocalPenProfile.Create(p.Vendor,p.Product,p.Collection,layout.X,layout.Y,layout.P);
                        if(profile==null||result.Exists(v=>v.Json==profile.Json))continue;
                        if(profile.Select(p.Find(profile.X.Page,profile.X.Usage),profile.X)!=null&&
                           profile.Select(p.Find(profile.Y.Page,profile.Y.Usage),profile.Y)!=null&&
                           profile.Select(p.Find(profile.Pressure.Page,profile.Pressure.Usage),profile.Pressure)!=null){
                            Pen active;
                            if(pens.TryGetValue(p.Handle,out active)&&active.Pressed&&active.PositiveReport==profile.Report&&
                               active.Layouts.Exists(a=>a.P.Report==profile.Report&&a.P.Link==profile.Pressure.Link&&a.P.Page==profile.Pressure.Page&&a.P.Usage==profile.Pressure.Usage)){
                                profile.VerifiedPressure=true;result.Insert(0,profile);
                            }else result.Add(profile);
                        }
                    }
                }
            }
            return result;
        }
        internal static bool Supports(LocalPenProfile profile){
            bool matched;
            Devices(null,profile,out matched);
            return matched;
        }
        public static List<DeviceChoice> Devices(List<Tablet> identified){
            bool matched;
            return Devices(identified,LocalPenProfile.Load(),out matched);
        }
        static List<DeviceChoice> Devices(List<Tablet> identified,LocalPenProfile profile,out bool matched){
            matched=false;
            var list=new List<DeviceChoice>();
            uint n=0,size=(uint)Marshal.SizeOf(typeof(Device));
            if(GetRawInputDeviceList(null,ref n,size)!=0||n==0)return list;
            var devices=new Device[n];
            uint found=GetRawInputDeviceList(devices,ref n,size);
            if(found>devices.Length)return list;
            for(int i=0;i<found;i++)if(devices[i].Type==2){
                using(var p=Pen.Open(devices[i].Handle,identified,profile)){
                    if(p==null||p.Key==null)continue;
                    string name=p.Profile==null?SharedPen.Product(p.Path)??p.Label:p.Profile.Name+
                        (p.Kind==Format.Standard?" · HID":p.Kind==Format.Profile?" · 专用":p.Kind==Format.ProUsb?" · USB":" · 蓝牙");
                    if(p.Adapted)name="独立适配 · "+name;
                    if(p.Custom){matched=true;name="本地配置 · "+name;}
                    if(p.Vendor==0x00ff&&p.Product==0xbacc&&p.Layouts.Count>0)name="共享笔接口 · 报告 "+p.Layouts[0].P.Report+(p.Custom?" · 本地配置":""); int top=0;
                    foreach(var layout in p.Layouts)top=Math.Max(top,layout.P.Max);
                    list.Add(new DeviceChoice(p.Key,p.Profile==null?name+"  ("+p.Model+")":name,p.Model,
                        p.Learned?p.Packet.Maximum:p.Kind==Format.Standard?top:p.Kind==Format.Profile?p.Profile.Maximum:8191,
                        p.Profile==null?"":p.Profile.Kind+" "+name,p.Profile,p.Custom));
                }
            }
            return list;
        }
        public Action<int,string,IntPtr,double,double,double> Sample;
        // Only expose the current session's signal state, never device paths.
        static string ReadRoute(Pen p){
            if(p.Reader!=null)return "共享读取";
            if(p.OpenError==5||p.OpenError==32)return "共享受限";
            if(p.OpenError<0)return "共享未参与";
            if(p.OpenError>0)return "共享未打开("+p.OpenError+")";
            return p.RetryAt>0?"共享重试中":"共享未连接";
        }
        public string InputStatus(string key){
            foreach(var p in pens.Values)if(p.Key==key){
                string route=ReadRoute(p);
                if(VendorStream(p))route+=vendorRegistered?" · 专用原始已注册":" · 专用原始未注册";
                return route+(p.Pressed?"·有笔压":p.Received?"·未见笔压":p.ReportBytes>0?"·未解析":"·未收到数据")+
                    String.Format("  原始 {0} / 共享 {1} / 已解析 {2} / 长度 {3}",p.RawCount,p.SharedCount,p.DecodedCount,p.ReportBytes)+p.Issues.ToString()+
                    (p.Range!=null&&p.Range.Confirmed?" · 本次自适应上限 "+p.Range.Limit:"");
            }
            return null;
        }
        public Action Changed;
        public bool Connected {get{foreach(var p in pens.Values)if(p.Reader!=null)return true;return false;}}
        public bool ProConnected {get{foreach(var p in pens.Values)if(p.Kind!=Format.Standard&&p.Reader!=null)return true;return false;}}
        public string Available {
            get{
                bool bt=false,usb=false;
                Tablet model=null;
                foreach(var p in pens.Values){
                    if(p.Profile!=null){
                        if(model!=null&&model.Name!=p.Profile.Name)return "多台设备";
                        model=p.Profile;
                    }
                    if(p.Kind==Format.ProBluetooth)bt=true;
                    if(p.Kind==Format.ProUsb)usb=true;
                }
                if(bt&&usb)return "蓝牙 / USB";
                if(bt)return "Wacom 蓝牙";
                if(usb)return "Wacom USB";
                if(model!=null)return model.Model;
                return pens.Count>0?"HID":"";
            }
        }
        public Action ReaderRecovered;
        internal static int RetryDelay(int attempt){
            return attempt<1?750:attempt==1?2500:attempt==2?8000:0;
        }
        public void Poll(){
            if(!registered)return;
            bool lost=removed.Count!=0;
            if(lost)recovery.Lost(clock.Elapsed.TotalMilliseconds);
            foreach(var handle in removed){
                if(VendorStream(pens[handle]))recovery.Vendor=true;
                pens[handle].Dispose();
                pens.Remove(handle);
            }
            removed.Clear();
            if(lost)RefreshVendorStream();
            double time=clock.Elapsed.TotalMilliseconds;
            bool recovered=false;
            foreach(var p in pens.Values){
                if(p.Reader==null&&p.RetryAt>0&&time>=p.RetryAt){
                    p.RetryAt=0;
                    p.Reader=SharedPen.Open(p.Path,p.Data,p.Alternate!=null||VendorStream(p),out p.OpenError);
                    if(p.Reader!=null)recovered=true;
                    else if(RetryDelay(p.Retry)>0)p.RetryAt=time+RetryDelay(p.Retry++);
                }
                if(p.Reader!=null&&!p.Reader.Poll(p.Consume)){
                    p.Close();
                    if(RetryDelay(p.Retry)>0)p.RetryAt=time+RetryDelay(p.Retry++);
                    lost=true;
                }
            }
            if(lost&&Changed!=null)Changed();
            if(recovered&&ReaderRecovered!=null)ReaderRecovered();
            if(recovery.Waiting)RecoverRemoved(time);
        }
        internal static bool ReadPro(IntPtr report,uint length,out double x,out double y,out double p){
            // On this tablet the standard HID pressure field tracks hover motion.
            // Its DC report has full 13-bit normal pressure in bytes 10 and 11.
            x=y=p=0;
            if(length!=193||Marshal.ReadByte(report)!=0xdc)return false;
            int force=(ushort)Marshal.ReadInt16(report,10);
            if(force>8191)return false;
            x=(ushort)Marshal.ReadInt16(report,4)/52600.0;
            y=(ushort)Marshal.ReadInt16(report,7)/29600.0;
            p=force/8191.0;
            return true;
        }
        internal static bool ReadBluetooth(IntPtr report,uint length,out double x,out double y,out double p){
            x=y=p=0;
            // PTK-670 LE. Only the pen packet carries pressure. The 1B
            // status packet is also 71 bytes and must not end a stroke.
            if(length!=71||Marshal.ReadByte(report)!=0x1a)return false;
            int force=(ushort)Marshal.ReadInt16(report,9);
            int px=(ushort)Marshal.ReadInt16(report,4);
            int py=((ushort)Marshal.ReadInt16(report,7)<<4)|(Marshal.ReadByte(report,6)>>4);
            if(force>8191||px>52600||py>29600)return false;
            x=px/52600.0;y=py/29600.0;p=force/8191.0;
            return true;
        }
        System.Diagnostics.Stopwatch traceClock;
        public void Trace(InputSlice slice,System.Diagnostics.Stopwatch timer){
            traceClock=timer;
            foreach(var p in pens.Values)
                p.Stats=slice==null?null:slice.Add(p.Slot,p.Model+" "+p.Kind+(p.Reader==null?"":" 共享通道"));
        }
        internal static bool Suppressed(int prior,int current,double age){
            return prior==current&&age>=0&&age<36;
        }
        void Decode(Pen pen,IntPtr report,uint length,bool shared){
            if(shared&&analysis!=null)analysis.Raw(pen.Handle,report,length,true);
            if(shared)pen.SharedCount++;else pen.RawCount++;
            pen.ReportBytes=length;
            double now=clock.Elapsed.TotalMilliseconds;
            if(pen.Stats!=null){
                if(shared)pen.Stats.shared++;else pen.Stats.raw++;
                pen.Stats.length=length;
            }
            if(length==0||report==IntPtr.Zero){pen.Reject(PenReject.Format);return;}
            int reportNumber=Marshal.ReadByte(report);
            if(FromAdapter(pen,report,length,shared,now,reportNumber))return;
            double x,y,p;
            int channel=0;
            PenReject cause=PenReject.Format;
            bool recovered=false;
            if(pen.Page==0xff00&&pen.Collection==1&&VendorStream(pen)&&
                (pen.Learned?length!=pen.Packet.Length:!pen.Profile.Fits((int)length))){
                pen.Reject(PenReject.Format);
                if(pen.Range!=null)pen.Range.Break(shared);
                return;
            }
            if(pen.Learned){
                if(!pen.Packet.DecodeLearned(report,length,out x,out y,out p)){pen.Reject(PenReject.Format);return;}
                Deliver(pen,channel,shared,now,x,y,p,reportNumber);return;
            }
            if(pen.Packet!=null&&length==pen.Packet.Length&&Marshal.ReadByte(report)==pen.Packet.Report){
                if(!VendorXY(pen,report,length,out x,out y)){pen.Reject(PenReject.Format);return;}
                if(!pen.Packet.ReadPressure(report,length,out p)){pen.Reject(PenReject.Pressure);return;}
            }else if(pen.Kind==Format.Profile){
                bool valid=pen.Profile.DecodeChecked(report,length,out x,out y,out p,out cause);
                if(pen.Range==null){
                    if(!valid){pen.Reject(cause);return;}
                }else{
                    // Only pressure may exceed the baseline. Never reinterpret a bad ID, coordinate or status.
                    if(!valid&&cause!=PenReject.Pressure){pen.Range.Break(shared);pen.Reject(cause);return;}
                    int value=(ushort)Marshal.ReadInt16(report,6);
                    if(!pen.Range.Normalize(value,shared,now,out p)){
                        pen.Reject(value>16383?PenReject.Pressure:PenReject.Pending);return;
                    }
                    recovered=value>pen.Profile.Maximum;
                }
            }else if(pen.Kind==Format.ProUsb){
                if(!ReadPro(report,length,out x,out y,out p)){pen.Reject(length==193&&reportNumber==0xdc?PenReject.Pressure:PenReject.Format);return;}
            }else if(pen.Kind==Format.ProBluetooth){
                if(!ReadBluetooth(report,length,out x,out y,out p)){
                    if(length==71&&reportNumber==0x1a)cause=(ushort)Marshal.ReadInt16(report,9)>8191?PenReject.Pressure:PenReject.Coordinate;
                    pen.Reject(cause);return;
                }
            }else{
                int id=reportNumber;
                bool nativeReport=false;
                cause=PenReject.Field;
                foreach(var layout in pen.Layouts){
                    if(layout.P.Report!=id)continue;
                    nativeReport=true;
                    if(!layout.P.ReadTracked(pen.Data,report,length,out p,PenReject.Pressure,ref cause)||
                       !layout.X.ReadTracked(pen.Data,report,length,out x,PenReject.Coordinate,ref cause)||
                       !layout.Y.ReadTracked(pen.Data,report,length,out y,PenReject.Coordinate,ref cause))continue;
                    Deliver(pen,shared?1:3,shared,now,x,y,p,reportNumber);
                    return;
                }
                // Use a validated secondary format only when no standard field decoded this report.
                if(nativeReport){pen.Reject(cause);return;}
                cause=PenReject.Format;
                if(pen.Custom||pen.Alternate==null||!pen.Alternate.DecodeChecked(report,length,out x,out y,out p,out cause)){
                    pen.Reject(cause);return;
                }
            }
            Deliver(pen,channel,shared,now,x,y,p,reportNumber,recovered);
        }
        void Deliver(Pen pen,int channel,bool shared,double now,double x,double y,double p,int reportNumber,bool recovered=false){
            // A live shared collection can emit only hover while Raw Input still carries pressure.
            // Prefer shared events normally. Hand over only after its pen pressure has gone stale.
            bool same=reportNumber==pen.LastReport;
            if(shared&&(!same||p>0))pen.RawPressureAt=-1000;
            bool rawActive=same&&now-pen.RawPressureAt<36;
            bool recentShared=!shared&&Suppressed(pen.LastReport,reportNumber,now-pen.LastShared);
            if(recentShared&&p>0&&now-pen.LastSharedPressure>80)rawActive=true;
            if((recentShared&&!rawActive)||(shared&&rawActive&&p==0)){
                pen.DuplicateCount++;
                if(pen.Stats!=null)pen.Stats.duplicates++;
                return;
            }
            if(!shared&&rawActive)pen.RawPressureAt=p>0?now:-1000;
            if(shared&&p>0)pen.LastSharedPressure=now;
            if(recovered){pen.Issues.Recovered++;if(pen.Stats!=null)pen.Stats.issues.Recovered++;}
            if(p==0&&pen.Range!=null)pen.Range.Lift();
            pen.DecodedCount++;
            if(pen.Stats!=null)pen.Stats.Sample(x,y,p,traceClock.ElapsedMilliseconds);
            pen.Received=true;
            if(p>0){pen.PositiveCount++;pen.Pressed=true;pen.LastPositive=now;pen.PositiveReport=reportNumber;}
            if(shared){pen.LastShared=now;pen.LastReport=reportNumber;}
            if(shared)pen.Retry=0;
            if(Sample!=null)Sample(channel,pen.Label,pen.Handle,x,y,p);
        }
        internal static string DevicePath(IntPtr handle){
            uint n=0;
            if(Info(handle,0x20000007,IntPtr.Zero,ref n)!=0||n==0||n>4096)return null;
            var ptr=Marshal.AllocHGlobal((int)n*2);
            try{
                uint bytes=Info(handle,0x20000007,ptr,ref n);
                return bytes>0&&bytes<=n?Marshal.PtrToStringUni(ptr,(int)bytes).TrimEnd('\0'):null;
            }finally{Marshal.FreeHGlobal(ptr);}
        }
        public int Count {get{return pens.Count;}}
        public PenInput(HwndSource window){source=window;}
        // Start or a confirmed removal. Existing readers stay in place.
        void Scan(){
            uint n=0,size=(uint)Marshal.SizeOf(typeof(Device));
            if(GetRawInputDeviceList(null,ref n,size)!=0||n==0)return;
            var devices=new Device[n];
            uint found=GetRawInputDeviceList(devices,ref n,size);
            if(found>devices.Length)return;
            var custom=LocalPenProfile.Load();
            for(int i=0;i<found;i++){
                var d=devices[i];
                if(d.Type!=2||pens.ContainsKey(d.Handle))continue;
                var p=Pen.Open(d.Handle,null,custom);
                if(p==null)continue;
                if(Selected!=null&&p.Key!=Selected){p.Dispose();continue;}
                p.Consume=(report,length)=>Decode(p,report,length,true);
                p.Slot=1;
                foreach(var active in pens.Values)p.Slot=Math.Max(p.Slot,active.Slot+1);
                pens.Add(d.Handle,p);
                p.Reader=SharedPen.Open(p.Path,p.Data,p.Alternate!=null||VendorStream(p),out p.OpenError);
                if(p.Reader==null&&VendorStream(p))p.RetryAt=clock.Elapsed.TotalMilliseconds+RetryDelay(p.Retry++);
            }
        }
        static bool Register(IntPtr handle,uint flags){
            // Wacom can route its packets through Digitizer (01) instead of Pen (02).
            // Do not register touchscreens (04) or all usages on the page.
            var ids=new[]{
                new Registration{Page=13,Usage=1,Flags=flags,Target=handle},
                new Registration{Page=13,Usage=2,Flags=flags,Target=handle}
            };
            return RegisterRawInputDevices(ids,(uint)ids.Length,(uint)Marshal.SizeOf(typeof(Registration)));
        }
        public bool Start(){
            if(registered)return true;
            if(!Register(source.Handle,0x2100))return false;
            proRegistered=Extra(source.Handle,0x2100,0xff00,10);
            btRegistered=Extra(source.Handle,0x2100,0xff0d,1);
            xpRegistered=Extra(source.Handle,0x2100,0xff0a,1);
            source.AddHook(OnRaw);
            registered=true;
            Scan();
            RefreshVendorStream();
            return true;
        }
        static bool Extra(IntPtr window,uint flags,ushort page,ushort usage){
            var ids=new[]{new Registration{Page=page,Usage=usage,Target=window,Flags=flags}};
            return RegisterRawInputDevices(ids,1,(uint)Marshal.SizeOf(typeof(Registration)));
        }
        public void Stop(){
            recovery.Reset();
            foreach(var pen in pens.Values)pen.Dispose();
            pens.Clear();removed.Clear();
            if(!registered)return;
            if(vendorRegistered){Extra(IntPtr.Zero,1,0xff00,1);vendorRegistered=false;}
            if(proRegistered)Extra(IntPtr.Zero,1,0xff00,10);
            if(btRegistered)Extra(IntPtr.Zero,1,0xff0d,1);
            if(xpRegistered)Extra(IntPtr.Zero,1,0xff0a,1);
            proRegistered=btRegistered=xpRegistered=false;
            Register(IntPtr.Zero,1);
            if(!source.IsDisposed)source.RemoveHook(OnRaw);
            registered=false;
        }
        IntPtr OnRaw(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
            if(message==0xfe){
                if(wp.ToInt32()==2&&pens.ContainsKey(lp))removed.Add(lp);
                else if(wp.ToInt32()==1&&recovery.AcceptsArrival(clock.Elapsed.TotalMilliseconds)&&
                        (!pens.ContainsKey(lp)||removed.Contains(lp))&&DeviceInfo(lp,false))
                    recovery.Arrived(clock.Elapsed.TotalMilliseconds);
                return IntPtr.Zero;
            }
            // The final vendor collection is unsubscribed when it disappears.
            // A device-tree change can wake that pending recovery without
            // subscribing globally to vendor reports or opening arbitrary HID.
            if(message==0x219 && wp.ToInt32()==7 && recovery.Vendor && recovery.Waiting)
                recovery.Arrived(clock.Elapsed.TotalMilliseconds);
            if(message!=0xff)return IntPtr.Zero;
            uint bytes=0;
            if(GetRawInputData(lp,0x10000003,IntPtr.Zero,ref bytes,header)!=0||bytes<header+8||bytes>1048576)return IntPtr.Zero;
            // FF00/1 is shared with non-pen devices. Check only the header before copying any report.
            if(vendorRegistered){
                if(capacity<header){Marshal.FreeHGlobal(buffer);buffer=Marshal.AllocHGlobal((int)header);capacity=header;}
                uint hsize=header;
                if(GetRawInputData(lp,0x10000005,buffer,ref hsize,header)!=header||Marshal.ReadInt32(buffer)!=2)return IntPtr.Zero;
                var device=Marshal.ReadIntPtr(buffer,8);
                if(removed.Contains(device)||(!pens.ContainsKey(device)&&(analysis==null||!analysis.Watches(device))))return IntPtr.Zero;
            }
            if(bytes>capacity){
                Marshal.FreeHGlobal(buffer);
                buffer=Marshal.AllocHGlobal((int)bytes);
                capacity=bytes;
            }
            uint read=GetRawInputData(lp,0x10000003,buffer,ref bytes,header);
            if(read==uint.MaxValue||read<header+8||Marshal.ReadInt32(buffer)!=2)return IntPtr.Zero;
            var handle=Marshal.ReadIntPtr(buffer,8);
            Pen pen;
            bool known=pens.TryGetValue(handle,out pen);if(removed.Contains(handle)||(!known&&analysis==null))return IntPtr.Zero;
            int length=Marshal.ReadInt32(buffer,(int)header),count=Marshal.ReadInt32(buffer,(int)header+4);
            if(length<=0||count<=0||(long)length*count>read-header-8)return IntPtr.Zero;
            if(known&&pen.Page==0xff00&&pen.Collection==1&&!VendorStream(pen))return IntPtr.Zero;
            for(int i=0;i<count;i++){
                var packet=IntPtr.Add(buffer,(int)header+8+i*length);
                if(analysis!=null)analysis.Raw(handle,packet,(uint)length);
                if(known)Decode(pen,packet,(uint)length,false);
            }
            return IntPtr.Zero;
        }
        public void Dispose(){
            Stop();
            Marshal.FreeHGlobal(buffer);
            buffer=IntPtr.Zero;
        }
    }
}

