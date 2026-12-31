// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
namespace Penda {
    struct TipSample {
        internal double Peak;
        internal int ReleaseLag;
        internal bool Hardware,Released,Confirmed,ChangedSource;
    }

    // The driver can request several audio blocks in the same callback.
    // Use a bounded time window, never a block counter, to resolve a soft
    // first report. A released tap or a firm contact is immediately ready.
    struct PendingContact {
        const double SettleMs=18;
        SoundFrame hit;
        double queued;
        bool pending,hardware,ready;

        // A real pen can supersede the pointer below the user's threshold.
        // Keep that silent candidate only until the end of the onset window.
        double WaitLimit {get{return hit.Pressure>0?SettleMs:32;}}
        internal double Remaining(double now){
            return pending&&!ready?Math.Max(0,WaitLimit-(now-queued)):0;
        }
        internal void Cancel(){pending=false;}

        internal void Publish(SoundFrame frame,bool strike,TipSample tip,bool speedOnly,double now){
            if(frame.Volume<=0||frame.Impact<=0){Cancel();return;}
            if(strike){
                hit=frame;
                hit.Pressure=tip.Peak;
                hardware=tip.Hardware;
                queued=now;
                pending=true;
                ready=speedOnly;
            }else if(!pending||ready)return;
            else if(now-queued>=WaitLimit||tip.ChangedSource){
                ready=true;return;
            }else if(tip.Hardware){
                // A real reading replaces pointer emulation, even if quieter.
                hit.Pressure=hardware?Math.Max(hit.Pressure,tip.Peak):tip.Peak;
                hardware=true;
                ready=hit.Pressure>0;
            }
            if(tip.Released||(tip.Confirmed&&hit.Pressure>0)||hit.Pressure>=.8)ready=true;
        }
        internal bool Take(double now,out SoundFrame value){
            value=hit;
            if(!pending)return false;
            double age=now-queued;
            if(!ready&&age<WaitLimit)return false;
            pending=false;
            return age<=100&&hit.Pressure>0;
        }
    }

}
