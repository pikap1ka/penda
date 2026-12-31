// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
namespace Penda {
    sealed class Friction {
        public const int Rate=44100;
        readonly Voice[] voices=new Voice[7];
        double[] prior;
        int current=-1;
        public Friction(){
            for(int i=0;i<voices.Length;i++)voices[i]=new Voice(Preset.Order[i].Id);
        }
        public void Render(double[] samples,int count,double speed,double pressure,double gain,double notch){
            int next=Math.Max(0,Math.Min(6,(int)Math.Round(notch)));
            voices[next].Render(samples,count,speed,pressure,gain);
            if(current>=0&&next!=current){
                // Only fade the outgoing voice at a switch. No other presets
                // play along the way when the user clicks a distant stop.
                if(prior==null||prior.Length<count)prior=new double[count];
                voices[current].Render(prior,count,0,0,0);
                int fade=Math.Min(265,count);
                for(int i=0;i<fade;i++){
                    double m=(i+1)/(double)fade;
                    samples[i]=prior[i]+(samples[i]-prior[i])*m;
                }
                voices[current].Silence();
            }
            current=next;
        }
        sealed class Voice {
            readonly Random random=new Random(714);
            readonly Material material;
            readonly Glide glide;
            readonly Tablet tablet;
            readonly int preset;
            double volume, motion, weight, low, top, mid, fine, grain, weave, scrape, surface;
            double body,point,pointVelocity,wood,woodVelocity;
            double velvet,lead,hush,air,paper;
            public Voice(int index){
                preset=index;
                switch(index){
                    case 0: glide=new Glide();break;
                    case 1: material=new Dew();break;
                    case 2: tablet=new Tablet();break;
                    case 3: material=new Sugar();break;
                    case 4: material=new Letter();break;
                    case 5: break; // Original soft graphite
                    case 6: material=new Charcoal();break;
                }
            }
            public void Silence(){
                volume=motion=weight=0;
                if(tablet!=null)tablet.Idle();
            }
            public void Render(double[] samples,int count,double speed,double pressure,double gain){
                double target=speed<=0||pressure<=0?0:gain*Math.Pow(speed,.36)*(.42+.8*Math.Sqrt(pressure));
                if(material!=null)material.Begin(target>0,count);
                if(glide!=null)glide.Begin(target>0,count);
                if(tablet!=null)tablet.Begin(target>0,count);
                // Once the envelope is silent, avoid evaluating every silent sample.
                if(target==0&&volume<.00001){volume=0;Array.Clear(samples,0,count);return;}
                double rough=tablet!=null?Tablet.Roughness:.30;
                for(int i=0;i<count;i++){
                    volume+=(target-volume)*(target>volume?.005:preset==0?.0023:.0037);
                    if(volume<.00001 && target==0){samples[i]=0;continue;}
                    motion+=(speed-motion)*.002;
                    weight+=(pressure-weight)*.002;
                    double noise=(random.NextDouble()+random.NextDouble()+random.NextDouble()-1.5);
                    if(preset!=5&&tablet==null){
                        double surfaceSound=preset==0?glide.Next(motion,weight,noise):material.Next(motion,weight,noise);
                        samples[i]=(Math.Tanh(surfaceSound*volume*.36)*32767);
                        continue;
                    }
                    // Small clusters of grains and slower variation in paper texture.
                    if(random.NextDouble()<.018+.13*motion)grain=random.NextDouble();
                    if(random.NextDouble()<.0006+.003*motion)weave=random.NextDouble();
                    surface+=.012*(weave-surface);
                    scrape+=.18*(grain-scrape);
                    double textureGain=(.34+1.18*scrape)*(.34+1.14*surface);
                    double rub=noise*(.84+rough*(textureGain-.84));
                    low+=.047*(rub-low);
                    mid+=(.145+.15*motion)*(rub-mid);
                    top+=(.39+.28*motion)*(rub-top);
                    fine+=.64*(top-fine);
                    // Two damped resonances of the pencil and the paper. Filter the
                    // friction above them so the individual grains don't hiss.
                    double f=.27+.12*motion+.045*surface;
                    pointVelocity+=f*(fine-mid-point-.39*pointVelocity);
                    point+=f*pointVelocity;
                    lead+=(.26+.36*rough)*(point-lead);
                    if(tablet!=null){
                        double tone=tablet.Next(motion,weight,rub,fine-mid,lead);
                        samples[i]=(Math.Tanh(tone*volume*.36)*32767);
                        continue;
                    }
                    woodVelocity+=.125*(mid-low-wood-.3*woodVelocity);
                    wood+=.125*woodVelocity;
                    body+=.25*(mid-low-body);
                    paper+=(.09+.07*motion)*(rub-paper);
                    air+=(.33+.19*motion)*(rub-air);
                    hush+=(.17+.24*rough)*(air-paper-hush);
                    velvet+=(.15+.16*rough)*(body-velvet);
                    double graphite=(.70*velvet+(.35+.19*weight)*wood+(.19+.35*rough)*lead+.18*hush)*1.15;
                    samples[i]=(Math.Tanh(graphite*volume*.36)*32767);
                }
            }
        }
        // Shares the tip and grain filters with graphite.
        sealed class Tablet {
            public const double Roughness=.05;
            double attack,edge,soft,board,glide,padSpeed,pad;
            int idle=Rate;
            public void Idle(){idle=Rate;}
            public void Begin(bool down,int count){
                if(down&&idle>Rate/15)attack=1;
                idle=down?0:Math.Min(Rate,idle+count);
            }
            public double Next(double motion,double weight,double rub,double high,double lead){
                edge+=.38*(high-edge);
                soft+=.42*(edge-soft);
                attack*=.997;
                board+=.038*(rub-board);
                glide+=(.12+.10*motion)*(rub-glide);
                double freq=.094+.027*motion+.009*weight;
                padSpeed+=freq*(glide-board-pad-.26*padSpeed);
                pad+=freq*padSpeed;
                return 1.28*((.58+attack*1.4)*pad+.29*(glide-board)+(.07+.38*Roughness)*soft+(.09+attack*.44)*lead);
            }
        }
    }
}
