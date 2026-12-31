// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Penda {
    sealed partial class Tablet {
        internal bool Passive {get;private set;}
        internal static bool HasPassive(int vendor,int product){return passive.ContainsKey(Key(vendor,product));}
        internal static bool Candidate(int vendor,int product,int page,int usage){
            if(!passive.ContainsKey(Key(vendor,product)))return false;
            if(vendor==0x056a||vendor==0x0531)return page==0xff00&&usage==10;
            if(vendor==0x28bd)return page==0xff0a&&usage==1;
            if(vendor==0x2feb&&page==0xff0a)return usage==1&&(product>=1&&product<=4||product==6);
            return (vendor==0x256c||vendor==0x2feb)&&page==0xff00&&usage==1;
        }
        internal bool AcceptsCollection(int vendor,int product,int page,int usage){
            if(!Candidate(vendor,product,page,usage))return false;
            if(vendor==0x2feb)return Layout=='L'?page==0xff0a||page==0xff00&&(product==2||product==4||product==6):page==0xff00;
            return true;
        }
        internal static bool IsQ8W(int vendor,int product,int page,int usage,int bytes,int report){
            // Report 7 is the standard pen collection. Use the descriptor's own ranges.
            return Q8W!=null&&vendor==0x28bd&&product==0x946&&page==13&&usage==2&&bytes==10&&report==7;
        }
        internal bool Fits(int size){return size==Length||((Layout=='W'||Layout=='I')&&size==193);}
        internal static Tablet MatchPassive(int vendor,int product,int size,string firmware){
            List<Tablet> group;
            if(!passive.TryGetValue(Key(vendor,product),out group))return null;
            Tablet match=null;
            foreach(var t in group){
                if(!t.Fits(size))continue;
                if(t.Firmware.Length!=0){
                    string tag=t.Firmware[0];
                    if(String.IsNullOrEmpty(firmware)){
                        // Only unshared IDs may fall back to exact product + report length.
                        if(group.Count!=1||product==0x64||product>=0x6d&&product<=0x6f)continue;
                    }else if(!firmware.Equals(tag,StringComparison.OrdinalIgnoreCase)&&!firmware.StartsWith(tag+"_",StringComparison.OrdinalIgnoreCase))continue;
                }
                if(match!=null)return null;
                match=t;
            }
            return match;
        }
        // GS1563 has two incompatible 14-byte formats, both report 08.
        internal static Tablet ForCollection(Tablet packet,int vendor,int product,int page,int usage){
            if(packet==null||vendor!=0x256c||product!=0x2009)return packet;
            if(page==13)return usage==2?kamvasPen:null;
            return packet;
        }
        internal static Tablet Frego(int x,int y,int pressure){
            if(pressure!=16383)return null;
            if(x==50800&&y==31750)return MatchPassive(0x256c,0x2012,12,null);
            if(x==32000&&y==20000)return MatchPassive(0x256c,0x2011,12,null);
            return null;
        }
        internal static Tablet Resolve(int vendor,int product,string path,int length,out Tablet packet,out string firmware){
            packet=null;firmware=null;
            if(vendor==0x256c&&product==0x8251)return null;
            if(!passive.ContainsKey(Key(vendor,product)))return Detect(vendor,product,path);
            firmware=vendor==0x256c?SharedPen.Firmware(path):null;
            packet=MatchPassive(vendor,product,length,firmware);
            if(packet!=null)return packet;
            var single=Find(vendor,product);
            if(single!=null)return single;
            return Find(vendor,product,SharedPen.Product(path),firmware);
        }
        // No mode negotiation. Reject unknown layouts, status reports and out-of-range data.
        bool DecodePassive(IntPtr b,uint n,out double x,out double y,out double pressure,bool coordinatesOnly,out PenReject cause){
            x=y=pressure=0;cause=PenReject.Format;
            if(!PassiveLength()||!Fits((int)n))return false;
            int id=Marshal.ReadByte(b),flags=Marshal.ReadByte(b,1),px,py,p;
            if(Layout=='K'){
                if(id!=8||(flags&0xc0)!=0x80)return false;
                px=U16(b,2)|((Marshal.ReadByte(b,4)&1)<<16);
                py=U16(b,5);p=U16(b,7);
            }else if(Layout=='L'){
                // Legacy nine-byte VEIKK pen collection. Never accept the 03 button report.
                if(id!=9||flags!=0x41||(Marshal.ReadByte(b,2)&0xf0)!=0xa0)return false;
                px=U16(b,3);py=U16(b,5);p=U16(b,7);
            }else if(Layout=='W'){
                int k=n==193?1:0;
                int code=Marshal.ReadByte(b,k);
                if(code==0x1e){
                    px=U24(b,k+3);py=U24(b,k+6);p=U16(b,k+9);
                }else if(code==0x1f&&Marshal.ReadByte(b,k+1)==1){
                    px=U16(b,k+3);py=U16(b,k+5);p=U16(b,k+7);
                }else return false;
            }else if(Layout=='V'||Layout=='T'){
                int mode=Marshal.ReadByte(b,2);
                if(flags!=0x41||mode==0xc0||(Layout=='V'&&(mode&32)==0))return false;
                px=U24(b,3);py=U24(b,6);p=U16(b,9);
            }else{
                bool xp=Layout=='X'||Layout=='Z'||Layout=='P'||Layout=='E';
                if(id!=(xp?2:8)||(flags&0xC0)!=0x80)return false;
                if((xp&&(flags&16)!=0)||((Layout=='Z'||Layout=='E')&&(flags&0xf0)!=0xa0))return false;
                px=U16(b,2);py=U16(b,4);p=U16(b,6);
                if(Layout=='P')p&=8191;
                if(xp&&n>=12){
                    px|=Marshal.ReadByte(b,10)<<16;py|=Marshal.ReadByte(b,11)<<16;
                    if(Layout=='Z')p=(p&8191)|((Marshal.ReadByte(b,13)&1)<<13);
                }else if(Layout=='G'){
                    px|=(Marshal.ReadByte(b,8)&1)<<16;py|=(Marshal.ReadByte(b,9)&1)<<16;
                }
            }
            if(px>MaxX||py>MaxY){cause=PenReject.Coordinate;return false;}
            x=(double)px/MaxX;y=(double)py/MaxY;
            if(!coordinatesOnly&&p>Maximum){cause=PenReject.Pressure;return false;}
            pressure=coordinatesOnly?0:(double)p/Maximum;
            return true;
        }
#if !GROUP_BUILD
        static void CheckPassive(){
            var models=new HashSet<string>();
            int variants=0;
            foreach(var row in passive)foreach(var t in row.Value){
                models.Add(t.Brand+" "+t.Model);variants++;
                int v=(int)(row.Key>>16),pid=(ushort)row.Key;
                string tag=t.Firmware.Length>0?t.Firmware[0]+"_123456":null;
                if(MatchPassive(v,pid,t.Length,tag)!=t||Candidate(v,pid,13,4)||MatchPassive(v,pid,5,tag)!=null)
                    throw new Exception("Unsafe profile match "+t.Name);
                foreach(int bytes in (t.Layout=='W'||t.Layout=='I')?new[]{192,193}:new[]{t.Length}){
                    byte[] b=new byte[bytes];
                    int k=bytes==193?1:0,off=6;
                    int px=t.MaxX,py=t.MaxY;
                    if(t.Layout=='I'){
                        b[k]=16;b[k+1]=32;off=k+8;
                        Buffer.BlockCopy(BitConverter.GetBytes(px),0,b,k+2,3);
                        Buffer.BlockCopy(BitConverter.GetBytes(py),0,b,k+5,3);
                    }else if(t.Layout=='L'){
                        b[0]=9;b[1]=65;b[2]=160;off=7;
                        Buffer.BlockCopy(BitConverter.GetBytes(px),0,b,3,2);
                        Buffer.BlockCopy(BitConverter.GetBytes(py),0,b,5,2);
                    }else if(t.Layout=='W'||t.Layout=='V'||t.Layout=='T'){
                        b[k]=(byte)(t.Layout=='W'?30:9);b[k+1]=65;b[k+2]=32;off=k+9;
                        Buffer.BlockCopy(BitConverter.GetBytes(px),0,b,k+3,3);
                        Buffer.BlockCopy(BitConverter.GetBytes(py),0,b,k+6,3);
                    }else{
                        b[0]=(byte)("XZPE".IndexOf(t.Layout)>=0?2:8);b[1]=(byte)(t.Layout=='Z'||t.Layout=='E'?160:128);
                        Buffer.BlockCopy(BitConverter.GetBytes(px),0,b,2,2);
                        Buffer.BlockCopy(BitConverter.GetBytes(py),0,b,4,2);
                        if(b.Length>=12){int high=b[0]==2?10:8;b[high]=(byte)(px>>16);b[high+1]=(byte)(py>>16);}
                    }
                    var pin=GCHandle.Alloc(b,GCHandleType.Pinned);
                    try{
                        var mem=pin.AddrOfPinnedObject();double x,y,p;
                        foreach(int value in new[]{0,1,t.Maximum/2,t.Maximum,0}){
                            Buffer.BlockCopy(BitConverter.GetBytes(value),0,b,off,2);
                            if(t.Layout=='P')b[7]|=0xe0;
                            if(t.Layout=='Z'){b[7]&=31;b[13]=(byte)(value>>13);}
                            if(!t.Decode(mem,(uint)bytes,out x,out y,out p)||x!=1||y!=1||p!=value/(double)t.Maximum)
                                throw new Exception("Passive packet "+t.Name);
                        }
                        b[k]=17;b[k+1]=0xf0;
                        if(t.Decode(mem,(uint)bytes,out x,out y,out p)||t.Decode(mem,7,out x,out y,out p))throw new Exception("Auxiliary accepted");
                    }finally{pin.Free();}
                }
            }
            var family=MatchPassive(0x256c,0x2009,14,"HUION_M22D_123456");
            var offset=ForCollection(family,0x256c,0x2009,13,2);
            if(offset.Layout!='K'||ForCollection(family,0x256c,0x2009,0xff00,1).Layout!='G'||
                ForCollection(family,0x256c,0x2009,13,1)!=null||
                MatchPassive(0x28bd,0x935,10,null).Model!="Deco L"||
                MatchPassive(0x28bd,0x935,12,null).Model!="Deco LW"||
                MatchPassive(0x28bd,0x935,14,null).Maximum!=16383||
                MatchPassive(0x28bd,0x935,13,null)!=null)throw new Exception("Interface-specific formats");
            var example=new byte[]{8,128,32,17,1,172,13,255,63,0,0,0,0,0};
            var pinned=GCHandle.Alloc(example,GCHandleType.Pinned);
            try{
                double a,b,c;var data=pinned.AddrOfPinnedObject();
                if(!offset.Decode(data,14,out a,out b,out c)||a!=69920.0/offset.MaxX||b!=3500.0/offset.MaxY||c!=1||
                   offset.Decode(data,13,out a,out b,out c))throw new Exception("Kamvas standard offset");
                example[1]=0xf1;
                if(offset.Decode(data,14,out a,out b,out c))throw new Exception("Kamvas wheel");
            }finally{pinned.Free();}
            var legacy=MatchPassive(0x2feb,3,9,null);
            if(!legacy.AcceptsCollection(0x2feb,3,0xff0a,1)||legacy.AcceptsCollection(0x2feb,3,0xff00,1)||
               MatchPassive(0x2feb,3,13,null).AcceptsCollection(0x2feb,3,0xff0a,1)||MatchPassive(0x2feb,3,8,null)!=null||
               !IsQ8W(0x28bd,0x946,13,2,10,7)||IsQ8W(0x28bd,0x946,13,2,10,2)||IsQ8W(0x28bd,0x946,0xff0a,1,12,2)||
               MatchPassive(0x531,0x10a,192,null).MaxX!=48000||MatchPassive(0x531,0x109,192,null).MaxX!=34000||
               MatchPassive(0x256c,0x6c,14,null)!=null||MatchPassive(0x256c,0x6c,14,"HUION_M23B_120010").Model!="GT2402"||
               MatchPassive(0x256c,0x6f,12,"HUION_T264_120010").Maximum!=16383||
               MatchPassive(0x256c,0x2004,12,"GM001_T240_120010").Model!="1060Pro"||
               MatchPassive(0x256c,0x60,12,"HUION_T22B_120010").Model!="Q630M")throw new Exception("Interface/firmware guards");
            if(Find(0x256c,0x8251)!=null||Frego(50800,31750,16383).Model!="L610"||Frego(32000,20000,16383).Model!="L310"||Frego(32767,32767,16383)!=null)throw new Exception("Frego shared interface");
            if(Find(0x256c,0x6c)!=null||MatchPassive(0x256c,100,12,null)!=null||MatchPassive(0x256c,100,12,"GM001_T221_120010").Maximum!=16383||
               MatchPassive(0x256c,100,12,"GM001_T208_120010").Maximum!=8191||MatchPassive(0x256c,0x2012,12,null).Model!="L610"||
               MatchPassive(0x256c,0x2011,12,null).Model!="L310")throw new Exception("Firmware ambiguity");
            Console.WriteLine("PASS: passive profiles for {0} models, {1} device/firmware/length rules",models.Count,variants);
        }
#endif
    }
}
