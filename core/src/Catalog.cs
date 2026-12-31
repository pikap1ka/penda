// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.Collections.Generic;
using Penda.Contracts;

namespace Penda {
    internal static class Catalog {
        internal static readonly BrushInfo[] Brushes = MakeBrushes();
        static BrushInfo[] MakeBrushes() {
            var list = new List<BrushInfo>();
            for (int i = 0; i < Preset.Order.Length; i++) {
                var p = Preset.Order[i];
                string group = i < 3 ? "顺滑" : i < 5 ? "纸笔" : "颗粒";
                list.Add(new BrushInfo(p.Clip.ToLowerInvariant(),p.Name,group,i,p.Material));
            }
#if STUDIO
            list.Add(new BrushInfo("pencil","木杆铅笔","纸笔",3,"保留纸面细纹，突出笔杆低频共鸣"));
            list.Add(new BrushInfo("felt","羊毛毡","顺滑",0,"柔软的低频拖擦，弱化锐利接触"));
            list.Add(new BrushInfo("glass","磨砂玻璃","硬面",2,"突出硬板上细密明亮的高频纹理"));
            list.Add(new BrushInfo("chalk","黑板粉笔","硬面",5,"干燥的中频砂粒，重压时更粗糙"));
            list.Add(new BrushInfo("linen","画布纤维","颗粒",4,"随笔速起伏的画布经纬纹"));
#endif
            return list.ToArray();
        }
        static ControlInfo Slider(string key,string name,string group,double min,double max,double initial,string unit) {
            return new ControlInfo(key,name,group,ControlKind.Slider,min,max,1,initial,unit);
        }
        static ControlInfo Toggle(string key,string name,string group,int initial) {
            return new ControlInfo(key,name,group,ControlKind.Switch,0,1,1,initial);
        }
        static ControlInfo Action(string key,string name) {
            return new ControlInfo(key,name,"数位笔",ControlKind.Choice,0,3,1,0,"",
                "不映射","减轻笔压","加重笔压","静音");
        }
        // A new array also gives the caller private copies of the choice labels.
        internal static ControlInfo[] Describe() {
            return new[] {
                Slider("pressure.gain","压感增益","笔触",0,200,100,"%"),
                Slider("pressure.smooth","压感平滑","笔触",0,180,0,"ms"),
                Slider("contact.debounce","落笔防抖","笔触",0,150,32,"ms"),
                Slider("speed.gain","笔速响应","笔触",0,200,100,"%"),
                Slider("speed.accel","加速增强","笔触",0,100,0,"%"),
                Slider("tone.variation","落笔变化","笔触",0,100,100,"%"),
                Slider("sample.down","落笔采样","采样",0,150,100,"%"),
                Slider("sample.rub","摩擦采样","采样",0,150,100,"%"),
                Slider("sample.up","抬笔采样","采样",0,150,100,"%"),
                Toggle("sample.random","随机变体","采样",1),
                Slider("space.pan","左右偏移","空间",-100,100,0,"%"),
                Slider("space.depth","远近偏移","空间",-100,100,0,"%"),
                Slider("fx.reverb","混响","空间",0,100,0,"%"),
                Slider("fx.low","低频增益","音色",-12,12,0,"dB"),
                Slider("fx.high","高频增益","音色",-12,12,0,"dB"),
                Slider("fx.filter","高频衰减","音色",0,100,0,"%"),
                Toggle("fx.limit","峰值限制","音色",0),
                Slider("pen.tilt","倾斜定位","数位笔",0,100,0,"%"),
                Slider("pen.rotation","旋转声像","数位笔",0,100,0,"%"),
                Action("pen.eraser","橡皮"), Action("pen.side1","侧键一"), Action("pen.side2","侧键二")
            };
        }
    }

    // Publish immutable snapshots. Only control changes allocate new storage.
    internal sealed class Options {
        static readonly Dictionary<string,ControlInfo> known = BuildIndex();
        static Dictionary<string,ControlInfo> BuildIndex() {
            var index = new Dictionary<string,ControlInfo>();
            foreach (var spec in Catalog.Describe()) index.Add(spec.Key,spec);
            return index;
        }
        Dictionary<string,double> values = new Dictionary<string,double>();
        internal short[][][] Layers = { new short[0][],new short[0][],new short[0][] };
        internal EffectHook Effect;
        internal Options() {
            foreach (var item in known) values.Add(item.Key,item.Value.Initial);
        }
        internal double this[string key] {
            get {
                double value;
                if (!values.TryGetValue(key,out value)) throw new ArgumentException("Unknown control.", "key");
                return value;
            }
        }
        internal Options WithValue(string key,double value) {
            ControlInfo spec;
            if (!known.TryGetValue(key,out spec)) throw new ArgumentException("Unknown control.", "key");
            if (!(value >= spec.Min && value <= spec.Max) ||
                (spec.Kind != ControlKind.Slider && value != Math.Truncate(value)))
                throw new ArgumentOutOfRangeException("value");
            Options next = (Options)MemberwiseClone();
            next.values = new Dictionary<string,double>(values);
            next.values[key] = value;
            return next;
        }
        internal Options WithLayer(SampleLayer layer,short[][] samples) {
            if ((uint)layer >= 3) throw new ArgumentOutOfRangeException("layer");
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length > 8) throw new ArgumentOutOfRangeException("samples");
            var copy = new short[samples.Length][];
            for (int i = 0; i < samples.Length; i++) {
                if (samples[i] == null || samples[i].Length == 0 || samples[i].Length > Api.Rate*10)
                    throw new ArgumentException("Invalid sample length.", "samples");
                copy[i] = (short[])samples[i].Clone();
            }
            Options next = (Options)MemberwiseClone();
            next.Layers = (short[][][])Layers.Clone();
            next.Layers[(int)layer] = copy;
            return next;
        }
        internal Options WithEffect(IStereoEffect hook) {
            Options next = (Options)MemberwiseClone();
            next.Effect = hook == null ? null : new EffectHook(hook);
            return next;
        }
    }
}
