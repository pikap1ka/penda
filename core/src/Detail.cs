// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;

namespace Penda {
    // One independent deck for each of the seven original contact banks.
    // A new deck may not put any of the last three sounds back too early.
    sealed class TouchDeck {
        readonly int[] order={0,1,2,3,4,5,6,7};
        int next=8,prev=-1,prev2=-1,prev3=-1;
        public int Draw(Random random){
            if(next==8)next=0;
            // Scan at most eight entries. No retry loop on the audio thread.
            int pick=next,eligible=0;
            for(int i=next;i<8;i++){
                int id=order[i];
                if(id!=prev&&id!=prev2&&id!=prev3&&random.Next(++eligible)==0)pick=i;
            }
            int n=order[pick];order[pick]=order[next];order[next++]=n;
            prev3=prev2;prev2=prev;prev=n;
            return n;
        }
    }
    sealed partial class SoundMixer {
        readonly TouchDeck[] decks={new TouchDeck(),new TouchDeck(),new TouchDeck(),
            new TouchDeck(),new TouchDeck(),new TouchDeck(),new TouchDeck()};
        // Reproducible offline renders. The live player supplies a session seed.
        readonly Random micro;
        public SoundMixer(int seed, Func<string,System.IO.Stream> openBank){
            micro=new Random(seed);
            samples=new SampleVoices(seed);
            ContactTone.Prepare(openBank);
        }
        double Centred(){return micro.NextDouble()-micro.NextDouble();}
        void Vary(Impact h,int id,double p){
            h.gain*=Math.Pow(10,.16*Centred()*variation/20);
            h.shade=.011*Centred()*variation;
            int variant=(int)Math.Round(decks[id].Draw(micro)*variation);
            h.contact.Start(id,variant,p);
        }

        // Follow only unusually sharp edges. A small part of the high band is
        // attenuated while the edge is present. Silence remains digital zero.
        double previous,edgeEnergy,signalEnergy,protection;
        double Refine(double x){
            double edge=x-previous;
            previous=x;
            edgeEnergy+=.022*(edge*edge-edgeEnergy);
            signalEnergy+=.022*(x*x-signalEnergy);
            double amount=Math.Min(1,3.2*edgeEnergy/(.00006+signalEnergy));
            protection+=(amount-protection)*(amount>protection?.045:.005);
            return x-.115*protection*edge;
        }
        void ClearDetail(){previous=edgeEnergy=signalEnergy=protection=0;}
    }
}
