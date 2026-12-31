// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;

namespace Penda {
    // Mono sample overlays are mixed ahead of the existing position and volume stages.
    internal sealed class SampleVoices {
        sealed class Lane {
            short[][] clips;
            short[] current;
            int cursor, previous = -1;
            bool randomize;
            double gain, strength;
            readonly Random random;
            internal Lane(Random random) { this.random = random; }
            internal bool Playing { get { return current != null; } }
            internal void Setup(short[][] data, double level, bool vary, bool clear) {
                if (clips != data || clear) {
                    current = null;
                    previous = -1;
                    clips = data;
                }
                gain = level / (100.0 * 32768);
                if (gain == 0) current = null;
                randomize = vary;
            }
            internal void Start(double weight) {
                if (clips.Length == 0 || weight <= 0 || gain <= 0) return;
                int index = 0;
                if (randomize && clips.Length > 1) {
                    index = random.Next(previous < 0 ? clips.Length : clips.Length - 1);
                    if (previous >= 0 && index >= previous) index++;
                }
                previous = index;
                current = clips[index];
                strength = weight;
                cursor = 0;
            }
            internal void Move(double weight) {
                if (weight <= 0) current = null;
                else if (current == null) Start(weight);
                else strength = weight;
            }
            internal double Read(bool repeat) {
                if (current == null) return 0;
                int edge = Math.Min(cursor + 1,current.Length - cursor);
                double ramp = Math.Min(1.0,edge / Math.Min(64.0, Math.Max(1.0,current.Length/4.0)));
                double value = current[cursor++] * gain * strength * ramp;
                if (cursor == current.Length) {
                    current = null;
                    if (repeat) Start(strength);
                }
                return value;
            }
        }
        readonly Lane down, rub, up;
        internal SampleVoices(int seed) {
            var random = new Random(seed);
            down = new Lane(random);
            rub = new Lane(random);
            up = new Lane(random);
        }
        internal void Setup(Options options, bool clear, double release) {
            bool random = options["sample.random"] != 0;
            down.Setup(options.Layers[0],options["sample.down"],random,clear);
            rub.Setup(options.Layers[1],options["sample.rub"],random,clear);
            up.Setup(options.Layers[2],options["sample.up"],random,clear);
            if (release > 0) up.Start(release);
        }
        internal void Strike(double weight) { down.Start(weight); }
        internal bool Move(double speed, double pressure) {
            rub.Move(speed > 0 && pressure > 0 ? Math.Sqrt(speed * pressure) : 0);
            return rub.Playing || down.Playing || up.Playing;
        }
        internal double Read() { return down.Read(false) + rub.Read(true) + up.Read(false); }
    }
}
