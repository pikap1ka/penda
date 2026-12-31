// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Penda {
    static class WindowSource {
        internal static HwndSource Get(IntPtr handle){
            if(handle==IntPtr.Zero)return null;
            try{
                var source=HwndSource.FromHwnd(handle);
                return source==null||source.IsDisposed||source.Handle!=handle||source.CompositionTarget==null?null:source;
            }catch(ArgumentException){return null;}
            catch(InvalidOperationException){return null;}
        }
    }
    sealed partial class MainWindow {
        bool closed,opening,sessionStarted;

        // Loaded can run reentrantly inside the first HWND resize. Create the
        // input source before attaching the visual tree, then wait for Show to return.
        void StartSession(){
            if(opening||sessionStarted||closed)return;
            opening=true;
            string stage="EnsureHandle";
            try{
                var handle=new WindowInteropHelper(this).EnsureHandle();
                if(handle!=ownHandle||WindowSource.Get(handle)==null||(!simulate&&(pointer==null||pen==null)))
                    throw new InvalidOperationException("主窗口或输入通道尚未就绪。");
                stage="Show";
                Show();
                if(closed||Dispatcher.HasShutdownStarted)return;
                if(WindowSource.Get(ownHandle)==null)throw new InvalidOperationException("主窗口已不可用。");
                sessionStarted=true;
                stage="StartWriting";
                if(startWithSound&&!closed)BeginWriting();
                RefreshCore();
                if(!simulate&&!core.SafeMode&&adapter!=null&&!String.IsNullOrEmpty(adapter.Reason))
                    Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
                        if(!closed&&IsLoaded&&WindowSource.Get(ownHandle)!=null)MessageBox.Show(this,adapter.Reason,"设备适配");
                    }));
            }catch(Exception error){core.LogFailure(stage,error);throw;}
            finally{opening=false;}
        }
        void EndDesktopSession(){
            closed=true;ownHandle=IntPtr.Zero;
            reopenTimer.Stop();
        }
        void RestoreWindow(){
            if(closed||simulate)return;
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            if(!IsVisible)Show();
            Activate();
            System.Windows.Input.Mouse.Synchronize();
        }
        readonly System.Windows.Threading.DispatcherTimer reopenTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
        void RestoreFromLaunch(){
            if(closed)return;
            RestoreWindow();
            foreach(Window child in OwnedWindows){
                if(!child.IsVisible)continue;
                if(child.WindowState==WindowState.Minimized)child.WindowState=WindowState.Normal;
                child.Activate();
                return;
            }
            var notice=Ui<FrameworkElement>("ReopenNotice");
            notice.Visibility=Visibility.Visible;
            reopenTimer.Stop();
            reopenTimer.Tick-=DismissReopen;
            reopenTimer.Tick+=DismissReopen;
            reopenTimer.Start();
        }
        void DismissReopen(object sender,EventArgs e){
            reopenTimer.Stop();
            Ui<FrameworkElement>("ReopenNotice").Visibility=Visibility.Collapsed;
        }
        void SetupCore(){
            Ui<Button>("ChooseCore").Click+=delegate{
                if(simulate)return;
                try{
                    var dialog=new Microsoft.Win32.OpenFileDialog{Title="选择本机的可信核心",
                        Filter="Penda.Core.dll|Penda.Core.dll",CheckFileExists=true,Multiselect=false};
                    if(dialog.ShowDialog(this)!=true)return;
                    var file=new CoreImage(dialog.FileName);
                    string warning="仅在信任来源时继续。\n\n来源\n"+file.Source+"\n\nSHA-256\n"+file.Digest+
                        "\n\nDLL 可使用当前用户权限执行本机代码，读写文件或访问网络。没有沙箱隔离。版本和格式检查不能证明安全。"+
                        "\n\n确认后将副本保存到自定义目录，下次启动生效。在设置中点「取消」不会撤销此操作。确认选择？";
                    if(MessageBox.Show(this,warning,Release.Title+" · 确认来源与风险",MessageBoxButton.YesNo,
                        MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    var stored=core.Install(file);
                    MessageBox.Show(this,"已保存到 "+stored+"\n\n重启后生效，当前会话继续使用 "+core.Label+
                        "。\n如启动异常，按住 Shift 打开或使用 PendaDeveloper.exe --safe。","本地核心已保存");
                }catch(Exception e){MessageBox.Show(this,CoreHost.Explain(e),"未能选择本地核心");}
            };
            Ui<Button>("RestoreCore").Click+=delegate{
                if(simulate)return;
                if(MessageBox.Show(this,"下次启动使用内置核心，保留自定义文件。在设置中点「取消」不会撤销此操作。继续？",
                    "恢复内置核心",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                try{
                    core.Restore();
                    MessageBox.Show(this,"重启后使用内置核心。当前会话继续使用 "+core.Label+"。","已恢复内置核心");
                }catch(Exception e){MessageBox.Show(this,CoreHost.Explain(e),"无法恢复内置核心");}
            };
            RefreshCore();
        }
        string shownReason;
        void RefreshCore(){
            var label=Ui<TextBlock>("CoreLabel");
            label.Text=core.Label;
            Ui<TextBlock>("CoreSource").Text="来源  "+core.Original;
            label.ToolTip="当前核心："+core.Label+"\n来源："+core.Original+"\n加载副本："+core.PathLoaded+"\nSHA-256："+core.Hash;
            Ui<TextBlock>("CoreSource").ToolTip=label.ToolTip;
            if(sessionStarted&&core.Reason!=null&&core.Reason!=shownReason){
                shownReason=core.Reason;
                if(!simulate)Dispatcher.BeginInvoke(new Action(delegate{
                    if(!closed&&IsLoaded&&WindowSource.Get(ownHandle)!=null)MessageBox.Show(this,shownReason+"\n当前使用 "+core.Label+"。",Release.Title+" · 核心恢复");
                }),DispatcherPriority.ApplicationIdle);
            }
        }
        [STAThread]static int Main(string[] args){
            if(args.Length>1||args.Length==1&&args[0]!="--safe")return 2;
            try{
                DesktopGate gate;
                var result=DesktopGate.Acquire(DesktopGate.PrivateName,DesktopGate.SharedName,out gate);
                if(result==DesktopGate.Result.Restored)return 0;
                if(result==DesktopGate.Result.OtherEdition){
                    MessageBox.Show("另一版本的 Penda 已在运行。请先退出该版本，再打开 "+Release.Title+"。\n\n如果原版仍在后台运行，请先完全退出原版。",
                        Release.Title+" · 请先退出其他版本",MessageBoxButton.OK,MessageBoxImage.Warning);
                    return 0;
                }
                if(result!=DesktopGate.Result.Primary){
                    string reason=result==DesktopGate.Result.AccessDenied?"访问运行状态时权限不足。":"无法确认当前运行状态。";
                    MessageBox.Show(reason+"为避免两个版本同时运行，"+Release.Title+" 未启动。请先退出其他版本后重试。",
                        Release.Title+" · 无法启动",MessageBoxButton.OK,MessageBoxImage.Warning);
                    return 1;
                }
                using(gate){
                    var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                    bool safe=args.Length==1||(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
                    var host=new CoreHost(AppDomain.CurrentDomain.BaseDirectory,Release.DataRoot,safe);
                    var window=new MainWindow(host,false);
                    app.MainWindow=window;
                    window.StartSession();
                    int code=0;
                    if(!window.closed){
                        // An early duplicate's private signal stays pending until startup completes.
                        var listener=ThreadPool.RegisterWaitForSingleObject(gate.Restore,delegate{
                            if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(window.RestoreFromLaunch));
                        },null,Timeout.Infinite,false);
                        try{code=app.Run();}
                        finally{listener.Unregister(null);}
                    }
                    if(code==0)host.CleanExit();
                    return code;
                }
            }catch(Exception e){
                MessageBox.Show(CoreHost.Explain(e)+"\n按住 Shift 打开或运行 PendaDeveloper.exe --safe 可跳过自定义核心和设备适配。",
                    Release.Title+" · 启动或运行异常",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
