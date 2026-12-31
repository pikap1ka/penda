// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Windows.Forms;
using Penda.Contracts;

namespace Penda {
    sealed partial class MainWindow {
        // Lock the input surface at contact. Keep all device and screen details private.
        Rectangle contactArea;
        bool inContact;
        double contactX,contactY;
        bool audibleFrame=true;
        static double Position(int value,int start,int size){
            double t=Math.Max(-1,Math.Min(1,2.0*(value-start)/size-1));
            return t*(2-Math.Abs(t));
        }
        PenFrame Frame(double now,double speedValue,double raw,int channel,Point point,Rectangle padArea,bool controls){
            audibleFrame=AllowWriting(!padArea.IsEmpty);
            bool touching=audibleFrame&&!controls&&channel>=0&&raw>0;
            if(touching){
                if(!inContact){
                    contactArea=padArea.Width>0&&padArea.Height>0?padArea:
                        simulate?new Rectangle(0,0,1000,1000):Screen.FromPoint(point).Bounds;
                }
                contactX=Position(point.X,contactArea.Left,contactArea.Width);
                contactY=Position(point.Y,contactArea.Top,contactArea.Height);
            }
            inContact=touching&&!(tip.Hardware&&tip.Released);
            return new PenFrame(Math.Max(0,now-sessionStart),speedValue,raw,channel>=0&&channel!=PointerIndex){
                X=contactX,Y=contactY,RawPeak=tip.Peak,Hardware=tip.Hardware,Touching=touching,
                Confirmed=tip.Confirmed,ChangedSource=tip.ChangedSource,Released=tip.Released,
                ReleaseLag=tip.ReleaseLag,SpeedOnly=Compatible,Blocked=controls
            };
        }
        void Submit(double now,double speedValue,double raw,int channel,Point point,Rectangle area,bool controls){
            PenFrame frame=Frame(now,speedValue,raw,channel,point,area,controls);
            ApplyParameters();
            var extended=sound as IExpressivePen;
            if(extended!=null)extended.SetPenExtras(channel>=0&&channel<PointerIndex&&frame.Touching?
                strokes[channel].extras:default(PenExtras));
            lastState=sound.Process(frame);
            CoreHost.CheckedPressure(lastState.Pressure);
        }
    }
}
