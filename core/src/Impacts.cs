// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Penda {
    sealed partial class SoundMixer {
        // Contact is a one-shot. Build the contact bank once, before opening the audio device.
        sealed partial class ContactTone {
            internal const int Length=3087;
            const double rate=44100,ms=44.1,tau=2*Math.PI;
            struct Band {
                readonly double a,b,c;
                double x1,x2,y1,y2;
                public Band(double hz,double width){
                    double w=tau*hz/rate,k=Math.Sin(w)*width/(2*hz);
                    a=k/(1+k);b=2*Math.Cos(w)/(1+k);c=(k-1)/(1+k);
                    x1=x2=y1=y2=0;
                }
                public double Filter(double x){
                    double y=a*(x-x2)+b*y1+c*y2;
                    x2=x1;x1=x;y2=y1;y1=y;
                    return y;
                }
            }
            const int NylonBytes=65536,NylonCharsPerLine=1024;
            static IEnumerable<char> NylonText(Stream stream){
                // Read enough for BOM detection even if the provider returns one byte at a time.
                var bytes=new byte[256];
                int size=0;
                while(size<4){
                    int n=stream.Read(bytes,size,bytes.Length-size);
                    if(n==0)break;
                    size+=n;
                }
                int total=size,skip=0;
                Encoding encoding=Encoding.UTF8;
                // Preserve StreamReader's BOMs. UTF-32 LE shares a prefix with UTF-16 LE.
                foreach(var candidate in new Encoding[]{Encoding.UTF8,Encoding.UTF32,
                        new UTF32Encoding(true,true),Encoding.Unicode,Encoding.BigEndianUnicode}){
                    byte[] bom=candidate.GetPreamble();
                    if(size<bom.Length)continue;
                    int i=0;
                    while(i<bom.Length&&bytes[i]==bom[i])i++;
                    if(i==bom.Length){encoding=candidate;skip=i;break;}
                }
                var decoder=encoding.GetDecoder();
                var chars=new char[encoding.GetMaxCharCount(bytes.Length)];
                for(;;){
                    // Flush at EOF so a truncated final character cannot disappear.
                    int count=decoder.GetChars(bytes,skip,size-skip,chars,0,size==0);
                    for(int i=0;i<count;i++)yield return chars[i];
                    if(size==0)yield break;
                    skip=0;
                    // At the limit only probe for EOF. Never decode a byte over budget.
                    size=stream.Read(bytes,0,Math.Min(bytes.Length,NylonBytes-total+1));
                    total+=size;
                    if(total>NylonBytes)throw new InvalidDataException("Nylon.csv");
                }
            }
            static double[] Spectrum(char[] line,int length){
                string[] db=new string(line,0,length).Split(new[]{','},97);
                if(db.Length!=96)throw new InvalidDataException("Nylon.csv");
                return Array.ConvertAll(db,v=>{
                    int level;
                    if(!Int32.TryParse(v,System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture,out level)||level<0||level>1000)
                        throw new InvalidDataException("Nylon.csv");
                    return Math.Pow(10,-level/20.0);
                });
            }
            static double[][] Magnitudes(Func<string,Stream> open){
                if(open==null)return null;
                // 8 contacts x 15 spectra. 62.5 Hz bins, 4 ms hops. No source PCM.
                var frames=new double[120][];
                var line=new char[NylonCharsPerLine];
                int row=0,length=0;
                bool cr=false;
                using(var stream=RequireStream(open,"Nylon.csv")){
                    foreach(char c in NylonText(stream)){
                        if(row==frames.Length||(cr&&c!='\n')||c=='\0')
                            throw new InvalidDataException("Nylon.csv");
                        cr=c=='\r';
                        if(cr)continue;
                        if(c=='\n'){
                            frames[row++]=Spectrum(line,length);
                            length=0;
                        }else{
                            if(length==line.Length)throw new InvalidDataException("Nylon.csv");
                            line[length++]=c;
                        }
                    }
                    if(cr)throw new InvalidDataException("Nylon.csv");
                    if(length>0)frames[row++]=Spectrum(line,length);
                    if(row!=frames.Length)throw new InvalidDataException("Nylon.csv");
                }
                return frames;
            }
            static Stream RequireStream(Func<string,Stream> open,string name){
                Stream stream=open(name);
                if(stream==null)throw new InvalidDataException("Missing bank stream: "+name);
                return stream;
            }
            sealed class Voice {
                readonly Random r;
                readonly double[] x=new double[Length];
                public readonly float[] clip=new float[Length];
                double R(){return r.NextDouble();}
                double N(){return (R()+R()+R()-1.5)*2;}
                double Drift(){return .93+.14*R();}
                // A short, inharmonic slip or bending tine. Decay is in milliseconds.
                void Slip(double offset,double hz,double endHz,double decay,double gain){
                    int start=(int)(ms*offset);
                    double phase=0,bend=decay*.53,sign=R()<.5?1:-1;
                    for(int i=start;i<Length&&i-start<decay*ms*7;i++){
                        double t=(i-start)/ms;
                        phase+=tau*(endHz+(hz-endHz)*Math.Exp(-t/bend))/rate;
                        x[i]+=gain*sign*Math.Sin(phase)*Math.Exp(-t/decay);
                    }
                }
                // Friction at different fibre scales, with aperiodic stick/slip.
                void Fibres(double offset,double hz,double width,double decay,double gain,double rough){
                    var b=new Band(hz,width);var smooth=new Band(hz,width*1.8);
                    double patch=1,level=1;
                    int start=(int)(offset*ms),next=start;
                    double trim=gain*Math.Sqrt(25000/width);
                    for(int i=start;i<Length;i++){
                        if(i>=next){patch=1+rough*(2*R()-1);next=i+6+(int)(R()*95);}
                        level+=.10*(patch-level);
                        double y=smooth.Filter(b.Filter(N()));
                        x[i]+=y*trim*level*Math.Exp(-(i-start)/(ms*decay));
                    }
                }
                void Cream(){
                    // Tension collapses into the cream, then tiny air pockets close.
                    double k=Drift();
                    Fibres(0,435*k,305,19,.29,.47);
                    Slip(.3,875*k,318*k,7.6,.62);
                    Slip(1.3,1270*k,632*k,4.2,.30);
                    for(int i=0;i<14;i++){
                        double d=(i+R())/14,f=795+R()*1300;
                        Slip(.6+44*d,f,f*(.21+.18*R()),2.1+R()*3.5,(.39+.45*R())*(1-.53*d));
                    }
                    Fibres(2,780,490,21,.16,.78);
                }
                void WetBrush(){
                    // A wet tuft opening. Single brief meniscus and many much
                    // smaller capillaries, no dry panel component.
                    Fibres(0,1050,860,24,.12,.2);
                    Fibres(.3,2690,1660,23,.087,.34);
                    Fibres(1,510,380,16,.16,.3);
                    double f=455+R()*92;
                    Slip(.4,f,f*2.13,10.5,.86);
                    Slip(.8,956*Drift(),1530,6.5,.33);
                    for(int i=0;i<19;i++){
                        double d=(i+R())/19,hz=923+R()*1730;
                        Slip(d*42,hz,hz*(1.18+.55*R()),1.2+2.3*R(),(.13+.27*R())*(1-d*.69));
                    }
                }
                void Tablet(int variant,double[][] nylon){
                    if(nylon==null){
                        // Independent procedural example for hosts without a spectrum bank.
                        Fibres(0,480*Drift(),260,12,.7,.32);
                        Fibres(.2,1750*Drift(),1050,5,.27,.26);
                        Slip(.1,1350*Drift(),830,3.2,.56);
                        return;
                    }
                    // Resynthesise short-time energy with fresh phases and a
                    // continuous phase trajectory for each nylon resonance.
                    for(int k=0;k<96;k++){
                        double hz=(k+1)*62.5;
                        double phase=R()*tau,step=tau*hz/rate;
                        double a=Math.Sin(phase),b=Math.Sin(phase-step),c=2*Math.Cos(step);
                        double weight=hz<115?.09:hz<510?.62:hz<2100?1.23:1.18;
                        for(int i=0;i<Length;i++){
                            double frame=i/(4*ms);
                            int j=(int)frame;
                            if(j>=14)break;
                            double m=nylon[variant*15+j][k],n=nylon[variant*15+j+1][k];
                            x[i]+=weight*(m+(n-m)*(frame-j))*a;
                            double next=c*a-b;b=a;a=next;
                        }
                    }
                    Fibres(0,1190,565,5,.23,.25);
                    Fibres(.3,2150,1150,8,.11,.55);
                    Slip(.1,1450*Drift(),1160,2.3,.59);
                }
                void Pencil(){
                    // A very short graphite skid, with almost no impact.
                    Fibres(0,1690*Drift(),540,26,.33,.68);
                    Fibres(0,2960*Drift(),850,23,.39,.69);
                    Fibres(.4,4640,1710,16,.17,.66);
                    Fibres(.1,920,730,9,.17,.28);
                    for(int i=0;i<32;i++){
                        double t=R(),hz=1760+2270*R();
                        Slip(32*t*t,hz,hz*.83,.24+.42*R(),.23*(1-t));
                    }
                }
                void Letter(){
                    // The inked split nib flexes against thin paper. Two different
                    // contacts within the first millisecond, quickly damped by ink.
                    double f=Drift();
                    Fibres(0,760*f,400,8,.27,.4);
                    Fibres(.25,1820,990,9,.16,.68);
                    Fibres(.55,3900,1350,8,.19,.41);
                    Slip(0,1850*f,1600*f,2.2,.85);
                    Slip(.14,3910*f,3770*f,3.8,.54);
                    Slip(.34,5770*f,5570*f,1.4,.27);
                    Slip(.48+R()*.41,2560*f,2440*f,4.7,.56);
                    Fibres(1.4,2230,1030,16,.15,.82);
                }
                void Charcoal(){
                    // Keep the sand in the approved charcoal, with less low punch.
                    Fibres(0,276*Drift(),150,10,.24,.53);
                    Fibres(0,697*Drift(),630,16,.32,.88);
                    Fibres(.2,1260*Drift(),780,21,.45,.89);
                    for(int i=0;i<22;i++){
                        double t=R(),f=795+R()*1080;
                        Slip(t*t*35,f,f*.90,.6+R()*1.5,.36*(1-t*.78));
                    }
                }
                void Sugar(){
                    // A soft gel core, a few coarse fissures, then a dense
                    // shower of small sugar crystals. All belong to one press.
                    Fibres(0,620,460,12,.23,.43);
                    Slip(.2,1030,435,6.1,.75);
                    Slip(.85,710,310,4.7,.44);
                    for(int i=0;i<12;i++){
                        double start=i==0?.28:(1+i*3.5)*(.82+.28*R());
                        double power=(1-.054*i)*(.78+.48*R());
                        double f=1800+R()*1500;
                        Slip(start,f,f*.81,.8+R(),power);
                        for(int j=0;j<10;j++){
                            double hz=2810+R()*4350;
                            double age=R();
                            Slip(start+age*age*5,hz,hz*.91,.16+R()*.51,power*(.16+.46*R())*(1-.74*age));
                        }
                    }
                    Fibres(.1,4930,2170,8,.094,.92);
                }
                public Voice(int id,int index,double[][] nylon){
                    r=new Random(44761+id*113+index*7919);
                    switch(id){
                        case 0:Cream();break;
                        case 1:WetBrush();break;
                        case 2:Tablet(index,nylon);break;
                        case 3:Sugar();break;
                        case 4:Letter();break;
                        case 5:Pencil();break;
                        case 6:Charcoal();break;
                    }
                    double power=0;
                    for(int i=0;i<x.Length;i++){
                        // Only de-click the very edges. No scripted crescendo.
                        double tail=id==2?Math.Min(1,(54-i/ms)/12):Math.Min(1,(63-i/ms)/16);
                        x[i]*=Math.Max(0,tail)*Math.Min(1,i/14.0);
                        power+=x[i]*x[i];
                    }
                    double[] target={2.70,2.20,3.32,2.39,1.85,2.00,2.62};
                    double scale=target[id]/Math.Sqrt(power);
                    for(int i=0;i<Length;i++)clip[i]=(float)(x[i]*scale);
                }
            }
            // Precompute once, on the control thread. Do not keep the provider,
            // its streams or the source buffers. Failed initialization is retryable.
            static readonly object gate=new object();
            static ContactFamily[,] pressureBank;
            static bool hasBank;
            public static void Prepare(Func<string,Stream> open){
                lock(gate){
                    if(pressureBank!=null){
                        if(hasBank!=(open!=null))throw new InvalidOperationException("Bank mode changed.");
                        return;
                    }
                    var spectra=Magnitudes(open);
                    var families=MakeFamilies(open,spectra);
                    pressureBank=families;
                    hasBank=open!=null;
                }
            }
            public void Start(int material,int variant,double p){
                pressure=pressureBank[material,variant];
                SetWeight(p);
            }
            public double Next(int n){
                return (tip*pressure.tip[n]+center*pressure.center[n]+load*pressure.load[n])*trim;
            }
        }
    }
}
