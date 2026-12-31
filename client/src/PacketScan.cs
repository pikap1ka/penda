// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.IO;

namespace Penda {
    sealed partial class LocalPenProfile {
        internal int Page,Length,Offset,Maximum;
        internal bool Packet {get{return Length!=0;}}
        internal static LocalPenProfile PacketProfile(int vid,int pid,int page,int usage,int id,int length,int offset,int max){
            return Parse(new JavaScriptSerializer().Serialize(new{schema=2,vid=vid.ToString("X4"),pid=pid.ToString("X4"),
                page,collection=usage,report=id,length,offset,maximum=max}));
        }
        static LocalPenProfile ParsePacket(object raw,string json){
            var d=Object(raw,"schema","vid","pid","page","collection","report","length","offset","maximum");
            var p=new LocalPenProfile{Vid=Hex(d["vid"]),Pid=Hex(d["pid"]),Page=Number(d["page"],65535),
                Collection=Number(d["collection"],65535),Report=Number(d["report"],255),Length=Number(d["length"],256),
                Offset=Number(d["offset"],255),Maximum=Number(d["maximum"],65535),Json=json};
            if(!p.ValidPacket(Tablet.Find(p.Vid,p.Pid)))throw new InvalidDataException("专用笔报告与设备不匹配。");
            return p;
        }
        internal bool ValidPacket(Tablet model){
            if(Offset<1||Offset+1>=Length||Maximum<255)return false;
            var kind=PenInput.Classify(Vid,Pid,Page,Collection);
            if(kind==PenInput.Format.ProUsb)return Length==193&&Report==0xdc&&Maximum==8191;
            if(kind==PenInput.Format.ProBluetooth)return Length==71&&Report==0x1a&&Maximum==8191;
            if(kind!=PenInput.Format.Profile||model==null||Maximum!=model.Maximum)return false;
            if(model.Layout=='X')return Report==2&&Length==model.Length;
            if(model.Layout=='C')return Length==11||Length==10&&Report==2;
            return model.Layout=='I'&&(Length==193||Length==192&&(Report==16||Report==30));
        }
        internal bool ReadPressure(IntPtr b,uint n,out double p){
            p=0;
            if(b==IntPtr.Zero||n!=Length||Marshal.ReadByte(b)!=Report||Offset<1||Offset+1>=n)return false;
            int v=(ushort)Marshal.ReadInt16(b,Offset);
            if(v>Maximum)return false;
            p=(double)v/Maximum;return true;
        }
    }

    sealed partial class PenInput {
        // Retain only aggregate statistics for each candidate word, never packet payloads.
        internal sealed class PacketStats {
            internal readonly int[] Counts=new int[5];
            readonly int length,id,max;
            readonly int[,] hits,peak;
            readonly long[,] sum;
            internal PacketStats(int bytes,int report,int maximum){
                length=bytes;id=report;max=maximum;
                hits=new int[5,bytes];peak=new int[5,bytes];sum=new long[5,bytes];
            }
            internal void Reset(int stage){
                Counts[stage]=0;
                for(int j=1;j<length-1;j++){hits[stage,j]=peak[stage,j]=0;sum[stage,j]=0;}
            }
            internal void Add(IntPtr data,uint n,int stage){
                if(stage<0||stage>=5||n!=length||Marshal.ReadByte(data)!=id||Counts[stage]>=50000)return;
                Counts[stage]++;
                for(int j=1;j<length-1;j++){
                    int v=(ushort)Marshal.ReadInt16(data,j);
                    if(v==0)continue;
                    hits[stage,j]++;sum[stage,j]+=v;
                    if(v>peak[stage,j])peak[stage,j]=v;
                }
            }
            internal int RetryStage(){
                int missing=Array.FindIndex(Counts,n=>n<12);
                if(missing>=0)return missing;
                // A single hover phase may have been contaminated by contact.
                for(int j=1;j<length-1;j++){
                    if(hits[2,j]<6||hits[3,j]<6||peak[2,j]>max||peak[3,j]>max||
                       peak[3,j]<256||peak[3,j]<=peak[2,j])continue;
                    if((double)sum[3,j]/hits[3,j]<=(double)sum[2,j]/hits[2,j]*1.15+max*.01)continue;
                    if(hits[0,j]>0&&hits[1,j]==0&&hits[4,j]==0)return 0;
                    if(hits[1,j]>0&&hits[0,j]==0&&hits[4,j]==0)return 1;
                    if(hits[4,j]>0&&hits[0,j]==0&&hits[1,j]==0)return 4;
                }
                return 2;
            }
            internal int Candidate(){
                if(Array.Exists(Counts,n=>n<12))return -1;
                int found=0;
                for(int j=1;j<length-1;j++){
                    if(hits[0,j]!=0||hits[1,j]!=0||hits[4,j]!=0||
                       hits[2,j]<6||hits[3,j]<6||peak[2,j]>max||peak[3,j]>max||
                       peak[3,j]<256||peak[3,j]<=peak[2,j])continue;
                    double light=(double)sum[2,j]/hits[2,j],firm=(double)sum[3,j]/hits[3,j];
                    if(firm<=light*1.15+max*.01)continue;
                    if(found!=0)return -2;
                    found=j;
                }
                return found;
            }
            internal LocalPenProfile Result(int vid,int pid,int page,int usage){
                int offset=Candidate();
                if(offset<=0)return null;
                try{return LocalPenProfile.PacketProfile(vid,pid,page,usage,id,length,offset,max);}
                catch(InvalidDataException){return null;}
            }
        }
        static bool VendorXY(Pen d,IntPtr b,uint n,out double x,out double y){
            x=y=0;
            if(d.Kind==Format.ProUsb||d.Kind==Format.ProBluetooth){
                bool usb=d.Kind==Format.ProUsb;
                if(n!=(usb?193:71)||Marshal.ReadByte(b)!=(usb?0xdc:0x1a))return false;
                int px=(ushort)Marshal.ReadInt16(b,4),py=(ushort)Marshal.ReadInt16(b,7);
                if(!usb)py=(py<<4)|(Marshal.ReadByte(b,6)>>4);
                if(px>52600||py>29600)return false;
                x=px/52600.0;y=py/29600.0;return true;
            }
            double ignored;
            return d.Kind==Format.Profile&&d.Profile!=null&&d.Profile.Decode(b,n,out x,out y,out ignored,true);
        }
    }
}
