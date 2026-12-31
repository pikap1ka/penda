// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using Penda.Contracts;
using Penda.Core;

// This program runs without a window, a physical pen or an audio device.
internal static class SdkExample {
    sealed class Softer : IStereoEffect {
        public void Process(short[] stereo,int frameOffset,int frames) {
            for (int i = 2*frameOffset; i < 2*(frameOffset+frames); i++)
                stereo[i] = (short)(stereo[i] * .8);
        }
    }
    public static void Main() {
        using (IPenCore core = new Engine()) {
            core.Initialize(Api.Offline);
            var brushes = ((IBrushCatalog)core).GetBrushes();
            int slot = brushes.Length-1;
            core.Update(new Parameters(slot,.55,0,50,50));
            var parameters = (IParameterSet)core;
            parameters.SetValue("pressure.gain",120);
            parameters.SetValue("pen.tilt",75);
            parameters.SetValue("fx.reverb",20);
            ((IProcessingChain)core).Configure(null,null,new Softer());
            // SetSamples accepts decoded mono PCM, not the WAV file header.
            var noise = new Random(135);
            var lift = new short[1323];
            for (int i = 0; i < lift.Length; i++)
                lift[i] = (short)(noise.Next(-4200,4200) * (1 - i/(double)lift.Length));
            ((ISampleBank)core).SetSamples(SampleLayer.Up,new[] { lift });
            var stereo = new short[882];
            for (int j = 0; j < 20; j++) {
                ((IExpressivePen)core).SetPenExtras(new PenExtras {
                    Available=PenFeatures.Tilt, TiltX=30, TiltY=12
                });
                core.Process(new PenFrame(j*10,.55,j<12?.4:0,true));
                core.Render(stereo);
            }
            Console.WriteLine("{0}, {1} brushes, {2} controls, {3} audible blocks",
                core.Id,brushes.Length,parameters.GetControls().Length,core.TotalSound);
            foreach (var meter in ((ICoreMeters)core).ReadMeters())
                Console.WriteLine("{0} {1}",meter.Name,meter.Value);
        }
    }
}
