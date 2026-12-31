// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.IO;

namespace Penda {
    // Schema 3 is opt-in. Never infer settings from VID/PID or the screen name alone.
    sealed partial class LocalPenProfile {
        internal string Binding;
        internal int Horizontal,Vertical;
        internal bool Learned {get{return Binding!=null;}}
        internal const string M20="GM001_M20A";
        internal static string PenFamily(int vid,int pid,int page,int usage,int length,string firmware){
            if(vid!=0x256c||(pid!=0x64&&pid!=0x6d&&pid!=0x6e&&pid!=0x6f)||
                page!=0xff00||usage!=1||length!=12||String.IsNullOrEmpty(firmware))return null;
            var match=Regex.Match(firmware.ToUpperInvariant(),@"\A((?:GM001|HUION)_[MT][0-9A-Z]{3})(?:_\d{6})?\z");
            if(!match.Success)return null;
            string family=match.Groups[1].Value;
            // Existing passive decoders always take priority.
            if(Tablet.MatchPassive(vid,pid,length,family)!=null)return null;
            var known=Tablet.Find(vid,pid,null,family);
            return known!=null&&known.Layout==0&&Array.Exists(known.Firmware,
                s=>String.Equals(s,family,StringComparison.OrdinalIgnoreCase))?family:null;
        }
        internal static string DescriptorKey(IntPtr descriptor,int size){
            if(size<=0||size>1048576||descriptor==IntPtr.Zero)return null;
            byte[] data=new byte[size];Marshal.Copy(descriptor,data,0,size);
            using(var hash=System.Security.Cryptography.SHA256.Create())
                return "HID-"+BitConverter.ToString(hash.ComputeHash(data),0,16).Replace("-","");
        }
        internal static bool Scope(int vid,int pid,int page,int usage,int bytes,string binding){
            if(String.IsNullOrEmpty(binding)||vid<=0||pid<=0||bytes<8||bytes>32)return false;
            if(page==13&&usage==2)return Regex.IsMatch(binding,@"\AHID-[0-9A-F]{32}\z");
            return PenFamily(vid,pid,page,usage,bytes,binding)==binding;
        }
        internal bool Bound(int vid,int pid,int page,int usage,int bytes,string binding){
            return Learned&&Matches(vid,pid,page,usage)&&Length==bytes&&Binding==binding;
        }
        internal static LocalPenProfile LearnedProfile(int vid,int pid,int page,int usage,int bytes,int report,
            string binding,int x,int y,int pressure,int maximum){
            return Parse(new JavaScriptSerializer().Serialize(new{schema=3,vid=vid.ToString("X4"),pid=pid.ToString("X4"),
                page,collection=usage,length=bytes,report,binding,x,y,pressure,maximum}));
        }
        static LocalPenProfile ParseLearned(object raw,string json){
            var d=Object(raw,"schema","vid","pid","page","collection","length","report","binding","x","y","pressure","maximum");
            var p=new LocalPenProfile{Json=json,Vid=Hex(d["vid"]),Pid=Hex(d["pid"]),Page=Number(d["page"],65535),
                Collection=Number(d["collection"],65535),Report=Number(d["report"],255),Length=Number(d["length"],32),
                Horizontal=Number(d["x"],30),Vertical=Number(d["y"],30),Offset=Number(d["pressure"],30),
                Maximum=Number(d["maximum"],16383),Binding=d["binding"] as string};
            int x=p.Horizontal,y=p.Vertical,z=p.Offset;
            int first=p.Page==13?1:2;
            if(!Scope(p.Vid,p.Pid,p.Page,p.Collection,p.Length,p.Binding)||
               (p.Maximum!=8191&&p.Maximum!=16383)||Math.Min(x,Math.Min(y,z))<first||
               Math.Max(x,Math.Max(y,z))+1>=p.Length||Math.Abs(x-y)<2||Math.Abs(y-z)<2||Math.Abs(x-z)<2||
               (p.Page!=13&&p.Report!=8)||(p.Binding==M20&&(x!=2||y!=4||z!=6)))
                throw new InvalidDataException("试笔配置与笔接口或报告布局不匹配。");
            return p;
        }
        internal static bool PenPacket(string binding,int id,int bytes,IntPtr b,uint n){
            if(b==IntPtr.Zero||n!=bytes||n<8||Marshal.ReadByte(b)!=id)return false;
            if(binding.StartsWith("HID-",StringComparison.Ordinal))return true;
            if(n!=12||id!=8||(Marshal.ReadByte(b,1)&0xc0)!=0x80)return false;
            return binding!=M20||(Marshal.ReadByte(b,8)<=1&&Marshal.ReadByte(b,9)==0&&
                Word(b,2,true)<=68840&&Word(b,4,true)<=38720);
        }
        internal static int Word(IntPtr b,int i,bool wide){
            int value=(ushort)Marshal.ReadInt16(b,i);
            if(wide&&(i==2||i==4))value|=(Marshal.ReadByte(b,i==2?8:9)&1)<<16;
            return value;
        }
        internal bool DecodeLearned(IntPtr b,uint n,out double x,out double y,out double pressure){
            x=y=pressure=0;
            if(!Learned||!PenPacket(Binding,Report,Length,b,n))return false;
            bool wide=Binding==M20;
            int v=Word(b,Offset,false);
            if(v>16383)return false;
            x=Word(b,Horizontal,wide)/(wide?68840.0:65535.0);
            y=Word(b,Vertical,wide)/(wide?38720.0:65535.0);
            // The observed peak is a lower bound. Never drop a later, firmer stroke.
            pressure=Math.Min(1.0,(double)v/Maximum);
            return true;
        }
    }

    sealed partial class PenInput {
        // Each instance belongs to one collection, report ID and length.
        // Only extrema, totals and counts survive a sample.
        internal sealed class WordTrial {
            readonly int[,] low,high,hits;
            readonly long[,] sum;
            readonly int length,id;
            readonly string binding;
            internal readonly int[] Count=new int[5];
            internal WordTrial(string key,int bytes,int report){
                length=bytes;binding=key;id=report;
                low=new int[5,bytes];high=new int[5,bytes];hits=new int[5,bytes];sum=new long[5,bytes];
            }
            internal void Reset(int phase){
                Count[phase]=0;
                for(int j=0;j<length;j++){low[phase,j]=high[phase,j]=hits[phase,j]=0;sum[phase,j]=0;}
            }
            internal bool Add(IntPtr b,uint bytes,int phase){
                if(phase<0||phase>4||Count[phase]>=50000||!LocalPenProfile.PenPacket(binding,id,length,b,bytes))return false;
                for(int j=1;j<length-1;j++){
                    int v=LocalPenProfile.Word(b,j,binding==LocalPenProfile.M20);
                    if(Count[phase]==0||low[phase,j]>v)low[phase,j]=v;
                    high[phase,j]=Math.Max(high[phase,j],v);
                    if(v>0)hits[phase,j]++;
                    sum[phase,j]+=v;
                }
                Count[phase]++;return true;
            }
            int Span(int stage,int j){return high[stage,j]-low[stage,j];}
            internal bool Varies {
                get{
                    if(Count[0]<12)return false;
                    if(binding==LocalPenProfile.M20)return Span(0,2)>8||Span(0,4)>8;
                    for(int j=1;j<length-1;j++)if(Span(0,j)>8)return true;
                    return false;
                }
            }
            bool Direction(int stage,int j){
                int span=Span(stage,j);
                return span>=512&&span>3*Span(1-stage,j)&&span>2*Math.Max(Span(2,j),Span(3,j));
            }
            bool Force(int j){
                if(high[0,j]!=0||high[1,j]!=0||high[4,j]!=0||hits[2,j]<6||hits[3,j]<6||
                    high[3,j]<256||high[3,j]>16383||high[2,j]>=high[3,j]||Span(3,j)<16)return false;
                return sum[3,j]/(double)hits[3,j]>sum[2,j]/(double)hits[2,j]*1.15+80;
            }
            internal LocalPenProfile Result(int vid,int pid,int page,int usage,out string why,out int retry){
                retry=Array.FindIndex(Count,c=>c<12);
                why="同一份笔报告需要在每一步都收到至少 12 个样本。";
                if(retry>=0)return null;
                retry=0;
                bool tp=binding==LocalPenProfile.M20;
                int x=0,y=0,z=0,matches=0,first=page==13?1:2;
                bool hasX=false,hasY=false;
                for(int i=first;i<length-1;i++){
                    if((tp&&i!=2)||!Direction(0,i))continue;
                    hasX=true;
                    for(int j=first;j<length-1;j++){
                        if((tp&&j!=4)||Math.Abs(i-j)<2||!Direction(1,j))continue;
                        hasY=true;
                        for(int k=first;k<length-1;k++){
                            if((tp&&k!=6)||Math.Abs(k-i)<2||Math.Abs(k-j)<2||!Force(k))continue;
                            matches++;x=i;y=j;z=k;
                        }
                    }
                }
                if(!hasX){why="没有找到稳定的横坐标。请沿水平方向悬停往返。";return null;}
                if(!hasY){retry=1;why="没有找到独立的纵坐标。请沿竖直方向悬停往返。";return null;}
                retry=2;
                if(matches==0){
                    if(tp&&high[4,6]>0){retry=4;why="抬笔后候选笔压仍不为零。";return null;}
                    why="轻压和正常按压没有形成可确认的差异。请保持接触，轻微改变力度。";return null;
                }
                if(matches!=1){why="有多组字段同时符合，未生成配置。请保持握笔角度，重测轻压和正常按压。";return null;}
                int maximum=high[3,z]>8191?16383:8191;
                why="";return LocalPenProfile.LearnedProfile(vid,pid,page,usage,length,id,binding,x,y,z,maximum);
            }
        }
    }
}
