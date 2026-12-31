// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Penda {
    sealed partial class MainWindow {
        static readonly string[,] profileGuide={
            {"先确认是否需要配置","如果 Penda 没认出数位板，或选了 HID 接口却没有笔压，先检查驱动能否读到压感。回到「设置」，选「自动识别」并点设备行右侧的回转箭头重新检测。若笔压条已能随力度变化，就不用导入配置。"},
            {"01   先试快速检测","保持设备连接，点「快速检测」。它会读取 Windows 标明的横向、纵向和笔压字段。若有多条结果，优先试「本轮有笔压」的接口。有结果时，先按第 03 步导入试用。没有结果，或导入后仍无笔压，再试深度解析。"},
            {"02   深度解析怎么做？","点「深度解析」，直接在本窗口的试笔区画几笔，无需打开绘画软件。试笔区不显示笔迹，可看下方读数。8 秒预检通过后，仍在这里完成五步。每步点「开始本步」，准备 4 秒后采样 12 秒。"},
            {"①  悬停横移","笔尖靠近板面，保持光标能跟随，别碰到板面。沿水平方向左右往返，尽量走直线。"},
            {"②  悬停竖移","保持悬空，改为上下往返。移动距离稍长一些，尽量减少左右偏移。"},
            {"③  轻压画圈","有些设备静止时不发送数据。请轻压笔尖，连续画很小的圈，尽量保持接触。"},
            {"④  正常按压","在同一区域用平时写字的力度继续画小圈，比上一步稍重。保持握笔角度，不必使劲。"},
            {"⑤  抬笔后悬停","抬起笔尖，再贴近板面悬空移动。让光标继续跟随，检查松开后笔压能否归零。"},
            {"03   导入并验证","标为「五步候选」的是根据试笔推断的配置，量程为估算值。在列表中选中结果，核对设备，点「导入选中的配置」并确认。回到「设备与输入」，选「自动识别」或对应的 HID 接口，试着从轻到重画线，再抬笔。实时笔压应随力度变化，抬笔后回到零。"},
            {"只在绘画软件里没笔压？","让绘画软件保持在前台，画几笔后回到 Penda 查看「其他窗口峰值笔压」。峰值会保留，抬笔时看实时笔压条。需要对照两边的情况，可用「设备检测与试笔」。仅凭声音或笔速无法确认压感。"},
            {"没有结果怎么办？","按提示框里的建议重测。程序会选中建议的步骤，也可以手动切换。其余步骤的统计会保留。有效读数一直为零时，先检查连接和驱动。专用包为零时仍可尝试标准 HID 配置。"},
            {"怎样看驱动检查结果？","驱动软件、服务和系统组件的版本可能不同。未匹配到不代表没有安装。用笔画几笔，查看实际收到正笔压的接口。它可能与型号所在的接口不同。检查仅在本机进行，不会修改驱动。"},
            {"本地配置仍无效时","如果绘画时仍无声或压感失效，最后再考虑切换 WinTab 和绘画软件的笔输入。先记下原设置，具体步骤见主界面「？」里的「本地配置仍无效，最后还能试什么？」。"},
            {"备份、恢复与隐私","点「另存选中的配置」可保存 JSON，以后用「选择并预览 JSON」导入。本机只保留一份生效配置，新配置会替换旧配置。「移除配置」可恢复内置识别。USB 和蓝牙需分别检测。检测和导入均在本机完成，不保存笔迹，不上传配置。"}
        };
        FrameworkElement ProfilePage(StackPanel panel,out Button toggle){
            var page=new DockPanel{Background=new SolidColorBrush(Color.FromRgb(255,253,252))};
            TextElementStyle(page);
            var bar=new DockPanel{Margin=new Thickness(16,12,12,2)};
            DockPanel.SetDock(bar,Dock.Top);page.Children.Add(bar);
            var link=new Button{Content="详细教程",Style=(Style)root.Resources["Quiet"],Height=30,Width=100,
                Background=(Brush)root.Resources["Neutral"],FontSize=13};
            toggle=link;
            DockPanel.SetDock(link,Dock.Right);bar.Children.Add(link);
            var title=new TextBlock{Text="本地设备配置",FontSize=17,FontWeight=FontWeights.Bold,
                Foreground=(Brush)root.Resources["Ink"],VerticalAlignment=VerticalAlignment.Center};
            bar.Children.Add(title);
            var body=new StackPanel{Margin=new Thickness(18,4,18,18)};
            for(int i=0;i<profileGuide.GetLength(0);i++){
                bool step=i>=3&&i<=7;
                var group=new StackPanel{Margin=new Thickness(step?12:0,step?9:15,0,0)};
                group.Children.Add(new TextBlock{Text=profileGuide[i,0],FontSize=step?13:15,FontWeight=FontWeights.SemiBold,
                    Foreground=(Brush)root.Resources["Ink"],TextWrapping=TextWrapping.Wrap});
                group.Children.Add(new TextBlock{Text=profileGuide[i,1],Margin=new Thickness(0,4,0,0),
                    FontSize=13,LineHeight=21,TextWrapping=TextWrapping.Wrap});
                body.Children.Add(group);
            }
            var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=panel,
                MaxHeight=Math.Max(140,Math.Min(480,SystemParameters.WorkArea.Height-150))};
            page.Children.Add(scroll);
            link.Click+=delegate{
                bool show=scroll.Content==panel;
                scroll.Content=show?body:panel;
                title.Text=show?"本地配置教程":"本地设备配置";
                link.Content=show?"返回配置":"详细教程";
                scroll.ScrollToTop();
            };
            return page;
        }
        static void TextElementStyle(DockPanel page){
            System.Windows.Documents.TextElement.SetFontFamily(page,new FontFamily("Microsoft YaHei UI"));
            System.Windows.Documents.TextElement.SetForeground(page,new SolidColorBrush(Color.FromRgb(86,71,95)));
            System.Windows.Documents.TextElement.SetFontSize(page,13);
        }
    }
}
