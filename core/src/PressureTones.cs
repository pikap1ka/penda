// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.IO;
namespace Penda {
    sealed partial class SoundMixer {
        sealed partial class ContactTone {
            // Three pressure states of the SAME tip. They share a single onset,
            // read position and release. Precompute outside the audio thread.
            sealed class ContactFamily {
                internal readonly float[] tip,center,load;
                internal readonly double tc,cl,tl,target;
                readonly Random random;
                readonly double scale;
                double R(){return random.NextDouble();}
                static double Inner(float[] a,float[] b){
                    double result=0;
                    for(int n=0;n<a.Length;n++)result+=(double)a[n]*b[n];
                    return result;
                }
                static void Unit(float[] x){
                    double power=Inner(x,x);
                    if(!(power>0))throw new InvalidDataException("Empty contact.");
                    double norm=1/Math.Sqrt(power);
                    for(int i=0;i<x.Length;i++)x[i]=(float)(x[i]*norm);
                }
                // A band of closely spaced fibres or particles. Sparse excitation
                // leaves separate grains, dense excitation sounds like a soft pad.
                // Decay starts immediately. All times here are milliseconds.
                void Grain(float[] dest,double hz,double width,double decay,double gain,
                           double rough,double density=1,double start=0,double softness=.55){
                    var body=new Band(hz*scale,width);
                    var damp=new Band(hz*scale,width*1.55);
                    int first=(int)(start*ms),end=Math.Min(Length,(int)((start+6*decay)*ms));
                    double fall=Math.Exp(-1/(decay*ms)),amp=gain*Math.Sqrt(25000/(width*density));
                    double variation=1,aim=1;
                    int next=0;
                    for(int n=first;n<end;n++){
                        if(n>=next){
                            aim=1+rough*(2*R()-1);
                            next=n+6+(int)(110*R());
                        }
                        variation+=.08*(aim-variation);
                        double input=(density>=1||R()<density)?(R()+R()+R()-1.5)*2:0;
                        double band=damp.Filter(body.Filter(input));
                        double edge=Math.Min(1,(n-first)/(softness*ms));
                        double tail=Math.Min(1,(Length-1-n)/(14*ms));
                        dest[n]+=(float)(band*amp*variation*edge*tail);
                        amp*=fall;
                    }
                }
                // Gentle changes in the contact area of an already excited tip.
                // Drive a strongly damped resonance with noise, never a pitched ping.
                void Yield(float[] dest,double high,double low,double span,double decay,
                           double gain,double drag,double jitter){
                    double y=0,v=0,follow=0,patch=0;
                    double amp=gain,fall=Math.Exp(-1/(decay*ms)),shift=1;
                    for(int i=0;i<Length;i++){
                        if(i%55==0)patch=R()*2-1;
                        follow+=.018*(patch-follow);
                        if(i%16==0)shift=Math.Exp(-i/(span*ms));
                        double f=(low+(high-low)*shift)*scale*(1+jitter*follow);
                        double w=tau*f/rate;
                        v+=w*((R()+R()+R()-1.5)*2-y-drag*v);
                        y+=w*v;
                        dest[i]+=(float)(y*amp*(1+.36*follow)*Math.Min(1,i/52.0)*Math.Min(1,(Length-i-1)/650.0));
                        amp*=fall;
                    }
                }
                static void Add(float[] dest,float[] src,double weight){
                    for(int n=0;n<Length;n++)dest[n]+=(float)(weight*src[n]);
                }
                // Retain the spectral fingerprint of the original contact while
                // changing the balance of tip, surface and flex under load.
                static void Extract(float[] dest,float[] src,double hz,double lowPart,double highPart,double decay){
                    double alpha=1-Math.Exp(-tau*hz/rate),mem=0,env=1,fall=Math.Exp(-1/(ms*decay));
                    for(int n=0;n<Length;n++){
                        mem+=alpha*(src[n]-mem);
                        dest[n]=(float)((lowPart*mem+highPart*(src[n]-mem))*env);
                        env*=fall;
                    }
                }
                internal const int HoneyLength=4410;
                void ReadContact(int id,int index,short[] cuts){
                    int size=tip.Length,offset=(id*8+index)*3*size;
                    for(int n=0;n<size;n++){
                        tip[n]=cuts[offset+n]/32768f;
                        center[n]=cuts[offset+size+n]/32768f;
                        load[n]=cuts[offset+2*size+n]/32768f;
                    }
                }
                void Tablet(float[] src){
                    // The small nylon lip is audible at a grazing angle. Higher
                    // force couples the captured resonances of the tablet face.
                    Extract(tip,src,1160,0,1,10);
                    Grain(tip,1750,720,5,.083,.35);
                    Extract(load,src,490,1,.12,115);
                    Grain(load,340,130,16,.053,.23);
                    Grain(load,1120,640,5,.031,.34);
                    Add(center,src,1);
                }
                void Pencil(float[] src){
                    // A few fine paper ridges vs a broad, dragged graphite edge.
                    Extract(tip,src,2590,.12,1,12);
                    Grain(tip,3570,1120,8,.12,.58,.13);
                    Grain(tip,2280,750,9,.07,.51,.16,.5);
                    Add(center,src,1);
                    Grain(load,1210,790,22,.34,.69,.20);
                    Grain(load,1750,680,27,.24,.82,.085,.48);
                    Grain(load,670,460,16,.14,.61,.37);
                    Add(load,src,.95);
                }
                void Letter(float[] src){
                    // A fine split nib kisses the surface. Under pressure the
                    // shoulders flex and the inked paper damps the bright tine.
                    Extract(tip,src,2750,.08,1,6);
                    Grain(tip,4400,1340,4,.05,.34);
                    Add(center,src,1);
                    Extract(load,src,1560,1,.27,88);
                    Grain(load,860,428,13,.139,.47);
                    Grain(load,1860,930,15,.089,.42,.29,.4);
                    Grain(load,1250,162,7,.095,.37,1,.55);
                }
                void Charcoal(float[] src){
                    // Discrete dust at low pressure, coarse chalk crumbling
                    // against the surface when the load bears on the whole edge.
                    Extract(tip,src,1430,.12,1,15);
                    Grain(tip,1880,1210,12,.14,.91,.04);
                    Add(center,src,1);
                    Extract(load,src,750,1,.18,85);
                    Grain(load,466,325,19,.235,.75,.12);
                    Grain(load,960,610,23,.172,.94,.045,.3);
                    Grain(load,1670,970,24,.093,.84,.022,.66);
                }
                void Sugar(float[] src){
                    // Isolated crystals give way to a much denser crackle.
                    // Retain the soft candy core throughout.
                    Extract(tip,src,760,1,.055,12);
                    Grain(tip,1190,785,10,.074,.66);
                    Grain(tip,3360,860,6,.046,.85,.014,1.2);
                    Add(center,src,1);
                    Extract(load,src,1450,.77,1.23,126);
                    Grain(load,3710,2060,18,.13,.89,.027,.28);
                    Grain(load,2490,1200,22,.08,.90,.031,1.0);
                    Yield(load,790,445,9,17,.32,.69,.23);
                }
                public ContactFamily(int id,int index,float[] original,short[] cuts){
                    int count=id==0&&cuts!=null?HoneyLength:Length;
                    tip=new float[count];center=new float[count];load=new float[count];
                    random=new Random(84097+id*1487+index*2131);
                    scale=.945+.11*R();
                    switch(id){
                        case 0:
                        case 1:
                            if(cuts!=null)ReadContact(id,index,cuts);
                            else{
                                // Use only the procedural Cream/WetBrush voices.
                                Extract(tip,original,1650,.42,1,16);
                                Add(center,original,1);
                                Extract(load,original,840,1,.25,68);
                            }
                            break;
                        case 2:Tablet(original);break;
                        case 3:Sugar(original);break;
                        case 4:Letter(original);break;
                        case 5:Pencil(original);break;
                        case 6:Charcoal(original);break;
                    }
                    Unit(tip);Unit(center);Unit(load);
                    tc=Inner(tip,center);cl=Inner(center,load);tl=Inner(tip,load);
                    target=Math.Sqrt(Inner(original,original))*(id==0?.82:id==1?.86:1);
                }
            }

            static short[] ReadCuts(Func<string,Stream> open,string name,int samples){
                if(open==null)return null;
                using(var stream=RequireStream(open,name))
                using(var reader=new BinaryReader(stream)){
                    byte[] bytes=reader.ReadBytes(samples*2);
                    if(bytes.Length!=samples*2||stream.ReadByte()!=-1)throw new InvalidDataException(name);
                    var data=new short[samples];
                    Buffer.BlockCopy(bytes,0,data,0,bytes.Length);
                    return data;
                }
            }
            static ContactFamily[,] MakeFamilies(Func<string,Stream> open,double[][] spectra){
                short[] soft=ReadCuts(open,"SoftContacts.pcm",2*8*3*Length);
                short[] honey=ReadCuts(open,"Honey.pcm",8*3*ContactFamily.HoneyLength);
                var families=new ContactFamily[7,8];
                for(int id=0;id<7;id++)for(int j=0;j<8;j++){
                    var voice=new Voice(id,j,spectra);
                    families[id,j]=new ContactFamily(id,j,voice.clip,id==0?honey:soft);
                }
                return families;
            }
            ContactFamily pressure;
            public int SampleCount{get{return pressure.tip.Length;}}
            double tip,center,load,trim;
            void SetWeight(double force){
                // The timbre depends on the measured landing, never on elapsed time.
                // Make ordinary tablet pressure reach the middle of the range.
                double u=force*(1.43-.43*force),v=1-u;
                tip=v*v;center=2.45*u*v;load=u*u;
                double power=tip*tip+center*center+load*load+2*(tip*center*pressure.tc+
                    center*load*pressure.cl+tip*load*pressure.tl);
                trim=pressure.target/Math.Sqrt(Math.Max(1e-8,power));
            }
        }
    }
}
