// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Text;

namespace Penda {
    // Per-interval totals only. Never retain coordinates, sample arrays, handles or timestamps in the report.
    struct TrialPackets {
        internal long Raw, Shared, Duplicates, Parsed, Positive;
        internal InputCounts Issues;
        internal void Accumulate(TrialPackets now,TrialPackets start){
            Issues.AddDelta(now.Issues,start.Issues);
            Raw+=now.Raw-start.Raw;Shared+=now.Shared-start.Shared;
            Duplicates+=now.Duplicates-start.Duplicates;Parsed+=now.Parsed-start.Parsed;Positive+=now.Positive-start.Positive;
        }
        public override string ToString(){
            return String.Format("{0}/{1}/{2}/{3}/{4}",Raw,Shared,Duplicates,Parsed,Positive)+Issues.ToString();
        }
    }
    sealed class TrialBand {
        internal readonly PenTrialCounts Counts=new PenTrialCounts();
        internal long Writes,Signal;
        internal int WinPolls,WinPackets,WinPositive;
        internal void WinSample(int packets,int positives){
            WinPolls++;WinPackets+=packets;WinPositive+=positives;
        }
        internal readonly Dictionary<string,TrialPackets> Devices=new Dictionary<string,TrialPackets>();
        internal void Add(string label,TrialPackets now,TrialPackets start){
            TrialPackets totals;
            if(!Devices.TryGetValue(label,out totals)&&Devices.Count>=8)label="其余";
            Devices.TryGetValue(label,out totals);
            totals.Accumulate(now,start);Devices[label]=totals;
        }
        internal void Append(StringBuilder text,string title){
            if(Counts.Frames==0)return;
            text.AppendFormat("\r\n{0}　正压 {1} · 带压移动 {2} · 触发 {3} · 音频写入 {4} / 非静音 {5}",
                title,Counts.Pressure,Counts.Moving,Counts.Triggers,Writes,Signal);
            if(WinPolls>0)text.AppendFormat("\r\n  WinTab 轮询 {0} / 收包 {1} / 有压包 {2}",WinPolls,WinPackets,WinPositive);
            foreach(var row in Devices)text.Append("\r\n  ").Append(row.Key).Append("  ").Append(row.Value);
        }
    }
    sealed class TrialSegments {
        readonly TrialBand[] intervals={new TrialBand(),new TrialBand(),new TrialBand(),new TrialBand()};
        readonly PenTrialCounts[] contacts={new PenTrialCounts(),new PenTrialCounts(),new PenTrialCounts()};
        long lastWrites,lastSignal;
        double lastContact=-10000;
        bool active,seen;
        int section;
        internal TrialBand Observe(bool target,double elapsed,double force,bool moving,bool trigger,long writes,long signal){
            bool continuous=target&&active;
            active=target;
            long dw=continuous?Math.Max(0,writes-lastWrites):0,ds=continuous?Math.Max(0,signal-lastSignal):0;
            lastWrites=writes;lastSignal=signal;
            if(!target)return null;
            // Fixed windows keep counting even if every input disappears after the first stroke.
            var band=intervals[elapsed<3000?0:elapsed<8000?1:elapsed<15000?2:3];
            band.Counts.Measure(force,moving,trigger);band.Writes+=dw;band.Signal+=ds;
            if(force>0||trigger){
                double gap=elapsed-lastContact;
                if(seen&&gap>=3000)section=2;
                else if(seen&&section==0&&gap>=120)section=1;
                seen=true;lastContact=elapsed;
                contacts[section].Measure(force,moving,trigger);
            }
            return continuous?band:null;
        }
        internal string Summary(){
            var s=new StringBuilder();
            if(!seen)s.Append("未收到正压或触发。");
            else{
                string[] labels={"首笔","后续","停顿后"};
                s.Append("按输入间隔估计（正压帧 / 触发帧）");
                for(int i=0;i<3;i++){
                    var c=contacts[i];
                    s.Append("　").Append(labels[i]).Append(" ").Append(c.Frames==0?"未测到":c.Pressure+"/"+c.Triggers);
                }
                if(contacts[0].Triggers>0&&contacts[1].Triggers+contacts[2].Triggers==0)
                    s.Append("\r\n仅首段触发。如果之后仍在画，请对照下方各时段的笔压和收包。");
            }
            s.Append("\r\nHID 计数为原始 / 共享 / 去重 / 解析 / 有压。超原量程已接收的包计入解析，格式或状态可包含非笔报告。");
            string[] titles={"准备期（不计入整轮）","0–5 秒","5–12 秒","12–20 秒"};
            for(int i=0;i<4;i++)intervals[i].Append(s,titles[i]);
            return s.ToString();
        }
    }
    sealed partial class PenInput {
        internal void TrialSnapshot(TrialBand band){
            foreach(var p in pens.Values){
                var counters=new TrialPackets{Raw=p.RawCount,Shared=p.SharedCount,Duplicates=p.DuplicateCount,Parsed=p.DecodedCount,Positive=p.PositiveCount,Issues=p.Issues};
                if(band!=null&&p.TrialReady){
                    if(p.TrialName==null)p.TrialName="#"+p.Slot+" "+p.Model+" "+(p.Kind==Format.Standard?"标准":"专用");
                    band.Add(p.TrialName,counters,p.TrialPrevious);
                }
                p.TrialReady=true;p.TrialPrevious=counters;
            }
        }
    }
}
