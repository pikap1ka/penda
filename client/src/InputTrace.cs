// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Controls;

namespace Penda {
    // Decode and shared-reader Poll both run on the WPF dispatcher.
    sealed class HidStats {
        readonly string label;
        public int raw,shared,duplicates,decoded,pressed,moved,gaps;
        internal InputCounts issues;
        public uint length;
        double peak,x,y;
        long last,maxGap;
        bool down;
        public HidStats(string name){label=name;}
        public void Sample(double px,double py,double pressure,long now){
            decoded++;
            if(pressure<=0){down=false;return;}
            if(down){
                long gap=now-last;
                if(gap>80)gaps++;
                maxGap=Math.Max(maxGap,gap);
                if(px!=x||py!=y)moved++;
            }
            pressed++;peak=Math.Max(peak,pressure);
            down=true;x=px;y=py;last=now;
        }
        public string Describe(long now){
            return String.Format("  {0} 原始 {1} / 共享 {2} / 去重 {3} / 已解析 {4} / 末包长度 {5} / 有压 {6} / 峰值 {7:F1}% / 移动 {8} / 连续有压最长间隔 {9} ms / 超 80 ms {10} 次",
                label,raw,shared,duplicates,decoded,length,pressed,100*peak,moved,maxGap,gaps)+issues.ToString()+
                (down?" / 未见抬笔，距末次有压 "+(now-last)+" ms":"");
        }
    }

    sealed class InputSlice {
        readonly string title;
        readonly long start,initialWrites,initialSound;
        readonly List<HidStats> interfaces=new List<HidStats>();
        int ticks,hits,blocked,passed,hidMoves,penMoves,pointerMoves;
        int winPolls,winPackets,winPositive;
        public void WinSample(int packets,int positive){winPolls++;winPackets+=packets;winPositive+=positive;}
        public InputSlice(string name,long now,long writes,long signal){
            title=name;start=now;initialWrites=writes;initialSound=signal;
        }
        public HidStats Add(int slot,string name){
            var stats=new HidStats("HID #"+slot+" "+name);
            interfaces.Add(stats);
            return stats;
        }
        public void Filter(bool hit,bool rejected,bool hasPressure){
            if(!hit)return;
            hits++;
            if(hasPressure){
                if(rejected)blocked++;else passed++;
            }
        }
        public void Frame(int channel,double speed){
            ticks++;
            if(speed<=0||channel<0)return;
            if(channel==4)pointerMoves++;
            else if(channel==2)penMoves++;
            else hidMoves++;
        }
        public string Describe(long now,long writes,long signal){
            var result=new StringBuilder();
            result.AppendFormat("{0} {1:F2}s · 轮询 {2} · 控件命中 {3} · 拦截有压帧 {4} · 放行有压帧 {5} · 运动帧 HID {6} / WinTab {7} / 笔速 {8} · 提交 {9} / 非静音 {10}",
                title,(now-start)/1000.0,ticks,hits,blocked,passed,hidMoves,penMoves,pointerMoves,writes-initialWrites,signal-initialSound);
            if(winPolls>0)result.AppendFormat(" · WinTab 轮询 {0} / 收包 {1} / 有压包 {2}",winPolls,winPackets,winPositive);
            foreach(var item in interfaces)result.AppendLine().Append(item.Describe(now));
            return result.ToString();
        }
    }

    sealed partial class MainWindow {
        readonly List<string> segments=new List<string>();
        InputSlice slice;
        int segmentNumber;
        bool HasLivePressure(double now){
            if(UseWinTab){strokes[2].Motion(now);return strokes[2].Pressure>0;}
            foreach(var t in tracks.Values){
                t.stroke.Motion(now);
                if(t.stroke.Pressure>0)return true;
            }
            return false;
        }
        void SetupTrace(){
            SetupAssist();
            Activated+=delegate{SplitTrace("返回");};
            Deactivated+=delegate{SplitTrace("离开");};
            IsVisibleChanged+=delegate{SplitTrace("显隐");};
        }
        void BeginTrace(){
            segments.Clear();segmentNumber=0;
            SplitTrace("开始");
        }
        string SliceText(){
            try{return slice.Describe(clock.ElapsedMilliseconds,sound.TotalWrites,sound.TotalSound);}catch(Exception e){return CoreHost.Explain(e);}
        }
        void SplitTrace(string reason){
            if(!live||sound==null)return;
            if(slice!=null){
                segments.Add(SliceText());
                if(segments.Count>23)segments.RemoveAt(0);
            }
            string where=simulate?"模拟输入":!IsVisible?"不可见":WindowState==System.Windows.WindowState.Minimized?"任务栏":IsActive?"前台":"后台";
            string name=String.Format("段 {0} · {1} · {2} · {3} · {4} · HID {5} · 音量 {6:0}%",
                ++segmentNumber,where,reason,Dedicated&&speedAssist?"允许笔速补声":"正常",
                Route.StartsWith("hid-")?"指定 HID":Route=="auto"?"自动":UseWinTab?"WinTab":"仅笔速",
                raw?"已注册":"未注册",volume.Value);
            try{slice=new InputSlice(name,clock.ElapsedMilliseconds,sound.TotalWrites,sound.TotalSound);}catch(Exception e){slice=null;core.LogFailure("input-status",e);}
            if(pen!=null)pen.Trace(slice,clock);
        }
        string TraceReport(){
            if(slice==null)return "";
            var result=new StringBuilder();
            if(segmentNumber>24)result.AppendLine().Append("仅保留最近 24 段");
            foreach(var line in segments)result.AppendLine().Append(line);
            return result.AppendLine().Append(SliceText()).ToString();
        }
        void EndTrace(){
            if(pen!=null)pen.Trace(null,null);
            slice=null;segments.Clear();
        }
    }
}

