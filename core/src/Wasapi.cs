// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;

namespace Penda {
    // Only methods through the last slot used are declared. COM interop maps
    // failed HRESULTs to exceptions, which the output supervisor records.
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class DeviceList {}
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpoints {
        void EnumAudioEndpoints(int flow,uint mask,out IntPtr result);
        void GetDefaultAudioEndpoint(int flow,int role,out IEndpoint device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpoint {
        void Activate(ref Guid id,uint context,IntPtr options,[MarshalAs(UnmanagedType.Interface)] out IClient client);
        void OpenPropertyStore(uint mode,out IntPtr store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IClient {
        void Initialize(int mode,uint flags,long duration,long periodicity,ref Wave.Format format,IntPtr session);
        void GetBufferSize(out uint size);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint frames);
        void IsFormatSupported(int mode,IntPtr format,IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long normal,out long minimum);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr signal);
        void GetService(ref Guid id,[MarshalAs(UnmanagedType.Interface)] out IRenderer render);
    }
    [ComImport,Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRenderer {
        void GetBuffer(uint frames,out IntPtr data);
        void ReleaseBuffer(uint frames,uint flags);
    }

    sealed partial class StreamOut {
        static void Release(object value){if(value!=null)Marshal.ReleaseComObject(value);}
        static bool DefaultChanged(IEndpoints list,string original){
            IEndpoint endpoint=null;
            try{
                list.GetDefaultAudioEndpoint(0,0,out endpoint);
                string id;endpoint.GetId(out id);
                return id!=original;
            }finally{Release(endpoint);}
        }
        void WasapiLoop(){
            IEndpoints list=null;IEndpoint endpoint=null;IClient client=null;IRenderer sink=null;
            var ready=new AutoResetEvent(false);
            var wait=new WaitHandle[]{stop,ready};
            bool running=false;
            try{
                step="默认播放设备";
                list=(IEndpoints)new DeviceList();
                list.GetDefaultAudioEndpoint(0,0,out endpoint);
                string original;endpoint.GetId(out original);
                Guid id=typeof(IClient).GUID;
                step="WASAPI 激活";
                endpoint.Activate(ref id,23,IntPtr.Zero,out client);
                long normal,minimum;
                client.GetDevicePeriod(out normal,out minimum);
                IntPtr mix;
                client.GetMixFormat(out mix);
                int mixRate;
                try{mixRate=Marshal.ReadInt32(mix,4);}finally{Marshal.FreeCoTaskMem(mix);}
                // Keep synthesis at 44.1 kHz regardless of the endpoint rate.
                // Windows converts interleaved stereo PCM to the shared mix format.
                var pcm=new Wave.Format(Friction.Rate);
                const uint autoConvert=0x80000000,highQuality=0x08000000,eventDriven=0x00040000;
                step="WASAPI 共享模式初始化";
                client.Initialize(0,autoConvert|highQuality|eventDriven,Math.Max(800000L,normal*7),0,ref pcm,IntPtr.Zero);
                uint size;client.GetBufferSize(out size);
                if(size==0||size>Friction.Rate*2)throw new InvalidOperationException();
                client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle());
                id=typeof(IRenderer).GUID;
                client.GetService(ref id,out sink);
                int period=Math.Max(1,(int)Math.Ceiling(normal*Friction.Rate/10000000.0));
                var policy=new AudioPolicy(mode,period,(int)size);
                StartStats("WASAPI",String.Format("混音 {0} Hz · 默认周期 {1:F2} ms · 容量 {2} 帧",mixRate,normal/10000.0,size),policy.Target);
                var stereo=new short[size*2];
                long previous=started,check=started+2000;
                int timeout=Math.Max(80,(int)(normal/10000)*4);
                while(!closing){
                    uint padding=0;
                    if(running){
                        step="WASAPI 等待";
                        int result=WaitHandle.WaitAny(wait,timeout);
                        if(result==0||closing)break;
                        if(result==WaitHandle.WaitTimeout)timeouts++;
                        long now=clock.ElapsedMilliseconds;
                        if(now-lastSent>2000)throw new TimeoutException();
                        if(now>=check){
                            step="检查默认播放设备";
                            if(DefaultChanged(list,original))return;
                            check=now+2000;
                        }
                        step="GetCurrentPadding";
                        client.GetCurrentPadding(out padding);
                        bool slow=(now-previous)*10000>normal*2+10000;
                        if(slow)late++;
                        if(padding==0)empty++;
                        previous=now;
                        policy.Observe(now,slow||padding==0);
                        if(target!=policy.Target){
                            target=policy.Target;
                            Note(String.Format("调整目标 {0:F1} ms",target*1000.0/Friction.Rate));
                        }
                    }
                    if(padding>=target)continue;
                    int count=target-(int)padding;
                    bool signal=false;
                    // Bound the synth block even after a long scheduling gap.
                    for(int offset=0;offset<count;){
                        int n=Math.Min(period,count-offset);
                        signal|=Render(stereo,offset,n);
                        offset+=n;
                    }
                    step="WASAPI 写入";
                    long before=Stopwatch.GetTimestamp();
                    IntPtr buffer;sink.GetBuffer((uint)count,out buffer);
                    Marshal.Copy(stereo,0,buffer,count*2);
                    sink.ReleaseBuffer((uint)count,0);
                    Sent(count,signal,before);
                    if(!running){
                        step="WASAPI 启动";client.Start();running=true;
                        previous=clock.ElapsedMilliseconds;
                    }
                }
            }finally{
                if(running)try{client.Stop();}catch(COMException e){Note("停止 "+e.HResult.ToString("X8"));}
                Release(sink);Release(client);Release(endpoint);Release(list);
                ready.Dispose();
            }
        }
    }
}
