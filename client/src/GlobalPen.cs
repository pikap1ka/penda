// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Penda {
    // Classify each press independently. Never promote a mouse stroke because a
    // stylus was hovering before the press or another device moved mid-stroke.
    sealed class Contact {
        public enum Kind { Waiting, Pen, Mouse, Unknown }
        public Kind State {get;private set;}
        public int Pens,Mice,Unknowns;
        public bool NewStroke;
        bool active,counted,blocked;
        double began,lastPen=-1000,lastMouse=-1000;
        public void Clear(){
            active=counted=blocked=false;State=Kind.Waiting;lastPen=lastMouse=-1000;
            Pens=Mice=Unknowns=0;
        }
        public void Raw(bool tablet,bool down,bool up,bool moved,double now){
            if(up){if(!tablet)blocked=false;return;}
            if(!down&&!moved)return;
            if(tablet)lastPen=now;else lastMouse=now;
            if(!tablet&&down)blocked=true;
            if(active && !tablet && down)State=Kind.Mouse;
        }
        public bool Update(bool down,bool allowUnknown,bool signedPen,bool touch,double now){
            NewStroke=false;
            if(!down){
                active=counted=blocked=false;State=Kind.Waiting;
                lastMouse=lastPen=-1000;return false;
            }
            if(!active){active=true;NewStroke=true;began=now;}
            if(blocked||touch||lastMouse>=began-25 && lastMouse>=lastPen)State=Kind.Mouse;
            if(State!=Kind.Mouse){
                if(signedPen||lastPen>=began-25)State=Kind.Pen;
                else if(now-began>=40)State=Kind.Unknown;
            }
            if(!counted&&State!=Kind.Waiting){
                counted=true;
                if(State==Kind.Mouse)Mice++;
                else if(State==Kind.Pen)Pens++;
                else Unknowns++;
            }
            return State==Kind.Pen || allowUnknown&&State==Kind.Unknown;
        }
    }

    sealed class GlobalPen : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Registration {
            public ushort Page,Usage;
            public uint Flags;
            public IntPtr Target;
        }
        [StructLayout(LayoutKind.Sequential)] struct Device { public IntPtr Handle;public uint Type; }
        [StructLayout(LayoutKind.Sequential)] struct MovePoint {public int X,Y;public uint Time;public UIntPtr Extra;}
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Registration[] devices,uint count,uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] Device[] list,ref uint count,uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h,uint cmd,IntPtr data,ref uint size,uint header);
        [DllImport("user32.dll")] static extern int GetMouseMovePointsEx(uint size,ref MovePoint point,out MovePoint found,int count,uint mode);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out System.Drawing.Point p);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        readonly HwndSource source;
        readonly Dictionary<IntPtr,bool> tablets=new Dictionary<IntPtr,bool>();
        readonly Dictionary<IntPtr,string> keys=new Dictionary<IntPtr,string>();
        public string BoundKey;
        public Func<string,bool> TryBind;
        readonly BoundContact binding=new BoundContact();
        internal sealed class BoundContact {
            bool down;
            double movedAt;
            public void Reset(){down=false;movedAt=double.NegativeInfinity;}
            public void Feed(string selected,string key,int flags,bool moved,double now){
                if(selected==null||key!=selected)return;
                if((flags&1)!=0){down=true;movedAt=double.NegativeInfinity;}
                if((flags&2)!=0)down=false;
                if(moved)movedAt=now;
            }
            public bool Moving(double now){return down&&now-movedAt<=40;}
        }
        public bool BoundPresent {get{return BoundKey!=null&&keys.ContainsValue(BoundKey);}}
        readonly System.Diagnostics.Stopwatch time=System.Diagnostics.Stopwatch.StartNew();
        readonly uint header=(uint)(8+IntPtr.Size*2);
        readonly uint pointSize=(uint)Marshal.SizeOf(typeof(MovePoint));
        IntPtr buffer;
        bool registered;
        public readonly Contact Filter=new Contact();
        public int Channels {get;private set;}
        public GlobalPen(HwndSource window){source=window;Scan();}
        public static bool IsWacom(string name){
            return name.IndexOf("#VID_056A&",StringComparison.OrdinalIgnoreCase)>=0 ||
                   name.IndexOf("VID&02056A_PID&",StringComparison.OrdinalIgnoreCase)>=0 ||
                   name.IndexOf("#WACOMVIRTUALROUTER&",StringComparison.OrdinalIgnoreCase)>=0;
        }
        public static bool IsSignedPen(uint extra){return (extra&0xffffff80u)==0xff515700u;}
        void Scan(){
            tablets.Clear();keys.Clear();Channels=0;binding.Reset();
            uint size=(uint)Marshal.SizeOf(typeof(Device)),n=0;
            if(GetRawInputDeviceList(null,ref n,size)!=0||n==0)return;
            var devices=new Device[n];
            if(GetRawInputDeviceList(devices,ref n,size)==uint.MaxValue)return;
            foreach(var d in devices)if(d.Type==0){
                var path=PenInput.DevicePath(d.Handle);
                bool tablet=path!=null&&IsWacom(path);
                string key=DeviceChoice.Key("speed",path);
                if(key!=null)keys[d.Handle]=key;
                tablets[d.Handle]=tablet;
                if(tablet)Channels++;
            }
        }
        bool Register(IntPtr handle,uint flags){
            var ids=new[]{new Registration{Page=1,Usage=2,Flags=flags,Target=handle}};
            return RegisterRawInputDevices(ids,1,(uint)Marshal.SizeOf(typeof(Registration)));
        }
        public bool Start(){
            if(registered)return true;
            Scan();Filter.Clear();
            if(!Register(source.Handle,0x2100))return false;
            registered=true;
            buffer=Marshal.AllocHGlobal(64);
            source.AddHook(Input);
            return true;
        }
        IntPtr Input(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
            if(message==0xfe){
                // Forget disconnected bindings without silently binding a
                // replacement. Still identify newly attached ordinary mice.
                if(wp.ToInt32()==2){
                    bool tablet;
                    if(tablets.TryGetValue(lp,out tablet)&&tablet)Channels--;
                    string key;
                    if(keys.TryGetValue(lp,out key)&&key==BoundKey)binding.Reset();
                    tablets.Remove(lp);keys.Remove(lp);
                }else if(wp.ToInt32()==1&&!tablets.ContainsKey(lp)&&PenInput.DeviceInfo(lp,true)){
                    var path=PenInput.DevicePath(lp);
                    if(path!=null){
                        bool tablet=IsWacom(path);
                        tablets[lp]=tablet;
                        if(tablet)Channels++;
                        string key=DeviceChoice.Key("speed",path);
                        if(key!=null)keys[lp]=key;
                    }
                }
                return IntPtr.Zero;
            }
            if(message!=0xff)return IntPtr.Zero;
            uint bytes=64;
            uint n=GetRawInputData(lp,0x10000003,buffer,ref bytes,header);
            if(n==uint.MaxValue||n<header+24||Marshal.ReadInt32(buffer)!=0)return IntPtr.Zero;
            var h=Marshal.ReadIntPtr(buffer,8);
            var raw=IntPtr.Add(buffer,(int)header);
            int flags=Marshal.ReadInt16(raw,4);
            uint extra=unchecked((uint)Marshal.ReadInt32(raw,20));
            bool device;
            bool known=tablets.TryGetValue(h,out device);
            bool signed=IsSignedPen(extra);
            // Null-device (promoted) input without provenance is never trusted in strict mode.
            if(!known&&!signed)return IntPtr.Zero;
            bool touch=(extra&0xffffff80u)==0xff515780u;
            bool moved=Marshal.ReadInt32(raw,12)!=0||Marshal.ReadInt32(raw,16)!=0;
            if(TryBind!=null||BoundKey!=null){
                string key;
                if(touch||!keys.TryGetValue(h,out key))return IntPtr.Zero;
                if((flags&1)!=0&&TryBind!=null&&TryBind(key))BoundKey=key;
                binding.Feed(BoundKey,key,flags,moved,time.Elapsed.TotalMilliseconds);
                return IntPtr.Zero;
            }
            Filter.Raw(!touch&&(device||signed),(flags&1)!=0,(flags&2)!=0,moved,time.Elapsed.TotalMilliseconds);
            return IntPtr.Zero;
        }
        public bool Poll(Stroke stroke,double now,bool ignore,bool allowUnknown){
            System.Drawing.Point p;
            double tick=time.Elapsed.TotalMilliseconds;
            if(BoundKey!=null||TryBind!=null){
                if(!binding.Moving(tick)||ignore||!GetCursorPos(out p)){
                    stroke.Reset();return false;
                }
                DragInput.Feed(stroke,now,p.X,p.Y,GetSystemMetrics(0));
                return true;
            }
            if((GetAsyncKeyState(1)&0x8000)==0||!GetCursorPos(out p)){
                Filter.Update(false,false,false,false,tick);stroke.Reset();return false;
            }
            var query=new MovePoint{X=p.X&65535,Y=p.Y&65535};
            MovePoint hit;
            uint extra=0;
            if(GetMouseMovePointsEx(pointSize,ref query,out hit,1,1)==1 &&
               unchecked((uint)Environment.TickCount-hit.Time)<45)
                extra=unchecked((uint)hit.Extra.ToUInt64());
            bool accept=Filter.Update(true,allowUnknown,IsSignedPen(extra),(extra&0xffffff80u)==0xff515780u,tick);
            if(Filter.NewStroke)stroke.Reset();
            if(!accept||ignore){stroke.Reset();return false;}
            DragInput.Feed(stroke,now,p.X,p.Y,GetSystemMetrics(0));
            return true;
        }
        public void Dispose(){
            TryBind=null;BoundKey=null;binding.Reset();
            if(!registered)return;
            Register(IntPtr.Zero,1);
            if(!source.IsDisposed)source.RemoveHook(Input);
            Marshal.FreeHGlobal(buffer);buffer=IntPtr.Zero;registered=false;
        }
    }
}

