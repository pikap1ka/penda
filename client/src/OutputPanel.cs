// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using Penda.Contracts;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Penda {
    sealed partial class MainWindow {
        readonly List<string> history=new List<string>();
        int outputMode,savedOutput,round;
        string currentRound;
        double nextRefresh;
        void SetupOutput(){
            SetupTrace();
            Ui<RadioButton>("Audio"+outputMode).IsChecked=true;
            for(int i=0;i<4;i++){
                int mode=i;
                Ui<RadioButton>("Audio"+i).Checked+=delegate{
                    if(outputMode==mode)return;
                    outputMode=mode;
                    OutputHint();
                    if(sound!=null){
                        // Switch only the sink. Leave the tablet and its pressure peak alone.
                        CloseOutput();
                        try{OpenOutput();Tick();}catch(Exception e){OutputFailure(e);}
                    }else if(!applying&&editing&&resumeWriting&&pen!=null)BeginWriting();
                    else ShowReady();
                };
            }
            ShowReady();
            OutputHint();
        }
        void OutputHint(){
            Ui<RadioButton>("Audio"+outputMode).ToolTip=new[]{
                "日常使用推荐自动。根据播放情况调整缓冲，无法打开 WASAPI 时改用旧版输出。",
                "缩短声音缓冲，让短笔和排线更跟手。若有断音，可换成稳定模式。",
                "增加声音缓冲，适合播放断断续续的情况。落笔后可能稍晚听到声音。",
                "沿用 1.2.0 的 waveOut 输出。其他模式无法出声时，可以试试这一项。"
            }[outputMode];
        }
        void ShowReady(){
            Ui<TextBlock>("AudioStatus").Text=new[]{"自动调节缓冲 · 优先使用 WASAPI","WASAPI · 较短缓冲","WASAPI · 较长缓冲","waveOut · 旧版 4 × 353 采样"}[outputMode];
        }
        static readonly string[] AudioNames={"自动","低延迟","稳定","旧版"};
        Parameters sent;
        Parameters CurrentParameters(){
            return new Parameters(BrushSlot,audibleFrame?volume.Value/100.0:0,curve.StartX,curve.X,curve.Y,impact.Value/100.0,space.Value/100.0);
        }
        void ParametersChanged(){
            if(sound==null)return;
            try{ApplyParameters();}catch(Exception e){OutputFailure(e);}
        }
        void ApplyParameters(){
            var v=CurrentParameters();
            if(v.Slot==sent.Slot&&v.Volume==sent.Volume&&v.StartX==sent.StartX&&v.X==sent.X&&v.Y==sent.Y&&v.Impact==sent.Impact&&v.Space==sent.Space)return;
            sound.Update(v);sent=v;
        }
        void OpenOutput(){
            var previous=core.Hash;
            audibleFrame=WritingEnabled;inContact=false;
            sent=CurrentParameters();
            sound=core.Open(simulate?Api.Offline:outputMode,sent);
            sessionStart=Now;lastState=new OutputState();
            if(previous!=core.Hash){LoadExtensions();ResetExtensionPanel();ext.Apply(sound);ApplyParameters();}
            currentRound=String.Format("第 {0} 轮 · {1} · {2} · {3} · 初始音量 {4:0}% · {5}",
                ++round,"书写 / "+(Compatible?"仅笔速":win?"WinTab":"笔压"),AudioNames[outputMode],
                CurrentBrush.Name,volume.Value,core.Label);
            RefreshCore();
            if(previous!=core.Hash)DrawCurve();
            if(sound==null)throw new InvalidOperationException("无法使用内置核心。");
            BeginTrace();
            nextRefresh=0;
        }
        string LastFrame(){
            return String.Format("核心压感 {0:P1} · {1}",lastState.Pressure,lastState.Strike?"已落笔":lastState.Active?"已触发":"静音");
        }
        void RefreshOutput(){
            if(Now<nextRefresh)return;
            nextRefresh=Now+250;
            Ui<TextBlock>("AudioStatus").Text=LastFrame()+" · "+sound.Status;
            RefreshMeters();
        }
        string SafeReport(){
            try{return LastFrame()+"\r\n"+sound.Report()+TraceReport();}
            catch(Exception e){return "报告读取失败。"+CoreHost.Explain(e);}
        }
        void CloseOutput(){
            if(sound==null)return;
            string status;
            try{status=sound.Status;}catch(Exception e){status=CoreHost.Explain(e);}
            try{
                history.Add(currentRound+Environment.NewLine+SafeReport());
                if(history.Count>12)history.RemoveAt(0);
                EndTrace();
                sound.Stop();
            }catch(Exception e){status="停止失败。"+CoreHost.Explain(e);core.LogFailure("Stop",e);}
            finally{
                var closing=sound;sound=null;
                try{closing.Dispose();}
                catch(Exception e){status="释放失败。"+CoreHost.Explain(e);core.LogFailure("Dispose",e);}
            }
            Ui<TextBlock>("AudioStatus").Text="上轮 · "+status;
        }
        void OutputFailure(Exception error,[System.Runtime.CompilerServices.CallerMemberName] string stage=null){
            core.LogFailure(stage,error);
            try{Stop();}catch(Exception cleanup){core.LogFailure("OutputFailure.Stop",cleanup);}
            if(closed)return;
            string message=CoreHost.Explain(error);
            state.Text="输出已停止";
            result.Text=message+" 可在「核心设置」恢复内置核心。";
            Ui<TextBlock>("AudioStatus").Text=message;
            RefreshCore();
            try{NotifyAudioFailure();}catch(Exception popup){core.LogFailure("NotifyAudioFailure",popup);}
        }
        string OutputReport(){
            var lines=new List<string>(history);
            if(sound!=null){
                if(lines.Count==12)lines.RemoveAt(0);
                lines.Add(currentRound+"（进行中）"+Environment.NewLine+SafeReport());
            }
            return Release.Title+" · HID 与音频综合诊断 · 44100 Hz · 后台按窗口焦点划分，计数按段独立统计"+
                Environment.NewLine+String.Join(Environment.NewLine,lines);
        }
    }
}
