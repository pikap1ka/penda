// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Penda {
    sealed partial class MainWindow {
        [DllImport("user32.dll")] static extern bool GetCursorPos(out System.Drawing.Point point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
        IntPtr ownHandle;
        bool speedAssist,savedAssist;
        bool Dedicated {get{return UseWinTab||Route.StartsWith("hid-");}}
        internal static bool ShouldBlock(bool hit,bool active,bool ownsPoint){
            return hit&&(active||ownsPoint);
        }
        bool ControlHit(bool hit){
            if(!hit||IsActive)return hit;
            System.Drawing.Point point;
            // WPF may retain IsMouseOver when the drawing app covers our window.
            return ShouldBlock(hit,false,ownHandle!=IntPtr.Zero&&GetCursorPos(out point)&&WindowFromPoint(point)==ownHandle);
        }
        void SetupAssist(){
            var option=Ui<CheckBox>("SpeedAssist");
            option.IsChecked=speedAssist;
            option.Click+=delegate{
                speedAssist=option.IsChecked==true;
                if(simulate||!live||!Dedicated)return;
                if(speedAssist)cursor=pointer.Start();
                else{pointer.Dispose();cursor=false;}
                strokes[PointerIndex].Reset();
                SplitTrace("笔速补声设置");
            };
        }

        // Keep separate stroke history for each device. A stationary or
        // hovering sibling on the same channel must not own the moving pen.
        sealed class Track {
            public readonly Stroke stroke=new Stroke();
            public string label;
            public int channel;
        }
        readonly Dictionary<IntPtr,Track> tracks=new Dictionary<IntPtr,Track>();
        void FeedHid(int channel,string label,IntPtr handle,double x,double y,double p,double now){
            Track track;
            if(!tracks.TryGetValue(handle,out track))tracks.Add(handle,track=new Track());
            track.label=label;
            track.channel=channel;
            track.stroke.Feed(handle,x,y,p,now);
            if(p>0)track.stroke.extras=pen==null?default(Penda.Contracts.PenExtras):pen.LastExtras;
            if(!IsActive&&p>peak){sources[channel]=label;RecordPeak(channel,p);}
        }
        readonly Stroke[] emptyHid={new Stroke(),new Stroke(),null,new Stroke()};
        void PickHid(double now){
            if(tracks.Count==0)return;
            for(int i=0;i<PointerIndex;i++)if(i!=2)strokes[i]=emptyHid[i];
            foreach(var t in tracks.Values){
                double moving=t.stroke.Motion(now);
                if(t.stroke.Pressure<=0)continue;
                var current=strokes[t.channel];
                if(current.Pressure<=0||(current.Motion(now)==0&&moving>0)){
                    strokes[t.channel]=t.stroke;
                    sources[t.channel]=t.label;
                }
            }
        }
        void ResetMotion(){
            foreach(var track in tracks.Values)track.stroke.Reset();
            foreach(var s in strokes)s.Reset();
        }
    }
}
