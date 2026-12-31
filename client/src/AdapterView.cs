// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Penda.Contracts;
namespace Penda {
    sealed partial class MainWindow {
        AdapterManager adapter;
        void SetupAdapter(){
            adapter=new AdapterManager(core,Path.GetDirectoryName(typeof(MainWindow).Assembly.Location));
            AdapterManager.Current=adapter;
        }
        void CloseAdapter(){if(adapter!=null)adapter.Dispose();}
        void BindAdapter(PenInput source){source.Adapter=adapter;}
        static TextBlock AdapterText(string text,double size){
            return new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,LineHeight=size+9,
                Foreground=new SolidColorBrush(Color.FromRgb(116,95,135)),Margin=new Thickness(0,0,0,8)};
        }
        Button AdapterChoice(string title){
            var b=new Button{Content=title,Margin=new Thickness(0,2,8,6),MinHeight=34,MinWidth=116,FontSize=13,
                Style=(Style)root.Resources["Quiet"],Background=new SolidColorBrush(Color.FromRgb(235,220,248))};
            return b;
        }
        Window AdapterDialog(){
            var box=new StackPanel{Margin=new Thickness(24,18,20,18)};
            var win=new Window{Title="Penda Developer Edition · 设备适配",Width=486,Height=490,MinWidth=420,MinHeight=350,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
                FontFamily=new FontFamily("Microsoft YaHei UI"),Background=new SolidColorBrush(Color.FromRgb(255,253,252)),
                Content=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=box}};
            if(IsVisible)win.Owner=this;
            var label=AdapterText("",16);label.FontWeight=FontWeights.Bold;
            var source=AdapterText("",12);var status=AdapterText("",13);var info=AdapterText("",13);
            box.Children.Add(label);box.Children.Add(source);box.Children.Add(status);
            var row=new WrapPanel();box.Children.Add(row);
            var config=AdapterChoice("选择配置文件");var module=AdapterChoice("选择设备模块");var reset=AdapterChoice("恢复内置识别");
            row.Children.Add(config);row.Children.Add(module);row.Children.Add(reset);box.Children.Add(info);
            var help=AdapterText("没有压感时",15);help.FontWeight=FontWeights.Bold;box.Children.Add(help);
            box.Children.Add(AdapterText("1. 先在「设备与输入」里重新检测、试笔。用本地设备配置或五步学习校准，不需要发送设备信息。\n2. 已知厂商报文格式时，可复制模板修改为 .pendadevice。也可选择可信的 Penda.Device.dll，两种方式任选其一。只读取数位板或笔集合。\n3. 如果驱动没有提供可读取的压感，可暂用「兼容模式」按笔速发声。它不会恢复真实笔压。",13));
            box.Children.Add(AdapterText("确认后重启生效。仅更换设备适配，声音核心和已保存的参数不变。",12));
            var close=AdapterChoice("完成");close.HorizontalAlignment=HorizontalAlignment.Right;
            close.IsCancel=true;close.Click+=delegate{win.Close();};box.Children.Add(close);
            Action refresh=delegate{
                label.Text=adapter.Label;
                source.Text=adapter.Source;source.Visibility=String.IsNullOrEmpty(adapter.Source)?Visibility.Collapsed:Visibility.Visible;
                string reading=adapter.SawPressure?"已读到压感":adapter.Decoded>0?"已匹配，等待落笔":"尚未匹配扩展报告";
                if(adapter.Label=="内置识别")reading="当前使用内置识别，试笔区可查看真实笔压。";
                status.Text=reading;
                info.Text=String.IsNullOrEmpty(adapter.Next)?adapter.Reason:adapter.Next;
                info.Visibility=String.IsNullOrEmpty(info.Text)?Visibility.Collapsed:Visibility.Visible;
            };
            Action<bool> choose=delegate(bool profile){
                try{
                    var dialog=new Microsoft.Win32.OpenFileDialog{Title=profile?"选择设备配置":"选择可信设备模块",
                        Filter=profile?"设备配置|*.pendadevice":"设备模块|Penda.Device.dll",CheckFileExists=true,Multiselect=false};
                    if(dialog.ShowDialog(win)!=true)return;
                    var item=new AdapterManager.Selection(dialog.FileName,profile);
                    string risk=profile?"配置只作为本地数据交给内置解析器。错误的量程或偏移会导致读数不准。":
                        "DLL 可以使用当前用户的权限执行本机代码、读写文件或联网。没有沙箱，版本与摘要检查不能证明它安全。仅选可信来源。";
                    if(MessageBox.Show(win,risk+"\n\n来源\n"+item.Origin+"\n\nSHA-256\n"+item.Hash+
                        "\n\n确认后保存副本并于下次启动生效。继续吗？","设备适配",MessageBoxButton.YesNo,
                        MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    adapter.Install(item);refresh();
                }catch(Exception e){MessageBox.Show(win,CoreHost.Explain(e),"未能安装设备适配");}
            };
            config.Click+=delegate{choose(true);};module.Click+=delegate{choose(false);};
            reset.Click+=delegate{
                if(MessageBox.Show(win,"下次启动使用内置识别，保留声音设置。继续吗？","设备适配",MessageBoxButton.YesNo,
                    MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                try{adapter.Restore();refresh();}catch(Exception e){MessageBox.Show(win,CoreHost.Explain(e),"无法恢复");}
            };
            refresh();
            var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
            tick.Tick+=delegate{refresh();};win.Loaded+=delegate{tick.Start();};win.Closed+=delegate{tick.Stop();};
            return win;
        }
        void OpenAdapter(){AdapterDialog().ShowDialog();}
    }
    sealed partial class PenInput {
        internal AdapterManager Adapter;
        internal PenExtras LastExtras;
        bool FromAdapter(Pen p,IntPtr data,uint size,bool shared,double now,int reportId) {
            if(Adapter==null||!p.Adapted||size!=p.Bytes)return false;
            DecodedPen value;
            if(!Adapter.Decode(new Penda.Contracts.DeviceInfo(p.Vendor,p.Product,p.Page,p.Collection,p.Bytes),data,size,out value))return false;
            LastExtras=value.Extras;
            try{Deliver(p,shared?1:3,shared,now,value.X,value.Y,value.Pressure,reportId);}
            finally{LastExtras=default(PenExtras);}
            return true;
        }
    }
}
