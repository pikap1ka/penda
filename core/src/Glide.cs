// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;

namespace Penda {
    // A continuous, low drag with tiny irregular contacts along its edge.
    // Each contact is a short, independently shaped fragment of friction.
    sealed class Glide {
        sealed class Fleck {
            int left;
            double angle,step,change,tail,level,shape,fade;
            public void Clear(){left=0;}
            public void Begin(Random r,double level){
                double size=r.NextDouble();
                double freq=1030+Math.Pow(size,1.22)*6420;
                angle=r.NextDouble()*6.28;
                step=freq*2*Math.PI/Friction.Rate;
                double span=18+51*(1-size)*(1-size);
                change=step*(r.NextDouble()*.94-.29)/span;
                fade=Math.Exp(-1.4/span);
                shape=.25+.36*size;
                this.level=level*(.60+.86*size);tail=1;
                left=(int)(3*span);
            }
            public double Tick(double friction){
                if(left==0)return 0;
                left--;
                angle+=step;step+=change;
                tail*=fade;
                return level*tail*(1-tail*tail*tail)*((1-shape)*Math.Sin(angle)+shape*friction);
            }
        }
        readonly Fleck[] flecks={new Fleck(),new Fleck(),new Fleck(),new Fleck(),new Fleck(),new Fleck()};
        int cursor;
        readonly Random rng=new Random(34819);
        double load,force,baseLine,slow,drag,film,skin,edge,glow,veil;
        double distance,density,clump,front,touch;
        int gap=Friction.Rate;
        public void Begin(bool moving,int count){
            if(!moving){gap=Math.Min(Friction.Rate,gap+count);return;}
            if(gap>Friction.Rate/22){
                // No trigger sound on touchdown, including repeated strokes.
                touch=0;
                foreach(var fleck in flecks)fleck.Clear();
                distance=.5+11*rng.NextDouble();
                density=0;clump=0;front=0;
            }
            gap=0;
        }
        public double Next(double speed,double pressure,double noise){
            double travel=.26+.43*speed;
            load+=.00062*(pressure-load);
            touch+=.0026*(1-touch);
            // Soft displacement of the layer. Stronger pressure makes it fuller.
            baseLine+=.002*(noise-baseLine);
            slow+=.012*(noise-slow);
            drag+=.014*(slow-baseLine-drag);
            force+=.011*(drag-force);
            film+=(.097+.04*speed)*(noise-film);
            skin+=.19*(film-slow-skin);
            edge+=.38*(noise-edge);
            glow+=.27*(edge-film-glow);
            veil+=.106*(skin-veil);

            // Unevenly distributed clusters of fine, overlapping releases. The
            // delay is a random distance along the stroke, not a repeating beat.
            if((density-=travel)<=0){
                double r=rng.NextDouble();
                clump=.06+.94*r*r;
                density=220+1300*rng.NextDouble();
            }
            front+=.002*(clump-front);
            if((distance-=travel)<=0){
                double n=rng.NextDouble();
                distance=4-Math.Log(.00001+.99999*rng.NextDouble())*(43+145*(1-front));
                double strength=(.14+.78*n*n)*(.41+1.26*front);
                flecks[cursor].Begin(rng,strength);
                cursor=(cursor+1)%flecks.Length;
            }
            double roll=(1.46*drag+.92*force)*(.72+.38*load);
            double glide=(.14*skin+.38*veil+.11*glow)*(.56+.84*front);
            double layer=0;
            for(int i=0;i<flecks.Length;i++)layer+=flecks[i].Tick(1.55*(edge-film)+.52*(noise-edge));
            return 1.31*touch*(roll+glide+.64*Math.Tanh(layer*(3.86-1.10*speed)));
        }
    }
}
