// Copyright 2026 pika. SPDX-License-Identifier: Apache-2.0
// SDK 2.1, optional capabilities. The v2 ABI remains intact.
using System;
namespace Penda.Contracts {
    public sealed class BrushInfo {
        public readonly string Key,Name,Group,Description;
        public readonly int BaseSlot;
        public BrushInfo(string key,string name,string group,int baseSlot,string description=""){
            Key=key; Name=name; Group=group; BaseSlot=baseSlot; Description=description;
        }
    }
    public interface IBrushCatalog { BrushInfo[] GetBrushes(); }
    public enum ControlKind { Slider, Switch, Choice }
    public sealed class ControlInfo {
        public readonly string Key,Name,Group,Unit;
        public readonly ControlKind Kind;
        public readonly double Min,Max,Step,Initial;
        public readonly string[] Choices;
        public ControlInfo(string key,string name,string group,ControlKind kind,double min,double max,
                           double step,double initial,string unit="",params string[] choices){
            Key=key; Name=name; Group=group; Kind=kind; Min=min; Max=max; Step=step;
            Initial=initial; Unit=unit; Choices=choices;
        }
    }
    public interface IParameterSet {
        ControlInfo[] GetControls();
        double GetValue(string key);
        void SetValue(string key,double value);
    }
    public enum SampleLayer { Down, Rub, Up }
    public interface ISampleBank {
        void SetSamples(SampleLayer layer,short[][] mono44100);
    }
    [Flags] public enum PenFeatures { None=0,Tilt=1,Rotation=2,Eraser=4,Buttons=8 }
    public struct PenExtras {
        public PenFeatures Available;
        public double TiltX,TiltY,Rotation;
        public int Buttons;
        public bool Eraser;
    }
    public interface IExpressivePen { void SetPenExtras(PenExtras extras); }
    public struct DeviceInfo {
        public readonly int Vendor,Product,Page,Usage,Length;
        public DeviceInfo(int vendor,int product,int page,int usage,int length){
            Vendor=vendor; Product=product; Page=page; Usage=usage; Length=length;
        }
    }
    public struct DecodedPen {
        public double X,Y,Pressure;
        public PenExtras Extras;
    }
    public interface IReportDecoder {
        bool Supports(DeviceInfo device);
        bool TryDecode(DeviceInfo device,byte[] report,out DecodedPen pen);
    }
    public interface ICoreMeters { Meter[] ReadMeters(); }
    public struct Meter {
        public readonly string Name,Value;
        public Meter(string name,string value){Name=name;Value=value;}
    }
    // Optional processing hooks for custom applications. The renderer callback runs on the
    // output thread and must be bounded, nonblocking, allocation-free and exception-free.
    public interface IPressureProcessor { double Map(double raw,Parameters settings); }
    public interface IMotionProcessor { double Transform(PenFrame frame,PenExtras extras); }
    public interface IStereoEffect { void Process(short[] stereo,int frameOffset,int frames); }
    public interface IProcessingChain {
        void Configure(IPressureProcessor pressure,IMotionProcessor motion,IStereoEffect effect);
    }
}
