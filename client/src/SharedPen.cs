// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Threading;

namespace Penda {
    // Only the hardware digitizer collection. Shared read access does not change
    // the report mode, set features, write data or take over the drawing driver.
    sealed class SharedPen : IDisposable {
        [DllImport("kernel32.dll",EntryPoint="CreateFileW",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle OpenFile(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool ReadFile(SafeFileHandle f,IntPtr buffer,int size,IntPtr bytes,IntPtr ov);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetOverlappedResult(SafeFileHandle f,IntPtr ov,out int bytes,bool wait);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle f,IntPtr ov);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data,IntPtr caps);
        [DllImport("hid.dll")] static extern bool HidD_GetProductString(SafeFileHandle file,IntPtr text,uint bytes);
        [DllImport("hid.dll")] static extern bool HidD_GetIndexedString(SafeFileHandle file,uint index,IntPtr text,uint bytes);
        public static string Product(string path){
            return ReadString(path,false);
        }
        public static string Firmware(string path){
            return ReadString(path,true);
        }
        static string ReadString(string path,bool firmware){
            if(String.IsNullOrEmpty(path))return null;
            using(var device=OpenFile(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)){
                if(device.IsInvalid)return null;
                var buffer=Marshal.AllocHGlobal(256);
                try{
                    if(firmware?!HidD_GetIndexedString(device,201,buffer,256):!HidD_GetProductString(device,buffer,256))return null;
                    var text=Marshal.PtrToStringUni(buffer,128).Split('\0')[0].Trim();
                    return String.IsNullOrEmpty(text)?null:text;
                }finally{Marshal.FreeHGlobal(buffer);}
            }
        }
        SafeFileHandle file;
        EventWaitHandle signal;
        IntPtr data,ov;
        bool running;
        int length;
        public static SharedPen Open(string path,IntPtr descriptor,bool matched=false){
            int ignored;
            return Open(path,descriptor,matched,out ignored);
        }
        public static SharedPen Open(string path,IntPtr descriptor,bool matched,out int error){
            error=-1;
            if(String.IsNullOrEmpty(path)||descriptor==IntPtr.Zero)return null;
            int length;
            var caps=Marshal.AllocHGlobal(128);
            try{
                if(HidP_GetCaps(descriptor,caps)!=0x110000)return null;
                int usage=(ushort)Marshal.ReadInt16(caps,0),page=(ushort)Marshal.ReadInt16(caps,2);
                if(!(matched&&page==0xff00&&usage==1)&&!(page==13&&(usage==1||usage==2))&&!(page==0xff00&&usage==10)&&!((page==0xff0d||page==0xff0a)&&usage==1))return null;
                length=(ushort)Marshal.ReadInt16(caps,4);
                if(length<4||length>4096)return null;
            }finally{Marshal.FreeHGlobal(caps);}
            var f=OpenFile(path,0x80000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
            if(f.IsInvalid){error=Marshal.GetLastWin32Error();f.Dispose();return null;}
            var p=new SharedPen{file=f,length=length};
            try{
                p.signal=new EventWaitHandle(false,EventResetMode.ManualReset);
                p.data=Marshal.AllocHGlobal(length);
                p.ov=Marshal.AllocHGlobal(32);
                if(p.Request()){error=0;return p;}
                error=Marshal.GetLastWin32Error();
            }catch{p.Dispose();throw;}
            p.Dispose();return null;
        }
        bool Request(){
            signal.Reset();
            for(int i=0;i<32;i+=4)Marshal.WriteInt32(ov,i,0);
            Marshal.WriteIntPtr(ov,IntPtr.Size*2+8,signal.SafeWaitHandle.DangerousGetHandle());
            running=ReadFile(file,data,length,IntPtr.Zero,ov)||Marshal.GetLastWin32Error()==997;
            return running;
        }
        public bool Poll(Action<IntPtr,uint> consume){
            for(int i=0;running&&i<64;i++){
                int n;
                if(!GetOverlappedResult(file,ov,out n,false)){
                    if(Marshal.GetLastWin32Error()==996)return true;
                    running=false;return false;
                }
                running=false;
                if(n>0&&n<=length)consume(data,(uint)n);
                if(!Request())return false;
            }
            return running;
        }
        public void Dispose(){
            if(running){
                CancelIoEx(file,ov);
                int count;
                GetOverlappedResult(file,ov,out count,true);
                running=false;
            }
            file.Dispose();
            if(signal!=null)signal.Dispose();
            Marshal.FreeHGlobal(ov);Marshal.FreeHGlobal(data);ov=data=IntPtr.Zero;
        }
    }
}
