// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;

namespace Penda {
    // A real pen may send several pressure packets in one UI tick. Read the
    // initial peak independently of the last packet used by the friction model.
    struct TapCapture {
        bool held,closed,reported,hasLifted,confirmed;
        double start,peak,up;

        internal void Observe(double pressure,double now){
            if(pressure<=0){
                if(held){held=false;closed=hasLifted=true;up=now;}
                return;
            }
            if(!held){
                held=true;
                // Keep the first release frozen even if more packets arrive
                // before the UI has read the completed tap.
                if(hasLifted&&now-up<32)return;
                start=now;peak=pressure;
                closed=reported=confirmed=false;
            }else if(!closed&&now-start<24){
                confirmed=true;
                peak=Math.Max(peak,pressure);
            }
        }

        internal TipSample Read(double now){
            var sample=new TipSample{
                Hardware=true,Released=closed,Fresh=!reported&&peak>0,Confirmed=confirmed,
                ReleaseLag=closed?(int)Math.Min(100,Math.Max(0,now-up)):0,
                Peak=now-start<32?peak:0
            };
            reported=true;
            if(closed)peak=0;
            return sample;
        }
    }

    struct TipSample {
        internal double Peak;
        internal int ReleaseLag;
        internal bool Hardware,Released,Fresh,Confirmed,ChangedSource;
        internal double ShortTap {get{return Fresh&&Released?Peak:0;}}
    }

    sealed partial class MainWindow {
        TipSample tip;
        Stroke lastTip;
        double ignorePointerUntil;
        // Drain all sources. A completed short contact can fill an empty
        // tick, but must not displace the active source's continuous motion.
        void CaptureTap(double now,ref int channel,ref double pressure){
            var active=channel>=0&&channel!=PointerIndex?strokes[channel]:null;
            var winSample=strokes[2].landing.Read(now);
            var previous=lastTip==strokes[2]?winSample:new TipSample();
            var selected=active==strokes[2]?winSample:new TipSample();
            var best=winSample;
            int sourceIndex=2;
            foreach(var track in tracks.Values){
                var value=track.stroke.landing.Read(now);
                if(track.stroke==active)selected=value;
                if(track.stroke==lastTip)previous=value;
                if(value.ShortTap<=best.ShortTap)continue;
                best=value;
                sourceIndex=track.channel;
                if(channel<0)sources[sourceIndex]=track.label;
            }
            selected.ChangedSource=lastTip!=null&&lastTip!=active;
            lastTip=active;
            if(active!=null){
                tip=selected;
                return;
            }
            if(!Compatible&&best.ShortTap>0){
                tip=best;
                if(channel<0){channel=sourceIndex;pressure=best.Peak;}
            }else if(!Compatible&&previous.Released){
                tip=previous;
            }else{
                tip=new TipSample{
                    Peak=Compatible||now>=ignorePointerUntil?pressure:0,
                    Released=channel<0
                };
            }
            if(tip.Hardware&&tip.Released)ignorePointerUntil=now-tip.ReleaseLag+65;
        }
    }
}
