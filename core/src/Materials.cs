// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;

namespace Penda {
    // All distances are scaled by pen travel. A fresh contact starts a new
    // surface, while even a short pause stops the exciter immediately.
    abstract class Material {
        protected readonly Random random;
        protected bool moving;
        int gap=Friction.Rate;
        protected Material(int seed){random=new Random(seed);}
        public virtual void Begin(bool down,int count){
            moving=down;
            if(!down){gap=Math.Min(Friction.Rate,gap+count);return;}
            if(gap>Friction.Rate/25)Land(gap>Friction.Rate/6);
            gap=0;
        }
        protected double R(){return random.NextDouble();}
        protected double Noise(){return R()+R()+R()-1.5;}
        protected virtual void Land(bool fresh){}
        public abstract double Next(double speed,double pressure,double noise);

        // Smoothed spatial variation of the material, not a periodic LFO.
        protected struct Patch {
            double remaining,target,value;
            public double Read(Random random,double travel,double span,double ease){
                if((remaining-=travel)<=0){
                    target=random.NextDouble();
                    remaining=span*(.2+random.NextDouble()*1.6);
                }
                return value+=(target-value)*ease;
            }
        }
        protected struct Low {
            double z;
            public double Run(double input,double alpha){return z+=alpha*(input-z);}
        }
        // A short, heavily damped response excited only by rubbing or a fleck.
        protected struct Body {
            double x,v;
            public double Run(double input,double frequency,double damping){
                v+=frequency*(input-x-damping*v);
                x+=frequency*v;
                return x;
            }
        }
    }

    // Sugar crust giving way to a soft, sticky centre. Distance wears
    // the crust away, while local variations keep long strokes alive.
    sealed class Sugar : Material {
        Patch layer,tension;
        Low baseLine,skin,edge,grain,drag,soft,round;
        Body gel,fold,depth,shell,skinTear;
        double crust,load,speedLag,space,fissure,breaks,flex,catchForce,shard,tear,press;
        public Sugar():base(9377){}
        protected override void Land(bool fresh){
            crust=fresh?1:.78;
            space=5+R()*12;
            fissure=breaks=flex=catchForce=shard=tear=press=load=speedLag=0;
        }
        public override double Next(double speed,double pressure,double noise){
            double travel=.095+.72*speed;
            load+=.00075*(pressure-load);
            speedLag+=.00032*(speed-speedLag);
            crust*=1-.00038*travel;
            double patch=layer.Read(random,travel,1690,.00084);
            double stretch=tension.Read(random,travel,274,.004);
            double slowing=Math.Max(0,speedLag-speed);
            double coating=.37+.68*crust+.41*patch*patch+.41*(speed-speedLag)-.32*slowing;
            double filling=.37+.56*(1-crust)+.17*load;

            // The tip drags a ridge of gel until it slips, breaking a
            // scattering of fine crystals in the same patch of coating.
            if(moving&&(space-=travel)<=0){
                double force=.2+.8*R();
                space=(19+R()*R()*279)*(1.23-.56*load)*(1+3*slowing);
                flex+=(R()-.5)*force*(.76+.74*stretch)*(1+5*slowing);
                catchForce+=force;
                breaks+=force*(.42+.8*R());
                fissure=0;
            }
            if(moving&&(fissure-=travel)<=0){
                fissure=(2+R()*R()*21)/(.24+breaks);
                double strength=(.11+.97*breaks)*R();
                shard+=(R()-.5)*strength;
                tear+=strength;
            }
            flex*=.934;catchForce*=.991;breaks*=.987;
            shard*=.61;tear*=.944;
            press+=.062*(catchForce-press);
            double mid=skin.Run(noise,.29)-baseLine.Run(noise,.034);
            double bright=edge.Run(noise,.84)-grain.Run(noise,.32);
            double pull=drag.Run(flex,.23)-soft.Run(flex,.035);
            double slip=pull+mid*(.10+.78*press);
            double body=gel.Run(slip,.109+.009*stretch-.006*load,.26);
            double roll=fold.Run(slip,.078+.018*patch,.42);
            double weight=depth.Run(slip,.024+.008*speedLag,.42);
            double tack=skinTear.Run(mid*(.05+.45*press)+.53*pull,.18+.087*stretch,.51);
            double sticky=filling*(.85*body+.16*roll-.68*weight-.76*tack+.23*slip);
            double crack=shard+bright*(.053+.62*tear);
            double fine=shell.Run(crack,.36+.22*stretch,.53);
            double grit=coating*(.80*crack+1.15*fine);
            return 1.20*round.Run(sticky+grit,.66);
        }
    }

    // A fine split nib on laid letter paper. Fibres briefly catch one
    // edge. The ink-loaded tip cushions them under a heavier hand.
    sealed class Letter : Material {
        Patch paper,ink;
        Low baseLine,tip,pen,pulp,steel,wet,detail,polish;
        Body nib,shoulder;
        double gap,pluck,trace,opening,load;
        public Letter():base(9021){}
        protected override void Land(bool fresh){
            gap=42+95*R();pluck=trace=0;opening=fresh?.83:.42;
        }
        public override double Next(double speed,double pressure,double noise){
            double travel=.14+.92*speed;
            double tooth=paper.Read(random,travel,175,.014);
            double pool=ink.Read(random,travel,1250,.0017);
            if(moving&&(gap-=travel)<=0){
                gap=11+R()*R()*167;
                double force=R();
                pluck+=(R()-.5)*force*(.34+.58*tooth);
                trace+=force*force*.92;
            }
            opening*=.998;pluck*=.84;trace*=.985;
            load+=.00075*(pressure-load);
            double baseInk=tip.Run(noise,.27)-baseLine.Run(noise,.068);
            double writing=pen.Run(baseInk,.23);
            double body=wet.Run(writing,.13);
            double paperBand=steel.Run(noise,.58)-pulp.Run(noise,.20);
            double fibre=detail.Run(paperBand*(.050+.25*trace)+.68*pluck,.68);
            double down=nib.Run(fibre,.58,.34);
            double up=shoulder.Run(writing+.24*pluck,.305,.53);
            double gloss=(.74+.69*tooth)*(.99+.22*speed-.24*load);
            double line=polish.Run(down*.70+fibre*.70,.62);
            return body*(.66+.42*pool)+up*(.50+.25*load)+
                gloss*(.87*line+.13*paperBand*(.50+opening));
        }
    }

    // Compressed charcoal crossing the tooth of coarse drawing paper.
    // Larger grains break apart into a muted, fast dust layer.
    sealed class Charcoal : Material {
        Patch ridge,pore;
        Low baseLine,shaft,upper,mute,dust,veil,blur;
        Body stick;
        double distance,fragment,chips,powder,scrape;
        public Charcoal():base(7123){}
        protected override void Land(bool fresh){distance=12;fragment=chips=powder=0;}
        public override double Next(double speed,double pressure,double noise){
            double travel=.16+.85*speed;
            double tooth=ridge.Read(random,travel,232,.009);
            double grit=pore.Read(random,travel,11,.18);
            if(moving&&(distance-=travel)<=0){
                double size=R();
                distance=4+size*(78-35*tooth);
                fragment+=(R()-.5)*(.24+.99*size)*(.81+.58*pressure);
                chips+=size*size;
            }
            fragment*=.80;chips*=.938;
            powder+=.20*(chips-powder);
            scrape+=.024*(tooth-scrape);
            double mid=shaft.Run(noise,.34)-baseLine.Run(noise,.069);
            double crack=upper.Run(fragment,.47)-mute.Run(fragment,.085);
            double scatter=Noise();
            double fleck=dust.Run(scatter,.67)-veil.Run(scatter,.28);
            double edge=(.15+1.04*scrape)*(.18+1.04*grit+.52*powder);
            double core=stick.Run(mid+.83*crack,.228,.53);
            return core*.43+blur.Run((mid*.41+fleck*.20)*edge+crack*(.8+.8*scrape),.60);
        }
    }
}

