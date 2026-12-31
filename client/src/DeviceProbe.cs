// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Penda {
    sealed partial class PenInput {
        // Current input session only. No enumeration, model labels or device identifiers.
        internal string SessionSignal(){
            bool received=false;
            foreach(var p in pens.Values){
                if(p.Pressed)return "测到笔压";
                received|=p.Received;
            }
            return pens.Count==0?"未检测到笔接口":received?"未测到笔压":"未收到笔数据";
        }
        // Deliberately skip device paths, product strings, serials and report payloads.
        internal static string DescribeInterface(int vid,int pid,int page,int usage){
            var format=Classify(vid,pid,page,usage);
            if(!(page==13&&(usage==1||usage==2||usage==0x20))&&format==Format.Ignore)return null;
            return String.Format("{0:X4}:{1:X4} · Usage {2:X4}/{3:X4} · {4} · {5}",vid,pid,page,usage,
                Tablet.Q8W!=null&&vid==0x28bd&&pid==0x946&&page==13&&usage==2?"Q8W 候选 · 核对标准笔报告 7":vid==0x256c&&pid==0x8251?"按坐标量程区分型号":Tablet.Find(vid,pid)!=null?"库内型号":Tablet.HasPassive(vid,pid)?"待核对固件和报告":"型号未匹配",format==Format.Ignore?"未适配":format.ToString());
        }
        internal static string AxisText(string name,Axis axis){
            return String.Format("{0} ID={1} Link={2} {3}bit [{4},{5}]",name,axis.Report,axis.Link,axis.Bits,axis.Min,axis.Max);
        }
        static string Fields(IntPtr handle){
            const string missing=" · 无法读取 HID 字段";
            uint size=0;
            if(Info(handle,0x20000005,IntPtr.Zero,ref size)!=0||size==0||size>1048576)return missing;
            using(var probe=new Pen{Data=Marshal.AllocHGlobal((int)size)}){
                if(Info(handle,0x20000005,probe.Data,ref size)==uint.MaxValue)return missing;
                var caps=Marshal.AllocHGlobal(128);
                try{
                    if(HidP_GetCaps(probe.Data,caps)!=Success)return missing;
                    var text=new StringBuilder(" · 输入报告上限 "+(ushort)Marshal.ReadInt16(caps,4)+" 字节");
                    var xs=probe.Find(1,48);var ys=probe.Find(1,49);var force=probe.Find(13,48);
                    foreach(var axis in xs)text.AppendLine().Append(AxisText("X",axis));
                    foreach(var axis in ys)text.AppendLine().Append(AxisText("Y",axis));
                    foreach(var axis in force)text.AppendLine().Append(AxisText("压力",axis));
                    if(xs.Count==0||ys.Count==0||force.Count==0)text.Append(" · 标准字段不完整");
                    return text.ToString();
                }finally{Marshal.FreeHGlobal(caps);}
            }
        }
        internal static string InterfaceSummary(){
            const string none="未发现可核对的数位笔接口。";
            uint count=0,size=(uint)Marshal.SizeOf(typeof(Device));
            if(GetRawInputDeviceList(null,ref count,size)!=0||count==0||count>8192)return none;
            var list=new Device[count];
            uint n=GetRawInputDeviceList(list,ref count,size);
            if(n>list.Length)return none;
            var result=new StringBuilder("数位笔接口摘要");
            int included=0;
            var info=Marshal.AllocHGlobal(32);
            try{
                for(int i=0;i<n;i++){
                    if(list[i].Type!=2)continue;
                    uint length=32;Marshal.WriteInt32(info,32);
                    if(Info(list[i].Handle,0x2000000b,info,ref length)!=32)continue;
                    string line=DescribeInterface(Marshal.ReadInt32(info,8)&65535,Marshal.ReadInt32(info,12)&65535,
                        (ushort)Marshal.ReadInt16(info,20),(ushort)Marshal.ReadInt16(info,22));
                    if(line==null)continue;
                    if(++included>24){result.AppendLine().Append("其余接口已省略");break;}
                    string item=line+Fields(list[i].Handle);
                    if(result.Length+item.Length>7500){result.AppendLine().Append("其余字段已省略");break;}
                    result.AppendLine().Append(item);
                }
            }finally{Marshal.FreeHGlobal(info);}
            return included==0?none:result.ToString();
        }
    }
}
