// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Penda {
    // External display labels stay out of diagnostics. Unknown models keep
    // the standard descriptor path, even on recognized vendors.
    sealed partial class Tablet {
        public readonly string Brand,Model,Series,Kind;
        public readonly string[] Firmware;
        public readonly char Layout;
        public readonly int MaxX,MaxY,Maximum,Length;
        public string Name {get{
            return Brand+" "+(Series.Length==0||Series==Model.Replace("-","")?Model:
                Series.IndexOf(Model,StringComparison.OrdinalIgnoreCase)>=0?Series:Series+" · "+Model);
        }}
        Tablet(string[] f,bool passive){
            Brand=f[0];Model=f[1];Series=f[2];Kind=f[3]=="D"?"数位屏":"数位板";
            Firmware=f[5].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
            Passive=passive;
            if(f[6].Length==0)return;
            var a=f[6].Split(',');
            Require((a.Length==4||a.Length==5)&&a[0].Length==1);
            Layout=a[0][0];MaxX=Positive(a[1]);MaxY=Positive(a[2]);Maximum=Positive(a[3]);
            Length=a.Length==5?Positive(a[4]):0;
        }
        static uint Key(int vendor,int product){return ((uint)vendor<<16)|(ushort)product;}
        static bool ContainsModel(string product,string model){
            if(String.IsNullOrEmpty(product)||model.Length<3)return false;
            for(int start=0;start<product.Length;){
                int i=product.IndexOf(model,start,StringComparison.OrdinalIgnoreCase);
                if(i<0)break;
                int end=i+model.Length;
                if((i==0||!Char.IsLetterOrDigit(product[i-1]))&&
                   (end==product.Length||!Char.IsLetterOrDigit(product[end])))return true;
                start=end;
            }
            return false;
        }
        public static Tablet Find(int vendor,int product,string name=null,string firmware=null){
            List<Tablet> matches;
            if(!index.TryGetValue(Key(vendor,product),out matches))return null;
            if(matches.Count==1&&!(vendor==0x256c&&(product==0x8251||product==0x64||product>=0x6c&&product<=0x6f)))return matches[0];
            Tablet result=null;
            int best=0;
            bool tied=false;
            foreach(var t in matches){
                int score=0;
                if(!String.IsNullOrEmpty(firmware)){
                    foreach(string tag in t.Firmware){
                        if(firmware.Equals(tag,StringComparison.OrdinalIgnoreCase)||
                           firmware.StartsWith(tag+"_",StringComparison.OrdinalIgnoreCase)){
                            score=1000;break;
                        }
                    }
                }
                if(ContainsModel(name,t.Model))score+=t.Model.Length;
                if(ContainsModel(name,t.Series))score+=t.Series.Length;
                if(t.Brand=="XPPen"&&t.Model.StartsWith("Star ")&&ContainsModel(name,t.Model.Substring(5)))score+=4;
                if(score>best){result=t;best=score;tied=false;}
                else if(score==best)tied=true;
            }
            return tied?null:result;
        }
        public static Tablet Detect(int vendor,int product,string path){
            var single=Find(vendor,product);
            if(single!=null||!index.ContainsKey(Key(vendor,product)))return single;
            return Find(vendor,product,SharedPen.Product(path),vendor==0x256c?SharedPen.Firmware(path):null);
        }
        // An input collection has to match both the product and its pen usage.
        // The standard pen layout is always preferred on standard collections.
        public static bool IsVendorPen(int vendor,int product,int page,int usage){
            var t=Find(vendor,product);
            if(t==null)return false;
            if(vendor==0x056a&&(t.Layout=='I'||t.Layout=='C'))
                return (page==0xff00&&usage==10)||(page==0xff0d&&usage==1);
            return vendor==0x28bd&&t.Layout=='X'&&page==0xff0a&&usage==1;
        }
        static int U16(IntPtr b,int pos){return (ushort)Marshal.ReadInt16(b,pos);}
        static int U24(IntPtr b,int pos){return U16(b,pos)+(Marshal.ReadByte(b,pos+2)<<16);}
        // Alternative read-only packet formats. Ignore button/status reports,
        // unknown lengths, implausible coordinates and pressure outside range.
        public bool Decode(IntPtr b,uint n,out double x,out double y,out double pressure,bool coordinatesOnly=false){
            PenReject cause;
            return DecodeChecked(b,n,out x,out y,out pressure,out cause,coordinatesOnly);
        }
        internal bool DecodeChecked(IntPtr b,uint n,out double x,out double y,out double pressure,out PenReject cause,bool coordinatesOnly=false){
            x=y=pressure=0;cause=PenReject.Format;
            if(b==IntPtr.Zero||n<8)return false;
            if(Passive&&Layout!='I')return DecodePassive(b,n,out x,out y,out pressure,coordinatesOnly,out cause);
            int px,py,p,flags;
            if(Layout=='I'){
                if(n!=192&&n!=193)return false;
                int k=n==193?1:0;
                int id=Marshal.ReadByte(b,k);
                if(id==0x1e)k++;
                else if(id!=0x10)return false;
                flags=Marshal.ReadByte(b,k+1);
                px=U24(b,k+2);py=U24(b,k+5);
                p=(flags&0x20)!=0?U16(b,k+8):0;
            }else if(Layout=='C'){
                if(n!=10&&n!=11)return false;
                int k=n==11?1:0;
                if(Marshal.ReadByte(b,k)!=2)return false;
                flags=Marshal.ReadByte(b,k+1);
                if((flags&0x40)!=0)return false;
                px=U16(b,k+2);py=U16(b,k+4);
                p=(flags&0x80)!=0?U16(b,k+6):0;
            }else if(Layout=='X'||Layout=='U'){
                bool xp=Layout=='X';
                if(n!=(xp?Length:12)||Marshal.ReadByte(b)!=(xp?2:8))return false;
                flags=Marshal.ReadByte(b,1);
                if((flags&0x80)==0||(flags&(xp?0x50:0x40))!=0)return false;
                px=U16(b,2);py=U16(b,4);p=U16(b,6);
                if(xp&&n==12){px+=Marshal.ReadByte(b,10)<<16;py+=Marshal.ReadByte(b,11)<<16;}
                if(!xp&&MaxX>65535)px+=(Marshal.ReadByte(b,8)&1)<<16;
            }else return false;
            if(coordinatesOnly)p=0;
            if(px>MaxX||py>MaxY){cause=PenReject.Coordinate;return false;}
            if(p>Maximum){cause=PenReject.Pressure;return false;}
            x=(double)px/MaxX;y=(double)py/MaxY;pressure=(double)p/Maximum;
            return true;
        }
#if !GROUP_BUILD
        internal static void Check(){
            CheckPassive();
            var brands=new HashSet<string>();
            var recognized=new HashSet<Tablet>();
            foreach(var pair in index){
                foreach(var t in pair.Value){
                    int v=(int)(pair.Key>>16),p=(ushort)pair.Key;
                    if(Find(v,p,t.Name)==t)recognized.Add(t);
                    foreach(string tag in t.Firmware)if(Find(v,p,null,tag+"_123456")==t)recognized.Add(t);
                }
            }
            int screens=0,formats=0;
            foreach(var t in entries){
                if(!recognized.Contains(t))throw new Exception("Unreachable profile: "+t.Name);
                brands.Add(t.Brand);
                if(t.Kind=="数位屏")screens++;
                if(t.Layout==0)continue;
                formats++;
                if(t.MaxX<=0||t.MaxY<=0||t.Maximum<=0)throw new Exception(t.Model);
                CheckPackets(t);
            }
            Console.WriteLine("Tablet library: {0} entries, {1} displays, {2} brands, {3} packet profiles",entries.Count,screens,brands.Count,formats);
            if(entries.Count<300||Find(0x056a,0x0378).Model!="CTL-6100WL"||
                Find(0x056a,0x03f7)!=Find(0x056a,0x03f8)||Find(0x056a,0x03f7).Model!="PTK-670"||
                Find(0x056a,0x0390).Kind!="数位屏"||Find(0x28bd,0x080a).Model!="Artist 12"||
                Find(0x256c,0x006d,"Tablet Monitor")!=null||Find(0x256c,0x006d,"Tablet_H640PX")!=null||
                Find(0x256c,0x006d,"Tablet_H640P Pen").Model!="H640P"||
                Find(0x256c,0x006d,null,"OEM02_T18e_123456").Model!="S620"||
                Find(0x256c,0x006d,null,"HUION_M19f_123456").Model!="GS1331"||
                Find(0x28bd,0x0075)!=null||Find(0x28bd,0x0075,"Star G430S").Model!="Star G430S"||
                Find(0x1234,0x0378)!=null||IsVendorPen(0x056a,0x0378,13,4)||
                !IsVendorPen(0x056a,0x0378,0xff00,10)||!IsVendorPen(0x28bd,0x080a,0xff0a,1))
                throw new Exception("Tablet recognition or ambiguous model match");
        }
        static void CheckPackets(Tablet t){
            int[] lengths=t.Layout=='I'?new[]{192,193}:t.Layout=='C'?new[]{10,11}:new[]{t.Layout=='U'?12:t.Length};
            foreach(int length in lengths){
                var data=new byte[length];
                int k=length==193||length==11?1:0;
                bool wide=t.Layout=='I';
                data[k]=(byte)(wide?16:t.Layout=='U'?8:2);
                data[k+1]=(byte)(wide?0x20:0x80);
                int xx=t.MaxX/2,yy=t.MaxY/2;
                if(wide){Buffer.BlockCopy(BitConverter.GetBytes(xx),0,data,k+2,3);Buffer.BlockCopy(BitConverter.GetBytes(yy),0,data,k+5,3);}
                else{
                    Buffer.BlockCopy(BitConverter.GetBytes(xx),0,data,k+2,2);Buffer.BlockCopy(BitConverter.GetBytes(yy),0,data,k+4,2);
                    if(t.Layout=='X'&&length==12)data[10]=(byte)(xx>>16);
                    if(t.Layout=='U')data[8]=(byte)(xx>>16);
                }
                var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                try{
                    var ptr=pin.AddrOfPinnedObject();
                    double x,y,p;
                    foreach(int v in new[]{0,1,t.Maximum/2,t.Maximum,0,t.Maximum+1}){
                        Buffer.BlockCopy(BitConverter.GetBytes(v),0,data,k+(wide?8:6),2);
                        bool ok=t.Decode(ptr,(uint)length,out x,out y,out p);
                        if(ok!=(v<=t.Maximum)||ok&&(p!=(double)v/t.Maximum||x!=(double)xx/t.MaxX||y!=(double)yy/t.MaxY))
                            throw new Exception("Tablet packet: "+t.Model);
                    }
                    Buffer.BlockCopy(BitConverter.GetBytes(128),0,data,k+(wide?8:6),2);
                    data[k]=0x11;
                    if(t.Decode(ptr,(uint)length,out x,out y,out p)||t.Decode(ptr,6,out x,out y,out p))
                        throw new Exception("Aux report: "+t.Model);
                }finally{pin.Free();}
            }
        }
#endif
    }
}
