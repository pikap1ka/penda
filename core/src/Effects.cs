// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using Penda.Contracts;

namespace Penda {
    // Isolate the buffer handed to an optional effect. An invalid callback cannot
    // leave a partially modified chunk in the device queue when it throws.
    internal sealed class EffectHook {
        readonly IStereoEffect processor;
        readonly short[] scratch = new short[2048];
        internal volatile bool Failed;
        internal EffectHook(IStereoEffect processor) { this.processor = processor; }
        internal void Run(short[] data,int start,int frames) {
            if (Failed) return;
            for (int i = 0; i < frames;) {
                int n = Math.Min(frames-i,scratch.Length/2);
                int offset = (start+i)*2;
                Array.Copy(data,offset,scratch,0,n*2);
                try { processor.Process(scratch,0,n); }
                catch (Exception) { Failed = true; return; }
                Array.Copy(scratch,0,data,offset,n*2);
                i += n;
            }
        }
    }

    internal sealed class StereoRack {
        sealed class Channel {
            double low, high, filtered;
            internal double Mix(double sample,double bass,double air,double cutoff) {
                low += .045*(sample-low);
                high += .46*(sample-high);
                sample += low*bass + (sample-high)*air;
                filtered += cutoff*(sample-filtered);
                return cutoff == 1 ? sample : filtered;
            }
            internal void Reset() { low = high = filtered = 0; }
        }
        readonly Channel left = new Channel(), right = new Channel();
        readonly double[] a = new double[1423], b = new double[1867];
        double bass,air,cutoff,wet;
        int ia,ib;
        bool enabled,limit;
        Options current;
        void Configure(Options options,bool clear) {
            if (current != options) {
                current = options;
                bass = Math.Pow(10,options["fx.low"]/20)-1;
                air = Math.Pow(10,options["fx.high"]/20)-1;
                cutoff = Math.Exp(-.037*options["fx.filter"]);
                limit = options["fx.limit"] != 0;
                double amount = options["fx.reverb"]*.01;
                clear |= (wet > 0 && amount == 0);
                wet = amount;
                enabled = bass != 0 || air != 0 || cutoff != 1 || wet != 0 || limit;
                clear |= !enabled;
            }
            if (clear) {
                left.Reset();
                right.Reset();
                Array.Clear(a,0,a.Length);
                Array.Clear(b,0,b.Length);
                ia = ib = 0;
            }
        }
        short Output(double sample) {
            if (limit) sample = 8192*Math.Tanh(sample/8192);
            return (short)Math.Round(Math.Max(-32768,Math.Min(32767,sample)));
        }
        internal void Run(Options options,short[] data,int offset,int count,bool clear) {
            Configure(options,clear);
            if (enabled) {
                for (int i = offset*2; i < (offset+count)*2; i += 2) {
                    double l = left.Mix(data[i],bass,air,cutoff);
                    double r = right.Mix(data[i+1],bass,air,cutoff);
                    if (wet > 0) {
                        double u = a[ia], v = b[ib];
                        a[ia] = l + .31*u + .35*v;
                        b[ib] = r + .35*u - .31*v;
                        if (++ia == a.Length) ia = 0;
                        if (++ib == b.Length) ib = 0;
                        l += wet*(.50*u+.18*v);
                        r += wet*(.50*v+.18*u);
                    }
                    data[i] = Output(l);
                    data[i+1] = Output(r);
                }
            }
            if (options.Effect != null) options.Effect.Run(data,offset,count);
        }
    }
}
