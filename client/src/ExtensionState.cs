// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Penda.Contracts;
using Penda.Sdk;

namespace Penda {
    // Per-core data, independent of which copy or directory supplied this DLL.
    sealed class ExtensionState {
        internal readonly BrushInfo[] Brushes;
        internal readonly ControlInfo[] Controls;
        internal readonly bool HasBank,HasMeters,HasCatalog;
        internal readonly string Folder;
        internal Dictionary<string,double> Values;
        internal short[][][] Samples;
        internal string WavePath,Notice;
        internal bool Enabled{get{return HasCatalog||HasBank||HasMeters||Controls.Length!=0;}}
        static bool Finite(double n){return !Double.IsInfinity(n)&&!Double.IsNaN(n);}
        static bool Key(string key){return key!=null&&Regex.IsMatch(key,@"\A[A-Za-z0-9._-]{1,48}\z");}
        static bool Text(string s){
            if(String.IsNullOrWhiteSpace(s))return false;
            foreach(var c in s)if(Char.IsControl(c))return false;
            return true;
        }
        internal ExtensionState(IPenCore core,string folder,string id){
            using(var hash=SHA256.Create()){
                string name=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(id)),0,16).Replace("-","");
                Folder=Path.Combine(folder,"extensions",name);
            }
            HasBank=core is ISampleBank;HasMeters=core is ICoreMeters;
            HasCatalog=core is IBrushCatalog;
            if(HasCatalog){
                var catalog=((IBrushCatalog)core).GetBrushes();
                if(catalog==null||catalog.Length<1||catalog.Length>128)throw new InvalidDataException("笔触目录需包含 1 至 128 项。");
                Brushes=(BrushInfo[])catalog.Clone();
            }else{
                Brushes=new BrushInfo[7];
                for(int i=0;i<7;i++){
                    var p=Preset.Order[i];
                    Brushes[i]=new BrushInfo("slot"+i,p.Name,"默认",i,p.Material);
                }
            }
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in Brushes)
                if(item==null||!Key(item.Key)||!keys.Add(item.Key)||!Text(item.Name)||item.BaseSlot<0||item.BaseSlot>=7)
                    throw new InvalidDataException("笔触名称、标识或基础档位无效。");
            var source=core as IParameterSet;
            var schema=source==null?new ControlInfo[0]:source.GetControls();
            if(schema==null||schema.Length>80)throw new InvalidDataException("参数目录无效或超过 80 项。");
            Controls=(ControlInfo[])schema.Clone();
            keys.Clear();
            foreach(var p in Controls){
                if(p==null||!Key(p.Key)||!keys.Add(p.Key)||!Text(p.Name)||!Finite(p.Min)||!Finite(p.Max)||
                   !Finite(p.Step)||!Finite(p.Initial)||p.Min>p.Max||p.Initial<p.Min||p.Initial>p.Max||
                   !Enum.IsDefined(typeof(ControlKind),p.Kind)||p.Kind==ControlKind.Slider&&p.Step<0||
                   p.Kind==ControlKind.Switch&&(p.Initial!=0&&p.Initial!=1)||
                   p.Kind==ControlKind.Choice&&(p.Choices==null||p.Choices.Length==0||p.Initial!=Math.Floor(p.Initial)||
                   p.Initial<0||p.Initial>=p.Choices.Length||!Array.TrueForAll(p.Choices,Text)))
                    throw new InvalidDataException("核心参数描述不兼容。");
            }
            Values=Defaults();
        }
        internal Dictionary<string,double> Defaults(){
            var result=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var p in Controls)result.Add(p.Key,p.Initial);
            return result;
        }
        internal int Index(string key){return Array.FindIndex(Brushes,b=>b.Key==key);}
        internal void Apply(IPenCore core){
            var controls=core as IParameterSet;
            if(controls!=null)foreach(var p in Controls)if(Values[p.Key]!=p.Initial)controls.SetValue(p.Key,Values[p.Key]);
            if(Samples!=null)ApplyBank(core,Samples);
        }
        internal static void ApplyBank(IPenCore core,short[][][] layers){
            var bank=core as ISampleBank;
            if(bank==null)return;
            for(int i=0;i<3;i++)bank.SetSamples((SampleLayer)i,layers==null?new short[0][]:layers[i]);
        }
        internal void ChangeBank(IPenCore core,string directory,short[][][] samples){
            if(!HasBank)throw new InvalidOperationException("当前核心不支持 WAV 素材。");
            try{ApplyBank(core,samples);}
            catch{ApplyBank(core,Samples);throw;}
            Samples=samples;WavePath=directory;
        }
        internal void ChangeValues(IPenCore core,Dictionary<string,double> next){
            var control=core as IParameterSet;
            if(control!=null){
                try{foreach(var p in Controls)control.SetValue(p.Key,next[p.Key]);}
                catch{foreach(var p in Controls)control.SetValue(p.Key,Values[p.Key]);throw;}
            }
            Values=next;
        }
        string ValueFile{get{return Path.Combine(Folder,"current.pendapreset");}}
        string AssetFile{get{return Path.Combine(Folder,"wave-directory.txt");}}
        internal int Read(int initial){
            Values=Defaults();WavePath=null;Samples=null;Notice=null;
            int selected=initial<Brushes.Length?initial:0;
            if(!Enabled)return selected;
            try{
                if(File.Exists(CoreImage.LocalPath(ValueFile))){
                    string key;
                    var values=LocalPacks.LoadPreset(ValueFile,Controls,out key);
                    int index=Index(key);
                    if(index>=0)selected=index;
                    Values=values;
                }
            }catch(Exception e){Notice="无法恢复参数，已使用默认值。"+CoreHost.Explain(e);}
            try{
                if(HasBank&&File.Exists(CoreImage.LocalPath(AssetFile))){
                    if(new FileInfo(AssetFile).Length>8192)throw new InvalidDataException();
                    string path=File.ReadAllText(AssetFile);
                    if(!String.IsNullOrEmpty(path)){
                        if(!Path.IsPathRooted(path))throw new InvalidDataException();
                        var full=CoreImage.LocalPath(path);
                        Samples=LocalPacks.ReadWaves(full);
                        WavePath=full;
                    }
                }
            }catch(Exception e){Notice+=" WAV 素材不可用，已使用内置音色。"+CoreHost.Explain(e);}
            return selected;
        }
        internal void Write(int slot){
            if(!Enabled)return;
            CoreImage.LocalPath(Folder);
            Directory.CreateDirectory(Folder);
            LocalPacks.SavePreset(ValueFile,Brushes[slot].Key,Values);
            if(HasBank)CoreImage.Replace(AssetFile,Encoding.UTF8.GetBytes(WavePath??""));
        }
    }
}
