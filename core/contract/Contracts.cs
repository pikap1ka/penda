// Copyright 2026 pika. SPDX-License-Identifier: Apache-2.0
// API v2 for Penda Developer Edition on Windows
using System;
using System.IO;
using System.Reflection;
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]
namespace Penda.Contracts {
    public static class Api {
        public const int Version=2, Rate=44100, Channels=2, Offline=-1, OfflineSeed=44517;
        public const string Entry="Penda.Core.Engine";
    }
    public struct Parameters {
        public readonly int Slot, StartX, X, Y;
        public readonly double Volume, Impact, Space;
        public Parameters(int slot,double volume,int startX,int x,int y,double impact=.70,double space=.72) {
            Slot=slot; Volume=volume; StartX=startX; X=x; Y=y; Impact=impact; Space=space;
        }
    }
    public struct PenFrame {
        public readonly double TimeMs, Speed, RawPressure;
        public readonly bool HasPressure;
        public double X,Y,RawPeak;
        public bool Touching,Hardware,Released,Confirmed,ChangedSource,SpeedOnly,Blocked;
        public int ReleaseLag;
        public PenFrame(double timeMs,double speed,double rawPressure,bool hasPressure) : this() {
            TimeMs=timeMs; Speed=speed; RawPressure=rawPressure; HasPressure=hasPressure;
            RawPeak=rawPressure; Hardware=hasPressure; Touching=rawPressure>0;
            Confirmed=true; Released=!Touching; SpeedOnly=!hasPressure;
        }
    }
    public struct OutputState {
        public readonly double Pressure;
        public readonly bool Active,Strike;
        public OutputState(double pressure,bool active,bool strike=false) { Pressure=pressure; Active=active; Strike=strike; }
    }
    public interface IPenCore : IDisposable {
        int ApiVersion {get;}
        string Id {get;}
        void Initialize(int mode,Func<string,Stream> openBank=null);
        void Update(Parameters settings);
        OutputState Process(PenFrame frame);
        double MapPressure(double raw);
        void Render(short[] stereo);
        string Status {get;}
        bool Failed {get;}
        long TotalWrites {get;}
        long TotalSound {get;}
        string Report();
        void CancelLanding();
        void Stop();
    }
}