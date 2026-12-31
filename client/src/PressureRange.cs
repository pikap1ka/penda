// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;

namespace Penda {
    // Observations are per open pen. Never change the shared tablet database.
    internal sealed class PressureRange {
        internal static PressureRange For(int vid,int pid,int page,int usage,Tablet profile,Tablet alternate){
            if(vid!=0x256c||pid!=0x0064||page!=0xff00||usage!=1||profile==null||profile!=alternate||
               !profile.Passive||profile.Brand!="GAOMON"||profile.Model!="1060Pro"||profile.Layout!='H'||
               profile.Length!=12||profile.Maximum!=8191)return null;
            return new PressureRange();
        }
        struct Window {
            int count,first,last;
            double began;
            public bool Observe(int p,double now){
                if(count==0||now-began>60||now<began){
                    began=now;count=1;first=last=p;return false;
                }
                if(p==first||p==last)return false;
                last=p;return ++count>=3;
            }
        }
        Window raw,sharedStream;
        bool expanded;
        double lastContact=-1000;
        internal bool Confirmed {get;private set;}
        internal int Limit {get{return expanded?16383:8191;}}
        internal void Break(bool shared){if(shared)sharedStream=new Window();else raw=new Window();}
        internal void Lift(){if(Confirmed)expanded=true;}
        internal bool Normalize(int p,bool shared,double now,out double value){
            value=0;
            if(p<0||p>16383){Break(shared);return false;}
            if(p==0){Break(shared);return true;}
            // Hold the original response for this stroke. Rescale only at lift
            // or after the same inactivity interval used by Stroke.Motion.
            if(Confirmed&&now-lastContact>80)expanded=true;
            if(p<=8191){
                Break(shared);
            }else if(!Confirmed){
                if(!(shared?sharedStream.Observe(p,now):raw.Observe(p,now)))return false;
                Confirmed=true;
            }
            lastContact=now;
            value=Math.Min(1.0,(double)p/Limit);
            return true;
        }
    }

    internal enum PenReject { Format, Coordinate, Pressure, Field, Pending }
    internal struct InputCounts {
        internal long Format,Coordinate,Pressure,Field,Pending,Recovered;
        internal void Reject(PenReject reason){
            switch(reason){
                case PenReject.Coordinate: Coordinate++;break;
                case PenReject.Pressure: Pressure++;break;
                case PenReject.Field: Field++;break;
                case PenReject.Pending: Pending++;break;
                default: Format++;break;
            }
        }
        internal void AddDelta(InputCounts now,InputCounts start){
            Format+=now.Format-start.Format;Coordinate+=now.Coordinate-start.Coordinate;
            Pressure+=now.Pressure-start.Pressure;Field+=now.Field-start.Field;
            Pending+=now.Pending-start.Pending;Recovered+=now.Recovered-start.Recovered;
        }
        public override string ToString(){
            if(Format+Coordinate+Pressure+Field+Pending+Recovered==0)return "";
            return (Format>0?" · 格式或状态 "+Format:"")+(Coordinate>0?" · 坐标越界 "+Coordinate:"")+
                (Pressure>0?" · 笔压越界 "+Pressure:"")+(Field>0?" · 字段不可读 "+Field:"")+
                (Pending>0?" · 量程待判 "+Pending:"")+(Recovered>0?" · 超原量程已接收 "+Recovered:"");
        }
    }
}
