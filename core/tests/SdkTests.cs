// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.Collections.Generic;
using Penda.Contracts;

internal static partial class Tests {
    sealed class Callbacks : IPressureProcessor, IMotionProcessor, IStereoEffect {
        internal bool fail;
        internal int maps, motions, effects;
        public double Map(double raw,Parameters settings) {
            maps++;
            return fail ? Double.NaN : raw / 2;
        }
        public double Transform(PenFrame frame,PenExtras extras) {
            motions++;
            return fail ? Double.PositiveInfinity : frame.Speed / 2;
        }
        public void Process(short[] stereo,int offset,int count) {
            effects++;
            if (fail) { stereo[0]=32767; throw new InvalidOperationException(); }
            Array.Clear(stereo,offset*2,count*2);
        }
    }

    static short[][] Clips() {
        var variants = new[] { new short[167],new short[313],new short[191] };
        var random = new Random(524);
        foreach (var data in variants)
            for (int i=0; i<data.Length; i++) data[i]=(short)random.Next(-9000,9000);
        return variants;
    }

    static string Sound(int slot, string key, double value, bool samples, Callbacks callbacks) {
        using (var core=Open()) {
            core.Update(new Parameters(slot,.60,0,50,50));
            if (key!=null) ((IParameterSet)core).SetValue(key,value);
            if (callbacks!=null) ((IProcessingChain)core).Configure(callbacks,callbacks,callbacks);
            if (samples) {
                var bank=(ISampleBank)core;
                var clips=Clips();
                bank.SetSamples(SampleLayer.Down,clips);
                bank.SetSamples(SampleLayer.Rub,clips);
                bank.SetSamples(SampleLayer.Up,clips);
                foreach (var data in clips) Array.Clear(data,0,data.Length);
            }
            var block=new short[882];
            var dataOut=new byte[22*block.Length*2];
            for (int j=0; j<22; j++) {
                var extras=new PenExtras { TiltX=55,TiltY=18,Rotation=60,Eraser=true,Buttons=3,
                    Available=PenFeatures.Tilt|PenFeatures.Rotation|PenFeatures.Buttons|PenFeatures.Eraser };
                ((IExpressivePen)core).SetPenExtras(extras);
                double p=j<7?.42:j<12?.75:0;
                core.Process(new PenFrame(j*10,j<5?.41:.71,p,true));
                core.Render(block);
                Buffer.BlockCopy(block,0,dataOut,j*block.Length*2,block.Length*2);
            }
            if (callbacks!=null) {
                if (callbacks.fail) Check(callbacks.maps==1 && callbacks.motions==1 && callbacks.effects==1,
                    "Bad callbacks disabled");
                else Check(callbacks.maps>1 && callbacks.motions==22 && callbacks.effects==22 &&
                    core.TotalSound==0, "Effect ran before metering");
            }
            return Digest(dataOut);
        }
    }

    static void Sdk() {
        using (var core=Open()) {
            var catalog=(IBrushCatalog)core;
            var settings=(IParameterSet)core;
            var bank=(ISampleBank)core;
            var pen=(IExpressivePen)core;
            var chain=(IProcessingChain)core;
            Check(!(core is IReportDecoder), "Separate device module");
            var brushes=catalog.GetBrushes();
            Check(brushes.Length==(studio?12:7),"Brush count");
            var names=new HashSet<string>();
            var sounds=new HashSet<string>();
            for(int i=0;i<brushes.Length;i++) {
                var b=brushes[i];
                Check(b.Key.Length<=48 && b.Group.Length>0 && b.BaseSlot>=0 && b.BaseSlot<7 &&
                    names.Add(b.Key) && sounds.Add(Sound(i,null,0,false,null)), "Distinct brush "+i);
            }
            brushes[0]=null;
            Check(catalog.GetBrushes()[0]!=null,"Isolated catalog");
            var controls=settings.GetControls();
            Check(controls.Length==22,"Control count");
            string normal=Sound(3,null,0,false,null), packed=Sound(3,null,0,true,null);
            Check(normal!=packed,"Samples copied");
            foreach(var spec in controls) {
                Check(names.Add(spec.Key) && spec.Key.Length<=48 && spec.Name.Length>0,"Unique controls");
                Equal(settings.GetValue(spec.Key),spec.Initial,"Initial "+spec.Key);
                Throws<ArgumentException>(()=>settings.SetValue(spec.Key,Double.NaN));
                Throws<ArgumentException>(()=>settings.SetValue(spec.Key,spec.Max+1));
                if (spec.Kind!=ControlKind.Slider)
                    Throws<ArgumentException>(()=>settings.SetValue(spec.Key,.5));
                if (spec.Key=="contact.debounce") continue;
                bool sample=spec.Key.StartsWith("sample.");
                double changed=spec.Initial==spec.Max?spec.Min:spec.Max;
                if (spec.Kind==ControlKind.Choice) changed=1;
                string rendered=Sound(3,spec.Key,changed,sample,null);
                Check(rendered!=(sample?packed:normal),"Audible control "+spec.Key);
            }
            var failed=new Callbacks { fail=true };
            Check(Sound(3,null,0,false,failed)==normal,"Bad callback bypass");
            Sound(3,null,0,false,new Callbacks());
            var hook=new Callbacks();
            chain.Configure(hook,hook,null);
            Equal(core.MapPressure(.6),.3,"Map hook");
            Equal(core.Process(new PenFrame(0,1,.7,true)).Pressure,.35,"Single hook mapping");
            chain.Configure(null,null,null);
            core.Stop();
            settings.SetValue("contact.debounce",70);
            core.Process(new PenFrame(0,0,.5,true) { Released=true });
            Check(!core.Process(new PenFrame(60,0,.5,true)).Strike,"Adjusted debounce");
            Throws<ArgumentException>(()=>bank.SetSamples(SampleLayer.Down,null));
            Throws<ArgumentException>(()=>bank.SetSamples(SampleLayer.Up,new short[9][]));
            Throws<ArgumentException>(()=>bank.SetSamples(SampleLayer.Rub,new[]{new short[0]}));
            Throws<ArgumentException>(()=>bank.SetSamples(SampleLayer.Rub,new[]{new short[441001]}));
            Throws<ArgumentException>(()=>bank.SetSamples((SampleLayer)3,Clips()));
            Throws<ArgumentException>(()=>pen.SetPenExtras(new PenExtras{ TiltX=Double.NaN }));
            Throws<ArgumentException>(()=>pen.SetPenExtras(new PenExtras{ Rotation=361 }));
            Throws<ArgumentException>(()=>pen.SetPenExtras(new PenExtras{ Buttons=4 }));
            Throws<ArgumentException>(()=>settings.SetValue("missing",0));
            Check(((ICoreMeters)core).ReadMeters().Length>0,"Meters");
        }
        // Stationary contact, with all built-in impact audio disabled: the only
        // possible signal is a true release. Hover and reconnect must stay quiet.
        using (var core=Open()) {
            core.Update(new Parameters(3,.7,0,50,50,0,.72));
            var bank=(ISampleBank)core;
            bank.SetSamples(SampleLayer.Up,Clips());
            var block=new short[882];
            core.Process(new PenFrame(0,0,0,true));
            core.Render(block);
            Check(Silent(block),"No release on hover");
            core.Process(new PenFrame(10,0,.65,true));
            core.Stop();
            core.Process(new PenFrame(0,0,0,true));
            core.Render(block);
            Check(Silent(block),"No release on reconnect");
            core.Process(new PenFrame(10,0,.65,true));
            core.Process(new PenFrame(20,0,0,true));
            core.Render(block);
            Check(!Silent(block),"Release sample");
            core.Process(new PenFrame(30,0,0,true));
            core.Render(block);
            Check(Silent(block),"No double release");
            bank.SetSamples(SampleLayer.Up,new short[0][]);
            core.Process(new PenFrame(40,0,.65,true));
            core.Process(new PenFrame(50,0,0,true));
            core.Render(block);
            Check(Silent(block),"Layer cleared");
        }
    }
}
