// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Penda {
    sealed partial class PenInput {
        [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type,IntPtr caps,ref ushort count,IntPtr data);
        DeepScan analysis;
        internal sealed class Signal {
            internal Axis Axis;
            readonly int[] count=new int[5],positive=new int[5];
            internal bool Active(int i){return positive[i]>count[i]*.02;}
            internal int Count(int i){return count[i];}
            internal void Reset(int i){count[i]=positive[i]=0;low[i]=high[i]=sum[i]=0;}
            readonly double[] low=new double[5],high=new double[5],sum=new double[5];
            internal void Add(int phase,double value){
                if(count[phase]++==0)low[phase]=high[phase]=value;
                low[phase]=Math.Min(low[phase],value);high[phase]=Math.Max(high[phase],value);
                sum[phase]+=value;if(value>0)positive[phase]++;
            }
            internal bool Ready {get{return Array.TrueForAll(count,n=>n>=6);}}
            internal double Span(int i){return high[i]-low[i];}
            internal bool Direction(int i){
                return Ready&&Span(i)>.04&&Span(i)>2.5*Span(1-i)&&Span(i)>2*Math.Max(Span(2),Span(3));
            }
            internal bool Force(){
                if(!Ready||Axis.Min!=0||positive[4]>count[4]*.02||positive[0]>count[0]*.02||positive[1]>count[1]*.02||
                   positive[2]<6||positive[3]<6)return false;
                double light=sum[2]/positive[2],hard=sum[3]/positive[3];
                return light>.001&&hard>light*1.15+.01;
            }
        }
        internal static LocalPenProfile Infer(int vid,int pid,int collection,List<Signal> signals){
            Signal x=null,y=null,p=null;
            foreach(var s in signals){
                if(s.Direction(0)){if(x!=null)return null;x=s;}
                if(s.Direction(1)){if(y!=null)return null;y=s;}
                if(s.Force()){if(p!=null)return null;p=s;}
            }
            return x==null||y==null||p==null?null:LocalPenProfile.Create(vid,pid,collection,x.Axis,y.Axis,p.Axis);
        }
        internal sealed partial class DeepScan:IDisposable {
            sealed class Probe {
                internal Pen Device;
                internal readonly Dictionary<int,WordTrial> Words=new Dictionary<int,WordTrial>();
                internal int Received,Usable;
                internal readonly Dictionary<int,int> Seen=new Dictionary<int,int>();
                internal bool Learn {get{return Device.Binding!=null&&(Device.Kind==Format.Profile||Fields.Count<3);}}
                internal bool VendorProbe {get{return Learn&&Device.Kind==Format.Profile;}}
                internal bool CanStart {
                    get{
                        if(Usable<12)return false;
                        if(Learn){foreach(var v in Words.Values)if(v.Varies)return true;return false;}
                        if(Device.Kind!=Format.Standard){foreach(var p in Packets.Values)if(p.Counts[0]>=12)return true;return false;}
                        foreach(var f in Fields){
                            if(f.Count(0)<12||f.Span(0)<=.0001)continue;
                            int count=0;
                            foreach(var k in Fields)if(k.Axis.Report==f.Axis.Report&&k.Count(0)>=12)count++;
                            if(count>=3)return true;
                        }
                        return false;
                    }
                }
                internal string Status(){
                    string name=Device.Binding==LocalPenProfile.M20?"GM156HD(TP) 候选":Device.Model+(Device.Kind==Format.Standard?" 标准笔":" 专用笔");
                    return name+" · 收到 "+Received+" · 可读 "+Usable;
                }
                internal readonly Dictionary<int,PacketStats> Packets=new Dictionary<int,PacketStats>();
                long lastShared;
                internal bool RecentShared {get{return lastShared!=0&&System.Diagnostics.Stopwatch.GetTimestamp()-lastShared<System.Diagnostics.Stopwatch.Frequency*.08;}}
                internal List<Signal> Fields=new List<Signal>();
                internal void Read(IntPtr packet,uint length,int phase,bool shared=false){
                    if(length==0||phase<0||phase>4||packet==IntPtr.Zero)return;
                    if(!Learn&&!shared&&RecentShared)return;
                    Received++;
                    if(Learn){
                        int report=Marshal.ReadByte(packet);
                        // Keep the raw and shared streams separate, even for the same ID.
                        int stream=report+(shared?256:0),shape=stream*65536+(int)Math.Min(65535u,length);
                        int previous;
                        if(Seen.TryGetValue(shape,out previous)||Seen.Count<16)Seen[shape]=previous+1;
                        if(!LocalPenProfile.PenPacket(Device.Binding,report,Device.Bytes,packet,length))return;
                        WordTrial trial;
                        if(!Words.TryGetValue(stream,out trial)){
                            if(Words.Count>=8)return;
                            Words.Add(stream,trial=new WordTrial(Device.Binding,Device.Bytes,report));
                        }
                        if(trial.Add(packet,length,phase)){
                            Usable++;
                            if(shared)lastShared=System.Diagnostics.Stopwatch.GetTimestamp();
                        }
                        return;
                    }
                    if(Device.Kind!=Format.Standard){
                        double x,y;
                        if(length>256||!VendorXY(Device,packet,length,out x,out y))return;
                        int report=Marshal.ReadByte(packet),key=(int)length*256+report;
                        PacketStats stats;
                        if(!Packets.TryGetValue(key,out stats)){
                            if(Packets.Count>=8)return;
                            int max=Device.Kind==Format.Profile?Device.Profile.Maximum:8191;
                            Packets.Add(key,stats=new PacketStats((int)length,report,max));
                        }
                        stats.Add(packet,length,phase);Usable++;
                        if(shared)lastShared=System.Diagnostics.Stopwatch.GetTimestamp();
                        return;
                    }
                    byte id=Marshal.ReadByte(packet);int reads=0;
                    foreach(var field in Fields){
                        double value;
                        if(field.Axis.Report==id&&field.Axis.Read(Device.Data,packet,length,out value)){reads++;field.Add(phase,value);if(shared)lastShared=System.Diagnostics.Stopwatch.GetTimestamp();}
                    }
                    if(reads>=3)Usable++;
                }
                internal void Discover(){
                    ushort n=128;
                    var caps=Marshal.AllocHGlobal(n*72);
                    try{
                        if(HidP_GetValueCaps(0,caps,ref n,Device.Data)!=Success||n>128)return;
                        for(int i=0;i<n&&Fields.Count<48;i++){
                            var c=IntPtr.Add(caps,72*i);
                            ushort page=(ushort)Marshal.ReadInt16(c);
                            if((page!=1&&page!=13&&page<0xff00)||Marshal.ReadByte(c,15)==0)continue;
                            int first=(ushort)Marshal.ReadInt16(c,56);
                            int last=Marshal.ReadByte(c,12)==0?first:(ushort)Marshal.ReadInt16(c,58);
                            if(first==0||last-first>47||Marshal.ReadInt16(c,20)!=last-first+1)continue;
                            for(int u=first;u<=last&&Fields.Count<48;u++){
                                if(page==1&&u!=48&&u!=49||page==13&&u!=48)continue;
                                var axes=Device.Find(page,(ushort)u);
                                var matches=axes.FindAll(a=>a.Report==Marshal.ReadByte(c,2)&&a.Link==(ushort)Marshal.ReadInt16(c,6));
                                if(matches.Count!=1)continue;
                                var axis=matches[0];
                                if(axis.Bits>=6&&axis.Bits<=32&&(long)axis.Max-axis.Min>=63)
                                    Fields.Add(new Signal{Axis=axis});
                            }
                        }
                    }finally{Marshal.FreeHGlobal(caps);}
                }
            }
            readonly PenInput owner;
            readonly Dictionary<IntPtr,Probe> probes=new Dictionary<IntPtr,Probe>();
            internal int Phase=-1,FieldCount,VendorCount;
            internal bool NeedsVendor;
            bool previewRegistration;
            // A WinTab or speed-only session might not have a digitizer subscription.
            // Temporarily listen on the same window without reopening the running pen.
            void Subscribe(){
                if(!owner.registered&&owner.source!=null&&!owner.source.IsDisposed&&probes.Count>0){
                    if(Register(owner.source.Handle,0x2100)){
                        previewRegistration=true;
                        owner.source.AddHook(owner.OnRaw);
                    }
                }
                owner.RefreshVendorStream();
            }
            void Unsubscribe(){
                if(!previewRegistration)return;
                previewRegistration=false;
                if(owner.vendorRegistered){Extra(IntPtr.Zero,1,0xff00,1);owner.vendorRegistered=false;}
                Register(IntPtr.Zero,1);
                if(!owner.source.IsDisposed)owner.source.RemoveHook(owner.OnRaw);
            }
            internal bool PreviewRegistration {get{return previewRegistration;}}
            internal bool Ready {get{foreach(var p in probes.Values)if(p.CanStart)return true;return false;}}
            internal string Summary(){
                var lines=new List<string>();
                foreach(var p in probes.Values){
                    if(p.Device.Binding==LocalPenProfile.M20)lines.Insert(0,p.Status());
                    else if(p.Received>0)lines.Add(p.Status());
                }
                if(lines.Count==0)return "还没收到笔数据";
                if(lines.Count>3)lines.RemoveRange(3,lines.Count-3);
                return String.Join("\n",lines.ToArray());
            }
            internal string Report(){
                var lines=new List<string>();
                foreach(var p in probes.Values){
                    if(!p.Learn&&p.Received==0)continue;
                    var d=p.Device;
                    string route=owner.pens.ContainsKey(d.Handle)?"复用当前接口":ReadRoute(d);
                    string line=p.Status()+" · "+route;
                    if(p.VendorProbe)line+=" · 原始输入"+(owner.vendorRegistered?"已注册":"未注册");
                    int total=0;
                    foreach(var item in p.Seen){
                        if(total++>=6)break;
                        int stream=item.Key>>16;
                        line+=String.Format("\n  {0:X4}/{1:X4} {2} 报告 {3:X2} 长度 {4} 收到 {5}",d.Page,d.Collection,
                            stream>=256?"共享":"原始",stream&255,item.Key&65535,item.Value);
                        WordTrial word;
                        if(p.Words.TryGetValue(stream,out word)&&(item.Key&65535)==d.Bytes)
                            line+=" · 样本 "+String.Join("/",word.Count);
                    }
                    if(d.Binding==LocalPenProfile.M20)lines.Insert(0,line);else lines.Add(line);
                }
                if(lines.Count==0)return "本次没有收到笔数据。";
                return String.Join("\n",lines.ToArray());
            }
            internal string Failure(){
                bool any=false;
                foreach(var p in probes.Values){
                    if(p.Device.Binding==LocalPenProfile.M20&&p.Received>0&&p.Usable==0)
                        return "GM156HD(TP) 已收包，但格式与候选规则不符。请查看本机诊断报告。";
                    if(p.Usable>=12)return "已收到数据，但没有足够的可用变化。请在空白画布上连续画圈后重试。";
                    any|=p.Received>0;
                }
                return any?"已有数据，但同一份笔报告中没有足够的可读样本。请保持运笔再试，或检查驱动的笔压测试。":
                    "请确认驱动能显示笔压，选「自动识别」并点「重新检测」后再试。若仍无数据，暂时无法从这个接口学习笔压。";
            }
            internal void FinishPreview(){
                Phase=-1;
                foreach(var p in probes.Values){
                    foreach(var f in p.Fields)f.Reset(0);
                    p.Packets.Clear();p.Words.Clear();
                }
            }
            internal DeepScan(PenInput input){
                owner=input;
                if(input.analysis!=null)throw new InvalidOperationException();
                try{
                    uint n=0,size=(uint)Marshal.SizeOf(typeof(Device));
                    if(GetRawInputDeviceList(null,ref n,size)!=0||n==0||n>8192)return;
                    var devices=new Device[n];
                    uint found=GetRawInputDeviceList(devices,ref n,size);
                    if(found>devices.Length)return;
                    for(int i=0;i<found&&probes.Count<16;i++){
                        if(devices[i].Type!=2)continue;
                        var d=Pen.Open(devices[i].Handle,null,null,false,true);
                        if(d==null)continue;
                        if(d.Key==null||d.Vendor<=0||d.Kind==Format.Profile&&(d.Profile==null||d.Profile.Passive)){d.Dispose();continue;}
                        var probe=new Probe{Device=d};
                        probes.Add(d.Handle,probe);
                        if(d.Kind==Format.Standard){probe.Discover();FieldCount+=probe.Fields.Count;}
                        if(d.Kind!=Format.Standard||probe.Learn)VendorCount++;
                        if(probe.VendorProbe)NeedsVendor=true;
                        // Reuse the existing stream; never open another reader for an active interface.
                        if(!owner.pens.ContainsKey(d.Handle)&&(d.Kind!=Format.Standard||probe.Fields.Count>=3||probe.Learn))
                            d.Reader=SharedPen.Open(d.Path,d.Data,probe.VendorProbe,out d.OpenError);
                    }
                    owner.analysis=this;
                    Subscribe();
                }catch{Dispose();throw;}
            }
            internal bool Watches(IntPtr handle){return probes.ContainsKey(handle);}
            internal void Raw(IntPtr handle,IntPtr packet,uint length,bool shared=false){
                Probe probe;
                if(Phase>=0&&probes.TryGetValue(handle,out probe))probe.Read(packet,length,Phase,shared);
            }
            internal void Poll(){
                foreach(var probe in probes.Values){
                    var d=probe.Device;
                    if(d.Reader!=null&&!d.Reader.Poll((p,n)=>probe.Read(p,n,Phase,true)))d.Close();
                }
            }
            internal void Reset(int stage){
                Phase=-1;
                foreach(var probe in probes.Values){
                    foreach(var f in probe.Fields)f.Reset(stage);
                    foreach(var stats in probe.Packets.Values)stats.Reset(stage);
                    foreach(var word in probe.Words.Values)word.Reset(stage);
                }
            }
            internal int VendorSamples(int stage){
                int best=0;
                foreach(var p in probes.Values)foreach(var word in p.Words.Values)best=Math.Max(best,word.Count[stage]);
                foreach(var probe in probes.Values)foreach(var stats in probe.Packets.Values)best=Math.Max(best,stats.Counts[stage]);
                return best;
            }
            internal int Samples(int stage){
                int best=VendorSamples(stage);
                foreach(var probe in probes.Values)foreach(var f in probe.Fields)best=Math.Max(best,f.Count(stage));
                return best;
            }
            internal string Diagnosis(){int ignored;return Diagnosis(out ignored);}
            internal string Diagnosis(out int retry){
                retry=0;
                int bestSteps=0;string reasonWord=null;
                foreach(var p in probes.Values)if(p.VendorProbe&&p.Received>0&&p.Usable==0&&p.Device.Binding==LocalPenProfile.M20){
                    retry=-1;
                    return "GM156HD(TP) 收到的报告不符合候选规则。请查看本机诊断报告。";
                }
                foreach(var p in probes.Values)foreach(var word in p.Words.Values){
                    var d=p.Device;string why;int step;
                    int completed=Array.FindAll(word.Count,c=>c>=12).Length;
                    if(completed<=bestSteps)continue;
                    if(word.Result(d.Vendor,d.Product,d.Page,d.Collection,out why,out step)!=null){
                        retry=2;return "不同通道得到的字段不一致。请保持同一接口、同一支笔，重测按压。";
                    }
                    bestSteps=completed;reasonWord=why;retry=step;
                }
                if(reasonWord!=null)return reasonWord;
                if(VendorCount>0){
                    int result=-1,most=0;
                    foreach(var probe in probes.Values)foreach(var stats in probe.Packets.Values){
                        int candidate=stats.Candidate();
                        int completed=Array.FindAll(stats.Counts,n=>n>=12).Length;
                        if(completed>most){most=completed;retry=stats.RetryStage();}
                        if(candidate==-2){retry=2;return "多个字段同时变化。保持握笔角度不变，先重测第 3 步，再测第 4 步。";}
                        if(candidate==0)result=0;
                    }
                    if(most==0&&FieldCount<3){retry=-1;return "没有收到足够的专用包。请检查连接和驱动后重新检测。";}
                    if(result==0)return retry==2?"轻重压数据不足以确定笔压。先重测第 3 步，再测第 4 步。":"悬停阶段出现了疑似笔压的读数。";
                    if(most>0)return "这一步的专用包不足 12 个。请保持同一种连接方式，用同一支笔重测。";
                }
                int best=-1;
                string reason="五步没有在同一笔接口收到完整数据。请只用同一支笔，或试快速检测。";
                foreach(var probe in probes.Values){
                    var groups=new Dictionary<byte,List<Signal>>();
                    foreach(var f in probe.Fields){
                        if(!f.Ready)continue;
                        if(!groups.ContainsKey(f.Axis.Report))groups[f.Axis.Report]=new List<Signal>();
                        groups[f.Axis.Report].Add(f);
                    }
                    foreach(var fields in groups.Values){
                        if(fields.Count<3)continue;
                        int x=fields.FindAll(f=>f.Direction(0)).Count,y=fields.FindAll(f=>f.Direction(1)).Count,p=fields.FindAll(f=>f.Force()).Count;
                        int score=(x==1?1:0)+(y==1?1:0)+(p==1?1:0);
                        if(score<=best)continue;
                        best=score;retry=Recommend(fields,x,y);
                        reason=String.Format("同一报告的候选数：横向 {0}、纵向 {1}、笔压 {2}。",x,y,p);
                        if(x==0||y==0)reason+="请重测横移或竖移，拉长距离，尽量走直线，按压时只画小圈。";
                        if(p==0)reason+="请悬停时避免触板，轻压和正常书写时都保持接触并小幅改变力度。";
                        if(x>1||y>1||p>1)reason+="有多个字段同时变化，无法唯一确定。可试快速检测。";
                    }
                }
                return reason;
            }
            internal static int Recommend(List<Signal> fields,int x,int y){
                if(x!=1)return 0;
                if(y!=1)return 1;
                foreach(var f in fields)if(f.Axis.Page==13&&f.Axis.Usage==48){
                    for(int i=0;i<5;i++)if(f.Count(i)<6)return i;
                    foreach(int i in new[]{0,1,4})if(f.Active(i))return i;
                    if(f.Active(2))return 3;
                }
                return 2;
            }
            internal List<LocalPenProfile> Results(){
                var result=new List<LocalPenProfile>();
                foreach(var probe in probes.Values){
                    var d=probe.Device;
                    var learnedById=new Dictionary<int,LocalPenProfile>();
                    foreach(var word in probe.Words.Values){
                        string why;int step;
                        var learned=word.Result(d.Vendor,d.Product,d.Page,d.Collection,out why,out step);
                        if(learned==null)continue;
                        LocalPenProfile other;
                        if(learnedById.TryGetValue(learned.Report,out other)){
                            if(other==null||other.Horizontal!=learned.Horizontal||other.Vertical!=learned.Vertical||other.Offset!=learned.Offset){
                                learnedById[learned.Report]=null;continue;
                            }
                            if(other.Maximum>=learned.Maximum)continue;
                        }
                        learnedById[learned.Report]=learned;
                    }
                    foreach(var learned in learnedById.Values){
                        if(learned==null||result.Exists(p=>p.Json==learned.Json))continue;
                        if(learned.Binding==LocalPenProfile.M20)result.Insert(0,learned);
                        else result.Add(learned);
                    }
                    foreach(var stats in probe.Packets.Values){
                        var candidate=stats.Result(d.Vendor,d.Product,d.Page,d.Collection);
                        if(candidate!=null&&!result.Exists(p=>p.Json==candidate.Json))result.Insert(0,candidate);
                    }
                    var ids=new HashSet<byte>();
                    foreach(var f in probe.Fields)ids.Add(f.Axis.Report);
                    foreach(byte id in ids){
                        var p=Infer(d.Vendor,d.Product,d.Collection,probe.Fields.FindAll(f=>f.Axis.Report==id));
                        if(p!=null&&!result.Exists(other=>other.Json==p.Json))result.Add(p);
                    }
                }
                return result;
            }
            public void Dispose(){
                if(owner.analysis==this){owner.analysis=null;Unsubscribe();owner.RefreshVendorStream();}
                foreach(var probe in probes.Values)probe.Device.Dispose();
                probes.Clear();
            }
        }
    }
}
