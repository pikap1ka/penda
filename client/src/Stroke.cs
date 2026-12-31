// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
namespace Penda {
    sealed class Stroke {
        IntPtr owner;
        double x0,y0,last;
        public double Pressure, Speed;
        internal TapCapture landing;
        internal Penda.Contracts.PenExtras extras;
        public void Reset(){owner=IntPtr.Zero;Pressure=Speed=0;landing=new TapCapture();extras=default(Penda.Contracts.PenExtras);}
        public void Feed(IntPtr device,double x,double y,double pressure,double time){
            if(owner!=IntPtr.Zero && device!=owner && time-last<80)return;
            landing.Observe(pressure,time);
            if(pressure<=0){owner=IntPtr.Zero;Pressure=Speed=0;return;}
            double dt=time-last;
            if(owner!=device || dt>80)Speed=0;
            else{
                double dx=x-x0,dy=(y-y0)*.63;
                double travel=Math.Sqrt(dx*dx+dy*dy);
                double v=travel<.000045?0:Math.Min(1,travel*1400/Math.Max(1.5,dt));
                Speed+=(v-Speed)*(1-Math.Exp(-Math.Max(2,dt)/10));
            }
            owner=device; Pressure=pressure;x0=x;y0=y;last=time;
        }
        public double Motion(double time){
            // A stalled stream stops rubbing, but is not a physical lift.
            if(time-last>80){owner=IntPtr.Zero;Pressure=Speed=0;}
            if(time-last>36 || Speed<.009)return 0;
            return Speed;
        }
    }
}
