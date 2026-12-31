// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;

namespace Penda {
    // Optional Wacom driver input. Respect the system mapping and queue order.
    // No calls to WTOverlap or changes to any other application's context.
    sealed class WinTab : IDisposable {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Ansi)]
        struct Context {
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=40)] public string Name;
            public uint Options,Status,Locks,Message,Device,Rate,Data,Mode,Move,Down,Up;
            public int InX,InY,InZ,InWidth,InHeight,InDepth;
            public int OutX,OutY,OutZ,Width,Height,Depth;
            public uint SensX,SensY,SensZ,SysMode;
            public int SysX,SysY,SysWidth,SysHeight;
            public uint SysSensX,SysSensY;
        }
        [StructLayout(LayoutKind.Sequential)] struct Axis {public int Min,Max;public uint Units,Resolution;}
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("Wintab32.dll",ExactSpelling=true)] static extern uint WTInfoA(uint category,uint index,IntPtr result);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("Wintab32.dll",ExactSpelling=true)] static extern IntPtr WTOpenA(IntPtr window,ref Context ctx,bool enabled);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("Wintab32.dll",ExactSpelling=true)] static extern bool WTClose(IntPtr context);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("Wintab32.dll",ExactSpelling=true)] static extern int WTPacketsGet(IntPtr context,int count,IntPtr buffer);
        static T Info<T>(uint category,uint index) where T:struct {
            int size=Marshal.SizeOf(typeof(T));
            if(WTInfoA(category,index,IntPtr.Zero)!=size)throw new InvalidOperationException("驱动未提供 "+typeof(T).Name);
            var mem=Marshal.AllocHGlobal(size);
            try{
                if(WTInfoA(category,index,mem)!=size)throw new InvalidOperationException("无法读取 WinTab 参数");
                return (T)Marshal.PtrToStructure(mem,typeof(T));
            }finally{Marshal.FreeHGlobal(mem);}
        }
        const int Batch=64;
        const uint Fields=0x0080|0x0100|0x0400; // X, Y, normal pressure, each a DWORD
        IntPtr context,buffer;
        Context mapping;
        Axis pressure;
        double last;
        public int Reports {get;private set;}
        public int Pressed {get;private set;}
        public int MaxPressure {get{return pressure.Max;}}
        public void Open(IntPtr window){
            Dispose();
            Reports=Pressed=0;last=-1000;
            mapping=Info<Context>(4,0); // WTI_DEFSYSCTX
            pressure=Info<Axis>(100+mapping.Device,15); // WTI_DEVICES, DVC_NPRESSURE
            if(mapping.Width==0||mapping.Height==0||pressure.Max<=pressure.Min)
                throw new InvalidOperationException("WinTab 无可用笔压");
            mapping.Name="Penda";
            mapping.Options=(mapping.Options|1u)&~4u;
            mapping.Data=mapping.Move=Fields;
            mapping.Mode=0;
            context=WTOpenA(window,ref mapping,true);
            if(context==IntPtr.Zero)throw new InvalidOperationException("无法开启 WinTab");
            if(mapping.Data!=Fields || mapping.Mode!=0 || mapping.Width==0 || mapping.Height==0){
                Dispose();throw new InvalidOperationException("不支持此 WinTab 数据格式");
            }
            buffer=Marshal.AllocHGlobal(Batch*12);
        }
        public static double Normalize(int raw,int min,int max){
            return Math.Min(1,Math.Max(0,((double)raw-min)/(max-(double)min)));
        }
        public void Poll(Stroke stroke,double now){
            int n=WTPacketsGet(context,Batch,buffer);
            if(n<=0||n>Batch)return;
            double step=Math.Min(5,(now-last)/n);
            for(int i=0;i<n;i++){
                int k=i*12;
                double x=(Marshal.ReadInt32(buffer,k)-(double)mapping.OutX)/mapping.Width;
                double y=(Marshal.ReadInt32(buffer,k+4)-(double)mapping.OutY)/mapping.Height;
                double p=Normalize(Marshal.ReadInt32(buffer,k+8),pressure.Min,pressure.Max);
                Reports++;if(p>0)Pressed++;
                stroke.Feed(context,x,y,p,now-step*(n-1-i));
            }
            last=now;
        }
        public void Dispose(){
            if(context!=IntPtr.Zero){WTClose(context);context=IntPtr.Zero;}
            if(buffer!=IntPtr.Zero){Marshal.FreeHGlobal(buffer);buffer=IntPtr.Zero;}
        }
    }
}

