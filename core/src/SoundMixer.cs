// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;

namespace Penda {
    // A complete snapshot crosses the thread boundary. Only normalized position
    // reaches the mixer, never desktop coordinates or a device handle.
    struct SoundFrame {
        internal int Slot,Brush;
        internal double Time;
        internal double Speed,Pressure,Volume,Impact,Space,X,Y;
    }

    struct PenContact {
        double x,y;
        bool down,canStrike,hasLifted;
        double pressedAt,releasedAt;

        internal bool Update(ref SoundFrame frame,bool touching,TipSample onset,double debounce){
            bool ending=onset.Hardware&&onset.Released;
            bool finalReport=down&&ending;
            if(touching&&!down){
                pressedAt=frame.Time;
                canStrike=!hasLifted||(pressedAt-releasedAt)>=debounce;
            }
            if(touching){
                x=frame.X;
                y=frame.Y;
            }else frame.Pressure=frame.Speed=0;
            // A complete short tap has already lifted, even though it was
            // published as a single active frame. Do not add a tick to its lockout.
            if((down||touching)&&(!touching||ending)){
                releasedAt=frame.Time-onset.ReleaseLag;
                hasLifted=true;
            }
            down=touching&&!ending;
            // Hold the sound in place while the nib's short tail dies away.
            frame.X=x;
            frame.Y=y;
            if((!touching&&!finalReport)||!canStrike||onset.Peak<=0)return false;
            canStrike=false;
            // A later pressure increase may start rubbing but isn't a new landing.
            return (frame.Time-pressedAt)<32&&frame.Impact>0&&frame.Volume>0;
        }
    }

    // The 09 contact bank and fine-grained friction share the same stereo mixer
    // for WASAPI and waveOut. All buffer counts are frames, not channel samples.
    sealed partial class SoundMixer {
        readonly Friction friction=new Friction();
        readonly SampleVoices samples;
        double variation;
        internal void Setup(Options options,bool reset,double release){
            variation=options["tone.variation"]/100;
            samples.Setup(options,reset,release);
        }
#if STUDIO
        double dark,mid,light,weave;
        int lastBrush;
        double Colour(double input,int brush,double speed,double pressure){
            if(lastBrush!=brush){dark=mid=light=weave=0;lastBrush=brush;}
            dark+=.055*(input-dark);
            mid+=.24*(input-mid);
            light+=.63*(input-light);
            switch(brush){
                case 7:return .64*input+.98*dark+.36*mid;
                case 8:return .19*input+1.58*dark+.48*mid;
                case 9:return .9*input+.78*(input-mid)+.21*(light-dark);
                case 10:return Math.Tanh((.6*input+1.32*(mid-dark))*(1.7+pressure*1.6))*.6;
                case 11:
                    weave+=speed*.004;
                    if(weave>2*Math.PI)weave-=2*Math.PI;
                    return (input+.53*(light-mid))*(.77+.21*Math.Sin(weave)+.12*Math.Sin(weave*3));
                default:return input;
            }
        }
#endif
        double[] rub=new double[512];
        double pan,depth,tone,level,rubGain,contactAge=1,rubLow,rubHigh;
        int quietFrames,slot;
        bool started;

        sealed class Impact {
            public int index;
            public double gain,shade,warm;
            public readonly ContactTone contact=new ContactTone();

            public double Next(){
                double value=contact.Next(index++);
                warm+=.18*(value-warm);
                double sample=(value+shade*(value-warm))*gain;
                if(index>=contact.SampleCount)gain=0;
                return sample;
            }
        }
        readonly Impact[] hits={new Impact(),new Impact(),new Impact(),new Impact()};

        internal void Strike(SoundFrame frame){
            if(frame.Impact<=0||frame.Pressure<=0||frame.Volume<=0)return;
            contactAge=0;
            var h=hits[slot];
            slot=(slot+1)%hits.Length;
            h.index=0;
            h.warm=0;
            double p=frame.Pressure;
            samples.Strike(frame.Impact*p);
            h.gain=frame.Impact*p*(1.48-.48*p);
            Vary(h,Preset.Order[frame.Slot].Id,p);
            // Start a fresh tap at its point of contact, even after a long hover.
            pan=.9*frame.X*frame.Space;
            depth=frame.Y;
        }

        static short Output(double sample){
            return (short)Math.Round(29490*Math.Tanh(sample));
        }

        internal void Render(SoundFrame frame,short[] output,int offset,int count){
            double force=frame.Pressure;
            double speed=force>0?frame.Speed:0;
            bool overlay=samples.Move(speed,force);
            double target=.9*frame.X*frame.Space;
            if(!started){
                level=frame.Volume;
                pan=target;
                depth=frame.Y;
                started=true;
            }
            if(!overlay&&speed==0&&quietFrames>=Friction.Rate/5&&Math.Abs(tone)<.00001&&
                hits[0].gain==0&&hits[1].gain==0&&hits[2].gain==0&&hits[3].gain==0){
                level=frame.Volume;
                rubGain=rubLow=rubHigh=tone=0;
                ClearDetail();
                pan=target;
                depth=frame.Y;
                Array.Clear(output,offset*2,count*2);
                return;
            }
            if(rub.Length<count)rub=new double[count];
            friction.Render(rub,count,speed,force,.78,frame.Slot);
            double rubTarget=speed>0?Math.Min(1,force/.20)*(.29+.47*Math.Sqrt(force)):0;
            for(int j=0;j<count;j++){
                double sound=rub[j]/32768.0;
                rubGain+=(rubTarget-rubGain)*(rubTarget>rubGain?.0024:.0032);
                if(contactAge<1)contactAge+=1.0/2250;
                rubLow+=.124*(sound-rubLow);
                rubHigh+=.38*(sound-rubHigh);
                sound=.24*sound+.93*(rubHigh-rubLow);
                sound*=rubGain*(.16+.84*Math.Min(1,contactAge*contactAge));
                foreach(var h in hits)if(h.gain>0)sound+=h.Next();
#if STUDIO
                if(frame.Brush>=7)sound=Colour(sound,frame.Brush,speed,force);
#endif
                if(overlay)sound+=samples.Read();
                sound=Refine(sound);
                pan+=(target-pan)*.003;
                depth+=(frame.Y-depth)*.002;
                level+=(frame.Volume-level)*.005;
                tone+=(sound-tone)*.18;
                sound+=(tone-sound)*(.29*(1-depth)*frame.Space);
                sound*=level*1.55*(1+frame.Space*depth*.18);
                int sample=2*(offset+j);
                output[sample]=Output(sound*Math.Sqrt(1-pan));
                output[sample+1]=Output(sound*Math.Sqrt(1+pan));
            }
            quietFrames=speed==0?Math.Min(Friction.Rate,quietFrames+count):0;
        }
    }
}
