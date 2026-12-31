// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Penda {
    // 0 = adaptive, 1 = short, 2 = stable, 3 = original waveOut.
    sealed class AudioPolicy {
        readonly int mode,period,capacity;
        int periods,strikes;
        long lastLate;
        public AudioPolicy(int mode,int period,int capacity){
            this.mode=mode;this.period=period;this.capacity=capacity;
            periods=mode==2?5:2;
        }
        public int Target {get{return Math.Min(capacity,period*periods);}}
        public void Observe(long now,bool late){
            if(mode!=0)return;
            if(late){
                if(now-lastLate>2000)strikes=0;
                lastLate=now;
                if(++strikes>=2){
                    periods=Math.Min(6,periods+1);
                    strikes=0;
                }
            }else if(now-lastLate>=12000&&periods>2){
                periods--;lastLate=now;strikes=0;
            }
        }
    }

    sealed partial class StreamOut : IDisposable {
        readonly int mode;
        readonly Thread thread;
        readonly ManualResetEvent stop=new ManualResetEvent(false);
        readonly Playback playback;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly List<string> events=new List<string>();
        volatile bool closing;
        bool finished;
        public volatile bool Failed;
        public volatile string Status="正在打开音频";
        volatile string snapshot="等待第一批音频";
        int lastUpdate,slowUpdates,maxUpdateGap,moving;
        long frames,started,lastSent,nextStat,windowStart,windowFrames;
        long totalWrites,totalSound;
        public long TotalWrites {get{return Interlocked.Read(ref totalWrites);}}
        public long TotalSound {get{return Interlocked.Read(ref totalSound);}}
        int slowWindows,windows,lowest;
        int writes,audible,timeouts,empty,late,maxGap,maxRender,maxWrite,waveStartupWait;
        bool active;
        string route,step;
        int target;
        public void TrackUpdate(bool movingPen){
            int now=Environment.TickCount;
            if(lastUpdate!=0){
                int gap=unchecked(now-lastUpdate);
                if(gap>36)slowUpdates++;
                maxUpdateGap=Math.Max(maxUpdateGap,gap);
            }
            lastUpdate=now;
            if(movingPen)moving++;
        }
        public StreamOut(int selected,Playback source){
            mode=selected;
            playback=source;
            try{
                thread=new Thread(Work){Name="Penda audio",IsBackground=true};
                thread.SetApartmentState(ApartmentState.MTA);
                thread.Priority=ThreadPriority.AboveNormal;
                thread.Start();
            }catch{stop.Dispose();throw;}
        }
        void Note(string message){
            lock(events){
                if(events.Count>=16)events.RemoveAt(0);
                events.Add(String.Format("+{0:F1}s {1}",clock.Elapsed.TotalSeconds,message));
            }
        }
        public string Report(){
            lock(events){
                return String.Join(" / ",events)+Environment.NewLine+snapshot+Environment.NewLine+
                    String.Format("输入更新最长间隔 {0} ms，超过 36 ms 共 {1} 次，运动更新 {2} 次",maxUpdateGap,slowUpdates,moving);
            }
        }
        void StartStats(string backend,string info,int fill){
            route=backend;target=fill;
            started=lastSent=windowStart=clock.ElapsedMilliseconds;
            windowFrames=windows=slowWindows=0;
            lowest=int.MaxValue;
            frames=nextStat=0;
            writes=audible=timeouts=empty=late=maxGap=maxRender=maxWrite=waveStartupWait=0;
            active=true;
            Note(route+" "+info);
            Publish();
        }
        void Publish(){
            long now=clock.ElapsedMilliseconds;
            nextStat=now+500;
            double seconds=Math.Max(.001,(now-started)/1000.0);
            double ms=target*1000.0/Friction.Rate;
            Status=String.Format("{0} · {1:0.#} ms · {2}",route,ms,route.Contains("waveOut")?"队列":"目标缓冲");
            snapshot=String.Format("{0} · {1:F2}s · 目标 {2:F1} ms · 提交 {3} 块 / {4} 帧 · 非静音 {5} 块 · {6:F1} 块/秒 · 提交音频 {7:F0} ms/秒"+
                " · 最长提交间隔 {8} ms · 等待超时 {9} · 长回调间隔 {10} · 观察到空队列 {11} · 最长合成 {12:F2} ms · 最长写入 {13:F2} ms",
                route,seconds,ms,writes,frames,audible,writes/seconds,frames*1000.0/Friction.Rate/seconds,
                maxGap,timeouts,late,empty,maxRender/1000.0,maxWrite/1000.0);
            if(route.Contains("waveOut"))snapshot+=" · 首批等待超时 "+waveStartupWait+" 次";
            if(windows>0)snapshot+=String.Format(" · 约 1 秒窗口最低 {0} ms/秒，低于 900 的窗口 {1}/{2}",lowest,slowWindows,windows);
        }
        static int Micros(long before){
            return (int)((Stopwatch.GetTimestamp()-before)*1000000.0/Stopwatch.Frequency);
        }
        bool Render(short[] block,int offset,int count){
            long before=Stopwatch.GetTimestamp();
            bool signal=playback.Render(block,offset,count);
            maxRender=Math.Max(maxRender,Micros(before));
            return signal;
        }
        void Sent(int count,bool signal,long before){
            maxWrite=Math.Max(maxWrite,Micros(before));
            long now=clock.ElapsedMilliseconds;
            maxGap=Math.Max(maxGap,(int)(now-lastSent));
            lastSent=now;frames+=count;writes++;
            if(now-windowStart>=1000){
                int rate=(int)((frames-windowFrames)*1000000.0/Friction.Rate/(now-windowStart));
                windows++;if(rate<900)slowWindows++;
                lowest=Math.Min(lowest,rate);
                windowStart=now;windowFrames=frames;
            }
            Interlocked.Increment(ref totalWrites);
            if(signal){audible++;Interlocked.Increment(ref totalSound);}
            if(now>=nextStat)Publish();
        }
        void Work(){
            int failures=0;
            bool wave=mode==3;
            try{
                while(!closing){
                    bool changed=false;
                    try{
                        if(wave)WaveLoop();else WasapiLoop();
                        changed=!closing;
                    }catch(Exception ex){
                        if(closing)break;
                        Note(step+" "+ex.GetType().Name+" 0x"+ex.HResult.ToString("X8")+
                            (ex is WaveError?" "+ex.Message:""));
                        if(active&&clock.ElapsedMilliseconds-started>5000)failures=0;
                        failures++;
                    }finally{
                        if(active){
                            Publish();active=false;
                            if(!closing)Note(snapshot);
                        }
                    }
                    if(closing)break;
                    if(changed){
                        Note("默认设备变更");failures=0;wave=mode==3;
                    }else if(!wave&&mode==0&&failures>=2){
                        wave=true;failures=0;Note("回退 waveOut");
                    }else if(failures>=3){
                        Status="输出失败 · 请查看音频报告";Failed=true;break;
                    }
                    Status="正在重新连接音频";
                    if(stop.WaitOne(changed?50:400))break;
                }
            }finally{
                lock(stop){finished=true;stop.Dispose();}
            }
        }

        sealed class WaveError : Exception {
            public WaveError(int code):base("MMRESULT="+code){}
        }
        static void CheckWave(int code){if(code!=0)throw new WaveError(code);}
        void WaveLoop(){
            IntPtr handle=IntPtr.Zero;
            var queue=new Wave.Buffer[4];
            const int period=353;
            var block=new short[period*2];
            var ready=new AutoResetEvent(false);
            var wait=new WaitHandle[]{stop,ready};
            try{
                step="waveOutOpen";
                var pcm=new Wave.Format(Friction.Rate);
                CheckWave(Wave.waveOutOpen(out handle,-1,ref pcm,ready.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,0x50000));
                step="waveOutPrepareHeader";
                for(int i=0;i<queue.Length;i++){
                    var buffer=new Wave.Buffer(block.Length*2);
                    int result=Wave.waveOutPrepareHeader(handle,buffer.Ptr,Wave.Size);
                    if(result!=0){buffer.Dispose();CheckWave(result);}
                    queue[i]=buffer;
                }
                StartStats(mode==3?"waveOut":"回退 waveOut","4 × 353 / 44100 Hz 立体声",period*queue.Length);
                int index=0;
                while(!closing){
                    var b=queue[index];
                    if(b.InQueue){
                        step="waveOut 队列等待";
                        if(WaitHandle.WaitAny(wait,15)==WaitHandle.WaitTimeout){
                            timeouts++;if(writes==queue.Length)waveStartupWait++;
                        }
                        if(clock.ElapsedMilliseconds-lastSent>2000)throw new TimeoutException();
                        continue;
                    }
                    bool signal=Render(block,0,period);
                    step="waveOutWrite";
                    long begin=Stopwatch.GetTimestamp();
                    Marshal.Copy(block,0,b.Data,block.Length);
                    // waveOut completes buffers in submission order. If even the most
                    // recent buffer has left the device, there is no pending audio.
                    if(writes>=queue.Length&&!queue[(index+queue.Length-1)%queue.Length].InQueue)empty++;
                    CheckWave(Wave.waveOutWrite(handle,b.Ptr,Wave.Size));
                    Sent(period,signal,begin);
                    index=(index+1)%queue.Length;
                }
            }finally{
                if(handle!=IntPtr.Zero){
                    Wave.waveOutReset(handle);
                    foreach(var b in queue)if(b!=null){
                        int result=Wave.waveOutUnprepareHeader(handle,b.Ptr,Wave.Size);
                        if(result==0)b.Dispose();else Note("释放音频块失败 "+result);
                    }
                    int error=Wave.waveOutClose(handle);
                    if(error!=0)Note("关闭 waveOut 失败 "+error);
                }
                ready.Dispose();
            }
        }
        public void Dispose(){
            if(closing)return;
            closing=true;
            lock(stop){if(!finished)stop.Set();}
            if(!thread.Join(500))Note("等待退出超过 500 ms，资源由工作线程回收");
        }
    }
}
