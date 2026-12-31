// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using Penda.Contracts;

namespace Penda.Core {
    public sealed partial class Engine : IBrushCatalog, IParameterSet, ISampleBank,
        ICoreMeters, IExpressivePen, IProcessingChain {
        Options options = new Options();
        PenExtras incoming;
        IPressureProcessor pressureHook;
        IMotionProcessor motionHook;
        int rejected;
        double previousPressure, previousSpeed, releaseWeight;
        bool continuing;

        public BrushInfo[] GetBrushes() { CheckReady(); return (BrushInfo[])Catalog.Brushes.Clone(); }
        public ControlInfo[] GetControls() { CheckReady(); return Catalog.Describe(); }
        public double GetValue(string key) { CheckReady(); return options[key]; }
        void Change(Options next) {
            options = next;
            playback.Configure(next);
        }
        public void SetValue(string key, double value) {
            CheckReady();
            Change(options.WithValue(key,value));
        }
        public void SetSamples(SampleLayer layer, short[][] mono44100) {
            CheckReady();
            Change(options.WithLayer(layer,mono44100));
        }
        public void Configure(IPressureProcessor pressure, IMotionProcessor motion, IStereoEffect effect) {
            CheckReady();
            pressureHook = pressure;
            motionHook = motion;
            rejected = 0;
            Change(options.WithEffect(effect));
        }
        public void SetPenExtras(PenExtras extras) {
            CheckReady();
            if (((int)extras.Available & ~15) != 0 || !(Math.Abs(extras.TiltX) <= 90) ||
                !(Math.Abs(extras.TiltY) <= 90) || !(extras.Rotation >= 0 && extras.Rotation <= 360) ||
                (extras.Buttons & ~3) != 0) throw new ArgumentOutOfRangeException("extras");
            incoming = extras;
        }
        public Meter[] ReadMeters() {
            CheckReady();
            int failures = rejected + (options.Effect != null && options.Effect.Failed ? 1 : 0);
            return new[] {
                new Meter("笔触",Catalog.Brushes[settings.Slot].Name),
                new Meter("压感",previousPressure.ToString("P0")),
                new Meter("笔速",previousSpeed.ToString("P0")),
                new Meter("峰值",String.Format("{0:P0}",playback.Peak/32768.0)),
                new Meter("采样",String.Format("{0} / {1} / {2}",options.Layers[0].Length,
                    options.Layers[1].Length,options.Layers[2].Length)),
                new Meter("已停用回调",failures.ToString())
            };
        }

        static double Unit(double value) { return Math.Max(0,Math.Min(1,value)); }
        static double Signed(double value) { return Math.Max(-1,Math.Min(1,value)); }
        double Map(double raw) {
            if (raw == 0) return 0;
            double mapped;
            if (pressureHook != null) {
                try {
                    mapped = pressureHook.Map(raw,settings);
                    ValidateUnit(mapped,"pressure");
                    return Unit(mapped * (options["pressure.gain"] / 100));
                } catch (Exception) { pressureHook = null; rejected++; }
            }
            mapped = PressureCurve.Map(settings,raw);
            return Unit(mapped * (options["pressure.gain"] / 100));
        }
        double Motion(PenFrame frame, PenExtras extras) {
            double speed = frame.Speed;
            if (motionHook != null) {
                try {
                    double result = motionHook.Transform(frame,extras);
                    ValidateUnit(result,"speed");
                    speed = result;
                } catch (Exception) { motionHook = null; rejected++; }
            }
            double rise = continuing ? Math.Max(0,frame.Speed-last.Speed) : 0;
            double boost = options["speed.accel"] * .01 * (speed*speed + rise);
            return Unit(speed * (options["speed.gain"] / 100) * (1 + boost));
        }
        static bool Has(PenExtras e, PenFeatures f) { return (e.Available & f) != 0; }
        double ActionGain(string key) {
            switch ((int)options[key]) {
                case 1: return .5;
                case 2: return 1.5;
                case 3: return 0;
                default: return 1;
            }
        }
        double PenGain(PenExtras extras) {
            double gain = 1;
            if (Has(extras,PenFeatures.Eraser) && extras.Eraser) gain *= ActionGain("pen.eraser");
            if (Has(extras,PenFeatures.Buttons)) {
                if ((extras.Buttons & 1) != 0) gain *= ActionGain("pen.side1");
                if ((extras.Buttons & 2) != 0) gain *= ActionGain("pen.side2");
            }
            return gain;
        }
        void Position(ref SoundFrame sound, PenExtras extras) {
            double x = sound.X + options["space.pan"] / 100;
            double y = sound.Y + options["space.depth"] / 100;
            if (Has(extras,PenFeatures.Tilt)) {
                x += extras.TiltX / 90 * (options["pen.tilt"]/100);
                y += extras.TiltY / 90 * (options["pen.tilt"]/100);
            }
            if (Has(extras,PenFeatures.Rotation))
                x += Math.Sin(extras.Rotation*Math.PI/180) * (options["pen.rotation"]/100);
            sound.X = Signed(x);
            sound.Y = Signed(y);
        }
        void ResetInput() {
            incoming = default(PenExtras);
            continuing = false;
            previousPressure = previousSpeed = releaseWeight = 0;
        }
    }
}
