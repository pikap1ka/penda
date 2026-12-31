// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.IO;
using System.Reflection;
using Penda.Contracts;

[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]
#if STUDIO
[assembly: AssemblyTitle("Penda Core 2.1 Studio")]
#elif LIGHT
[assembly: AssemblyTitle("Penda Core 2.0.0 Light")]
#else
[assembly: AssemblyTitle("Penda Core 2.0.0")]
#endif

namespace Penda.Core {
    public sealed partial class Engine : IPenCore {
        StreamOut output;
        Playback playback;
        PenContact contact;
        Parameters settings = new Parameters(3, .55, 0, 50, 50);
        PenFrame last;
        long writes, sound;
        bool disposed;

        public int ApiVersion { get { return Api.Version; } }
        public string Id {
            get {
#if STUDIO
                return "Penda Core 2.1 Studio";
#elif LIGHT
                return "Penda Core 2.0.0 Light";
#else
                return "Penda Core 2.0.0";
#endif
            }
        }

        void CheckOpen() {
            if (disposed) throw new ObjectDisposedException("Engine");
        }
        void CheckReady() {
            CheckOpen();
            if (playback == null)
                throw new InvalidOperationException("Call Initialize first.");
        }
        static void ValidateUnit(double value, string name) {
            if (!(value >= 0 && value <= 1)) throw new ArgumentOutOfRangeException(name);
        }

        public void Initialize(int mode, Func<string, Stream> openBank = null) {
            CheckOpen();
            if (playback != null)
                throw new InvalidOperationException("Engine already initialized.");
            if (mode < Api.Offline || mode > 3) throw new ArgumentOutOfRangeException("mode");
            var source = new Playback(mode == Api.Offline, openBank);
            source.Configure(options);
            source.Update(settings, 0);
            if (mode != Api.Offline) output = new StreamOut(mode, source);
            playback = source;
        }

        public void Update(Parameters value) {
            CheckReady();
            ValidateUnit(value.Volume, "Volume");
            ValidateUnit(value.Impact, "Impact");
            ValidateUnit(value.Space, "Space");
            if (value.Slot < 0 || value.Slot >= Catalog.Brushes.Length ||
                value.X < 5 || value.X > 95 || value.Y < 5 || value.Y > 95 ||
                value.StartX < 0 || value.StartX >= value.X)
                throw new ArgumentOutOfRangeException("value");
            bool curveChanged = settings.StartX != value.StartX || settings.X != value.X || settings.Y != value.Y;
            settings = value;
            if (curveChanged && last.HasPressure && continuing) previousPressure = Map(last.RawPressure);
            playback.Update(settings, continuing ? previousPressure : 0);
        }

        public double MapPressure(double raw) {
            CheckReady();
            ValidateUnit(raw, "raw");
            return Map(raw);
        }

        public OutputState Process(PenFrame frame) {
            CheckReady();
            // The initial and stopped states both have a zero time base.
            if (!(frame.TimeMs >= last.TimeMs && frame.TimeMs <= Double.MaxValue))
                throw new ArgumentOutOfRangeException("TimeMs");
            ValidateUnit(frame.Speed, "Speed");
            ValidateUnit(frame.RawPressure, "RawPressure");
            ValidateUnit(frame.RawPeak, "RawPeak");
            if (!(Math.Abs(frame.X) <= 1 && Math.Abs(frame.Y) <= 1))
                throw new ArgumentOutOfRangeException("position");
            if (frame.ReleaseLag < 0 || frame.ReleaseLag > 100)
                throw new ArgumentOutOfRangeException("ReleaseLag");
            var extras = incoming;
            incoming = default(PenExtras);
            if (frame.ChangedSource) ResetInput();
            double gain = PenGain(extras);
            bool blocked = frame.Blocked || gain == 0;
            bool touching = frame.Touching && !blocked;
            bool ending = frame.Hardware && frame.Released;
            double pressure = Unit(gain * (frame.HasPressure ? Map(frame.RawPressure) : frame.RawPressure));
            double peak = Unit(gain * (frame.Hardware ? Map(frame.RawPeak) : frame.RawPeak));
            double smooth = options["pressure.smooth"];
            if (smooth > 0 && continuing && touching && pressure > 0 && frame.HasPressure)
                pressure += (previousPressure-pressure) * Math.Exp(-(frame.TimeMs-last.TimeMs)/smooth);
            double speed = Motion(frame, extras);
            last = frame;
            var tip = new TipSample {
                Peak = blocked ? 0 : peak, Hardware = frame.Hardware, Released = frame.Released,
                ReleaseLag = frame.ReleaseLag, Confirmed = frame.Confirmed, ChangedSource = frame.ChangedSource
            };
            var soundFrame = new SoundFrame {
                Time = frame.TimeMs, Slot = Catalog.Brushes[settings.Slot].BaseSlot, Brush = settings.Slot,
                Speed = speed, Pressure = pressure,
                Volume = settings.Volume, Impact = settings.Impact, Space = settings.Space, X = frame.X, Y = frame.Y
            };
            Position(ref soundFrame, extras);
            bool strike = contact.Update(ref soundFrame, touching, tip, options["contact.debounce"]);
            if (touching && settings.Volume > 0 && Math.Max(pressure,peak) > 0)
                releaseWeight = Math.Max(pressure,peak);
            continuing = touching && !ending;
            double released = !blocked && !continuing ? releaseWeight : 0;
            if (!continuing) releaseWeight = 0;
            previousPressure = continuing ? pressure : 0;
            previousSpeed = continuing ? speed : 0;
            playback.Publish(soundFrame, strike, tip, frame.SpeedOnly, blocked, released);
            if (output != null) output.TrackUpdate(soundFrame.Speed > 0);
            bool rubbing = soundFrame.Speed > 0 && soundFrame.Pressure > 0 && settings.Volume > 0;
            return new OutputState(pressure, strike || rubbing, strike);
        }

        public void CancelLanding() {
            CheckReady();
            playback.CancelLanding();
        }

        public void Render(short[] stereo) {
            CheckReady();
            if (output != null) throw new InvalidOperationException("Render requires offline mode.");
            if (stereo == null) throw new ArgumentNullException("stereo");
            if (stereo.Length == 0 || stereo.Length % Api.Channels != 0)
                throw new ArgumentException("Expected interleaved stereo frames.", "stereo");
            if (playback.Render(stereo, 0, stereo.Length / Api.Channels)) sound++;
            writes++;
        }

        public string Status {
            get { CheckReady(); return output != null ? output.Status : "离线 · 44100 Hz · 立体声 PCM16"; }
        }
        public bool Failed {
            get { CheckReady(); return output != null && output.Failed; }
        }
        public long TotalWrites {
            get { CheckReady(); return output != null ? output.TotalWrites : writes; }
        }
        public long TotalSound {
            get { CheckReady(); return output != null ? output.TotalSound : sound; }
        }
        public string Report() {
            CheckReady();
            return output != null ? output.Report() :
                String.Format("{0} · 提交 {1} 块 · 非静音 {2} 块", Status, writes, sound);
        }

        public void Stop() {
            CheckReady();
            last = default(PenFrame);
            ResetInput();
            contact = default(PenContact);
            playback.Stop();
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            if (output != null) output.Dispose();
            output = null;
            playback = null;
        }
    }
}
