// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Penda {
    sealed partial class MainWindow {
        bool inputInterrupted;
        Window penNotice,deviceNotice;
        readonly DispatcherTimer penTimeout=new DispatcherTimer();
        readonly DispatcherTimer deviceTimeout=new DispatcherTimer();

        void NotifyTexture(){
            if(simulate||closed||ownHandle==IntPtr.Zero)return;
            int slot=CurrentBrush.BaseSlot;
            ShowNotice(ref penNotice,penTimeout,NoticeContent("已切换到"+ShortName(CurrentBrush.Name,7),null,false,slot),1450);
        }
        void NotifyInputChange(){
            if(inputInterrupted||simulate||closed||pen==null||!UseWinTab&&pen.Count>0)return;
            inputInterrupted=true;
            ShowNotice(ref deviceNotice,deviceTimeout,NoticeContent("数位板连接已断开","已暂停书写音",true,-1),0);
        }
        void DismissDeviceNotice(){
            inputInterrupted=false;
            deviceTimeout.Stop();
            if(deviceNotice!=null)deviceNotice.Hide();
        }
        void NotifyReconnected(){
            if(!inputInterrupted||simulate||closed)return;
            if(Compatible){DismissDeviceNotice();return;}
            if(UseHid&&(pen==null||pen.Count==0)||UseWinTab&&!win)return;
            inputInterrupted=false;
            ShowNotice(ref deviceNotice,deviceTimeout,NoticeContent("已重新检测到数位板","请落笔确认笔压和笔速",false,-1),3000);
        }
        void NotifyAudioFailure(){
            if(simulate||closed)return;
            ShowNotice(ref deviceNotice,deviceTimeout,NoticeContent("声音输出不可用","请检查播放设备和输出模式",false,-1),4500);
        }
        Border NoticeContent(string title,string hint,bool reconnect,int slot){
            bool device=slot<0;
            var row=new DockPanel{Margin=new Thickness(16,0,12,0)};
            row.Children.Add(new Rectangle{Fill=(Brush)root.Resources[device?"Tablet":"Face"],
                Width=device?27:38,Height=device?27:30.72,Margin=new Thickness(0,0,14,0)});
            if(device){
                var dismiss=new Button{Content=new Rectangle{Width=16,Height=16,Fill=PencilIcons.Close},Style=(Style)root.Resources["Quiet"],
                    Width=24,Height=26,ToolTip="关闭提示"};
                System.Windows.Automation.AutomationProperties.SetName(dismiss,"关闭提示");
                dismiss.Click+=delegate{if(deviceNotice!=null)deviceNotice.Hide();};
                DockPanel.SetDock(dismiss,Dock.Right);
                row.Children.Add(dismiss);
                if(reconnect){
                    var connect=new Button{Content="重新连接",Background=new SolidColorBrush(Color.FromRgb(191,234,255)),
                        Style=(Style)root.Resources["Quiet"],Width=103,Height=34,FontSize=13,Margin=new Thickness(6,0,5,0)};
                    connect.Click+=delegate{
                        if(live)ReconnectInputs();
                        else{RestoreWindow();OpenSettings();}
                    };
                    DockPanel.SetDock(connect,Dock.Right);
                    row.Children.Add(connect);
                }
            }else{
                var mark=new Rectangle{Width=41.81,Height=18.08,Fill=activeMarks[slot]};
                mark.Margin=new Thickness(8,0,15,0);
                DockPanel.SetDock(mark,Dock.Right);
                row.Children.Add(mark);
            }
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            words.Children.Add(new TextBlock{Text=title,FontSize=14,FontWeight=FontWeights.Bold});
            if(hint!=null)words.Children.Add(new TextBlock{Text=hint,FontSize=12,Margin=new Thickness(0,3,0,0)});
            row.Children.Add(words);
            TextElement.SetForeground(row,(Brush)root.Resources["Ink"]);
            TextElement.SetFontFamily(row,FontFamily);
            return new Border{
                Child=row,Width=device?404:292,Height=device?66:53,CornerRadius=new CornerRadius(device?20:27),
                Background=new SolidColorBrush(Color.FromRgb(255,253,252)),BorderThickness=new Thickness(1),
                BorderBrush=new SolidColorBrush(Color.FromRgb(215,200,225)),Margin=new Thickness(12),
                Effect=new DropShadowEffect{BlurRadius=12,ShadowDepth=3,Opacity=.13}
            };
        }
        void ShowNotice(ref Window notice,DispatcherTimer timeout,Border content,int duration){
            if(closed||Dispatcher.HasShutdownStarted)return;
            var source=WindowSource.Get(ownHandle);
            if(source==null)return;
            try{DisplayNotice(ref notice,timeout,content,duration,source.CompositionTarget.TransformFromDevice);}
            catch(Exception error){
                core.LogFailure("ShowNotice",error);
                timeout.Stop();
                var failed=notice;notice=null;
                try{if(failed!=null)failed.Close();}catch(Exception cleanup){core.LogFailure("ShowNotice.Close",cleanup);}
            }
        }
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
        static extern int GetNoticeStyle(IntPtr handle,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")]
        static extern int SetNoticeStyle(IntPtr handle,int index,int value);
        static void ConfigureNotice(IntPtr handle,bool through){
            const int extended=-20,noActivate=0x08000000,toolWindow=0x80,transparent=0x20;
            int style=GetNoticeStyle(handle,extended)|noActivate|toolWindow;
            SetNoticeStyle(handle,extended,through?style|transparent:style&~transparent);
        }
        void DisplayNotice(ref Window notice,DispatcherTimer timeout,Border content,int duration,Matrix scale){
            timeout.Stop();
            if(notice==null){
                var popup=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
                    ResizeMode=ResizeMode.NoResize,Topmost=true,ShowActivated=false,ShowInTaskbar=false,
                    SizeToContent=SizeToContent.WidthAndHeight,Focusable=false};
                // Only the passive brush label passes input through. The device
                // prompt must still receive clicks on its reconnect/close buttons.
                bool through=timeout==penTimeout;
                popup.IsHitTestVisible=!through;
                popup.SourceInitialized+=delegate{
                    var handle=new WindowInteropHelper(popup).Handle;
                    var source=WindowSource.Get(handle);
                    if(source==null)return;
                    ConfigureNotice(handle,through);
                    source.AddHook(NoticeMessage);
                };
                popup.Closed+=delegate{
                    timeout.Stop();
                    if(popup==deviceNotice)deviceNotice=null;
                    if(popup==penNotice)penNotice=null;
                };
                EventHandler hide=delegate{timeout.Stop();if(popup.IsVisible)popup.Hide();};
                timeout.Tick+=hide;
                popup.Closed+=delegate{timeout.Tick-=hide;};
                notice=popup;
            }
            var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            notice.Content=content;
            notice.Left=(area.Left+area.Width*.5)*scale.M11-content.Width*.5-12;
            notice.Top=area.Top*scale.M22+(duration==1450?86:7);
            notice.Show();
            if(duration>0){
                timeout.Interval=TimeSpan.FromMilliseconds(duration);
                timeout.Start();
            }
        }
        IntPtr NoticeMessage(IntPtr handle,int msg,IntPtr w,IntPtr l,ref bool handled){
            if(msg==0x84 && penNotice!=null && new WindowInteropHelper(penNotice).Handle==handle){
                handled=true;return new IntPtr(-1);
            }
            if(msg==0x21||msg==0x24B){handled=true;return new IntPtr(3);}
            return IntPtr.Zero;
        }
        void CloseNotices(){
            penTimeout.Stop();deviceTimeout.Stop();
            if(penNotice!=null)penNotice.Close();
            if(deviceNotice!=null)deviceNotice.Close();
        }
    }
}
