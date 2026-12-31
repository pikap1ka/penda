// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Penda {
    sealed class PenTrialCounts {
        internal int Frames, Pressure, Triggers,Moving;
        internal double Peak;
        internal void Measure(double pressure,bool moving,bool trigger){
            Add(pressure>0,trigger);
            if(moving)Moving++;
            Peak=Math.Max(pressure,Peak);
        }
        internal void Add(bool pressure, bool trigger){Frames++;if(pressure)Pressure++;if(trigger)Triggers++;}
        // Keep only the totals from the two sampled intervals of this run.
        // Never copy the local report, its per-interface rows or preparation data.
        string TrialLine(){
            return String.Format("检测 {0} 帧 · 正笔压 {1} 帧 · 带压移动 {2} 帧 · 触发书写音 {3} 帧",Frames,Pressure,Moving,Triggers);
        }
        internal static string TrialPair(PenTrialCounts pad,PenTrialCounts external){
            return "本次试笔对照\r\nPenda 试笔区 · "+pad.TrialLine()+"\r\n其他前台程序 · "+external.TrialLine();
        }
        internal string Describe(){
            string reason=Pressure==0?(Triggers>0?"本轮仅笔速发声，未测到笔压。":"本轮未测到正笔压。"):Moving==0?"有笔压，但未测到带压移动。":Triggers==0?"有带压移动，未触发声音，请检查音量和笔压曲线起点。":"已提交书写音，若听不到请检查声音输出。";
            return String.Format("检测 {0} 帧 · 正笔压 {1} 帧 · 峰值 {2:P1} · 带压移动 {3} 帧 · 触发书写音 {4} 帧\r\n{5}",Frames,Pressure,Peak,Moving,Triggers,reason);
        }
    }
    sealed partial class MainWindow {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        Window trialWindow;
        PenTrialCounts trial;
        TrialSegments trialSegments;
        TrialCountdown countdown;
        uint trialProcess;
        internal static bool TrialContext(int stage,bool main,bool onPad,bool external){
            return stage==1?main&&onPad:stage==2&&external;
        }
        void ObserveTrial(double now,double pressureSeen,bool moving,bool trigger,int winPackets,int winPositive){
            if(trial==null||countdown==null)return;
            var fg=GetForegroundWindow();uint pid;
            bool external=fg!=IntPtr.Zero&&GetWindowThreadProcessId(fg,out pid)!=0&&pid!=trialProcess;
            countdown.Update(now,external);
            bool target=!countdown.Done&&TrialContext(countdown.Stage,fg==ownHandle,IsVisible&&pad.IsMouseOver,external);
            if(countdown.Sampling&&target)trial.Measure(pressureSeen,moving,trigger);
            var band=trialSegments.Observe(target,countdown.Elapsed,pressureSeen,moving,trigger,sound.TotalWrites,sound.TotalSound);
            if(band!=null&&winPackets>=0)band.WinSample(winPackets,winPositive);
            pen.TrialSnapshot(band);
        }
        void TrialPrompt(){
            var prompt=Ui<TextBlock>("TrialPrompt");
            bool active=countdown!=null;
            result.Visibility=active?Visibility.Hidden:Visibility.Visible;
            prompt.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            if(!active)return;
            string label=countdown.Stage==1?"第一轮 · 请在此处试画":"第二轮 · 请在绘画软件的画布上试画";
            if(countdown.Waiting)label="第二轮 · 请切换到绘画软件";
            prompt.Text=label+"   "+(countdown.Waiting?"等待 ":countdown.Preparing?"准备 ":"剩余 ")+countdown.Seconds+" 秒";
        }
        void OpenPenTrial(){
            if(simulate)return;
            if(trialWindow!=null){if(trialWindow.IsVisible)trialWindow.Activate();return;}
            if(editing&&pending=="bind")return;
            // Test the source currently being previewed, without committing or discarding it.
            if(editing)Ui<RadioButton>("InputTab").IsChecked=true;
            var win=new Window{Owner=this,Title="Penda Developer Edition · 设备检测和试笔对照",WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=440,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
                FontFamily=new FontFamily("Microsoft YaHei UI"),Background=new SolidColorBrush(Color.FromRgb(255,251,253))};
            var layout=new StackPanel{Margin=new Thickness(18)};win.Content=layout;
            var hint=new TextBlock{TextWrapping=TextWrapping.Wrap,Text="先打开绘画软件并准备空白画布。每轮准备 3 秒，试画 20 秒。倒计时显示在 Penda 试笔区。轻重交替画三笔，停 4 秒，再画三笔。"};
            layout.Children.Add(hint);
            var results=new TextBox{IsReadOnly=true,Height=246,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,10,0,8)};
            layout.Children.Add(results);
            const string guidance="第一轮在 Penda 试笔区画。第二轮会统计其他前台程序中的书写输入，请只在画布上试笔。\r\n\r\n详细结果仅在本机显示。两轮结束后可查看本机综合报告。";
            results.Text=guidance;
            var startTrial=new Button{Content="开始第一轮 · 在 Penda 试画",Margin=new Thickness(0,4,0,4),MinHeight=32};
            var review=new Button{Content="查看本机综合报告",IsEnabled=false,MinHeight=32};
            foreach(var button in new[]{startTrial,review}){button.Style=(Style)root.Resources["Quiet"];layout.Children.Add(button);}
            int stage=1;string first=null,trialRoute=null;
            PenTrialCounts padCounts=null,externalCounts=null;
            Action clearPrompt=delegate{countdown=null;TrialPrompt();};
            var clock=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            win.Closed+=delegate{
                clock.Stop();clearPrompt();trial=null;trialSegments=null;trialWindow=null;
                Ui<StackPanel>("DeviceControls").IsEnabled=true;
                Ui<StackPanel>("Support").IsEnabled=true;
            };
            Ui<StackPanel>("DeviceControls").IsEnabled=false;
            Ui<StackPanel>("Support").IsEnabled=false;
            trialWindow=win;
            using(var proc=Process.GetCurrentProcess())trialProcess=(uint)proc.Id;
            startTrial.Click+=delegate{
                if(stage>2){
                    startTrial.Content="开始第一轮 · 在 Penda 试画";stage=1;
                    first=null;padCounts=externalCounts=null;review.IsEnabled=false;results.Text=guidance;
                }
                if(!live)BeginWriting();
                if(!live){hint.Text="无法开启书写音。请检查设备和音频输出后重试。";return;}
                if(stage==1)trialRoute=Route;
                trial=new PenTrialCounts();trialSegments=new TrialSegments();countdown=new TrialCountdown(stage,Now);
                TrialPrompt();
                win.Hide();
                Activate();
                clock.Start();
            };
            clock.Tick+=delegate{
                if(countdown==null)return;
                if(!countdown.Done&&live&&IsVisible&&Route==trialRoute){
                    TrialPrompt();
                    return;
                }
                bool timedOut=countdown.Waiting&&countdown.Done;
                clock.Stop();clearPrompt();
                var measured=trial;var segments=trialSegments;trial=null;trialSegments=null;
                if(timedOut||!live||!IsVisible||Route!=trialRoute){
                    hint.Text=timedOut?"等待切换超时。请先打开绘画软件，再重新开始第二轮。":"本轮中断。请恢复 Penda 窗口和第一轮的输入模式后重试。";
                    if(!IsVisible){win.Close();return;}
                    win.Show();win.Activate();return;
                }
                string line=(stage==1?"Penda 状态区域":"绘画软件轮（其他前台程序）")+" · "+measured.Describe()+"\r\n"+segments.Summary();
                if(measured.Frames==0){hint.Text="本轮未检测到目标窗口，请重试。";win.Show();win.Activate();return;}
                if(stage==1){
                    first=line;padCounts=measured;stage=2;hint.Text="第一轮已完成。点「开始第二轮」后切到画布。等 3 秒，轻重交替画三笔，抬笔停 4 秒，再画三笔。共 20 秒，请留在画布。";
                    startTrial.Content="开始第二轮 · 在绘画软件试画";results.Text=first;results.ScrollToHome();
                }else{
                    stage=3;externalCounts=measured;
                    string report="设备检测和试笔对照\r\n输入模式 "+InputLabel(trialRoute)+"\r\n"+line+"\r\n\r\n"+first+"\r\n触发表示 Penda 向声音引擎提交了有效书写输入。";
                    hint.Text="详细结果仅在本机显示。首笔和停顿按输入间隔估计，触发不代表实际听到声音。";
                    results.Text=report;results.ScrollToHome();startTrial.Content="重新开始第一轮";review.IsEnabled=true;
                }
                win.Show();win.Activate();
            };
            review.Click+=delegate{
                if(stage!=3||padCounts==null||externalCounts==null)return;
                string text=PenTrialCounts.TrialPair(padCounts,externalCounts);
                ShowReport(win,text);
            };
            win.Show();
        }
    }
}
