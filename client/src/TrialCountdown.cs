// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;

namespace Penda {
    sealed class TrialCountdown {
        internal readonly int Stage;
        internal double Elapsed;
        double last,waiting;
        bool previous;
        internal TrialCountdown(int stage,double now){Stage=stage;last=now;previous=stage==1;}
        internal bool Waiting {get{return !previous;}}
        internal bool Preparing {get{return Elapsed<3000;}}
        internal bool Done {get{return Elapsed>=23000||waiting>=60000;}}
        internal bool Sampling {get{return !Waiting&&!Preparing&&!Done;}}
        internal int Seconds {get{return (int)Math.Ceiling(Math.Max(0,(Waiting?60000-waiting:Preparing?3000-Elapsed:23000-Elapsed))/1000);}}
        internal void Update(double now,bool external){
            double delta=Math.Max(0,now-last);last=now;
            bool active=Stage==1||external;
            if(active&&previous)Elapsed+=delta;
            if(!active)waiting+=delta;else waiting=0;
            previous=active;
        }
    }

}
