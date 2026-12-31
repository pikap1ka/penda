// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.Diagnostics;
using System.IO;
using Penda.Contracts;

namespace Penda {
    // The control thread owns PenContact. The render thread owns SoundMixer.
    // Both offline and live rendering use the same pending landing and mixer.
    internal sealed class Playback {
        readonly object gate = new object();
        readonly SoundMixer mixer;
        readonly StereoRack effects = new StereoRack();
        Options current;
        bool reset;
        double up, upTime;
        internal volatile int Peak;
        readonly Stopwatch clock;
        SoundFrame latest;
        PendingContact pending;
        double cursorMs;

        internal Playback(bool offline, Func<string, Stream> openBank) {
            mixer = new SoundMixer(offline ? Api.OfflineSeed : Environment.TickCount, openBank);
            if (!offline) clock = Stopwatch.StartNew();
        }

        internal void Configure(Options options) {
            lock (gate) current = options;
        }

        internal void Publish(SoundFrame frame, bool strike, TipSample tip, bool speedOnly, bool blocked, double release) {
            lock (gate) {
                if (clock == null) cursorMs = Math.Max(cursorMs, frame.Time);
                else frame.Time = clock.Elapsed.TotalMilliseconds;
                latest = frame;
                if (blocked || tip.ChangedSource) up = 0;
                else if (release > 0 && frame.Volume > 0) { up = release; upTime = frame.Time; }
                if (blocked) pending.Cancel();
                else pending.Publish(frame, strike, tip, speedOnly, frame.Time);
            }
        }

        // No input timestamp or onset state is refreshed by a parameter change.
        internal void Update(Parameters settings, double pressure) {
            lock (gate) {
                latest.Volume = settings.Volume;
                latest.Slot = Catalog.Brushes[settings.Slot].BaseSlot;
                latest.Brush = settings.Slot;
                latest.Impact = settings.Impact;
                latest.Space = settings.Space;
                latest.Pressure = pressure;
                if (settings.Volume == 0) up = 0;
                if (settings.Volume == 0 || settings.Impact == 0) pending.Cancel();
            }
        }

        internal void CancelLanding() {
            lock (gate) pending.Cancel();
        }

        internal void Stop() {
            lock (gate) {
                pending.Cancel();
                reset = true;
                up = 0;
                latest.Speed = latest.Pressure = 0;
                latest.Time = cursorMs = 0;
            }
        }

        internal bool Render(short[] block, int offset, int count) {
            SoundFrame frame, hit;
            bool strike;
            double now, delay;
            Options options;
            bool clear;
            double release;
            lock (gate) {
                now = clock == null ? cursorMs : clock.Elapsed.TotalMilliseconds;
                options = current;
                clear = reset;
                reset = false;
                release = now - upTime <= 100 ? up : 0;
                up = 0;
                frame = latest;
                strike = pending.Take(now, out hit);
                delay = clock == null ? pending.Remaining(now) : 0;
            }
            if (clock != null && now - frame.Time > 100) frame.Speed = 0;
            mixer.Setup(options,clear,release);
            if (strike) mixer.Strike(hit);
            // A large offline buffer may straddle the end of a soft onset's
            // settling window. Advance to that sample before taking the hit.
            int first = delay > 0 ? Math.Min(count, (int)Math.Ceiling(delay * Api.Rate / 1000)) : count;
            mixer.Render(frame, block, offset, first);
            if (first < count) {
                if (pending.Take(now + first * 1000.0 / Api.Rate, out hit)) mixer.Strike(hit);
                mixer.Render(frame, block, offset + first, count - first);
            }
            if (clock == null) cursorMs += count * 1000.0 / Api.Rate;
            effects.Run(options,block,offset,count,clear);
            int peak = 0;
            for (int i = offset * 2; i < (offset + count) * 2; i++)
                peak = Math.Max(peak,Math.Abs((int)block[i]));
            Peak = peak;
            return peak > 8;
        }
    }
}
