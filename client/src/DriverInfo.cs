// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;

namespace Penda {
    // Local only. No driver handles, settings, service commands or network calls.
    static class DriverInfo {
        static readonly Regex maker=new Regex(@"Wacom|Huion|GAOMON|XP[ -]?Pen|UGEE|VEIKK|Xencelabs|PenTablet|绘王|高漫|友基|和冠",RegexOptions.IgnoreCase);
        static readonly Regex services=new Regex(@"WTabletService|Wacom|Huion|GAOMON|XP[ -]?Pen|UGEE|VEIKK|Xencelabs|PenTablet|绘王|高漫|友基",RegexOptions.IgnoreCase);
        static void Add(List<string> list,string text){
            text=text.Replace("\r"," ").Replace("\n"," ").Trim();
            if(text.Length>70)text=text.Substring(0,70);
            if(list.Count<5&&!list.Contains(text))list.Add(text);
        }
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint CM_Get_Device_ID_List_SizeW(out uint size,string filter,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint CM_Get_Device_ID_ListW(string filter,[Out] char[] buffer,uint size,uint flags);
        static readonly Regex hardware=new Regex(@"VID(?:_|&(?:0001|0002))(056A|0531|256C|28BD|2FEB)(?:&|_)PID(?:_|&)([0-9a-f]{4})",RegexOptions.IgnoreCase);
        internal static string DeviceNumber(string instance){
            var match=hardware.Match(instance);
            if(!match.Success)return null;
            int v=Convert.ToInt32(match.Groups[1].Value,16),p=Convert.ToInt32(match.Groups[2].Value,16);
            if(!Tablet.HasPassive(v,p)&&Tablet.Find(v,p)==null&&!(v==0x256c&&p==0x8251)&&!(Tablet.Q8W!=null&&v==0x28bd&&p==0x946))return null;
            return String.Format("{0:X4}:{1:X4}",v,p);
        }
        // Read only present nodes. Instance identifiers never leave this method.
        static bool Present(string bus,List<string> providers,List<string> generic){
            const uint filter=0x101; // ENUMERATOR | PRESENT
            uint size;
            if(CM_Get_Device_ID_List_SizeW(out size,bus,filter)!=0||size>4194304)return false;
            if(size<=1)return true;
            var buffer=new char[size];
            if(CM_Get_Device_ID_ListW(bus,buffer,size,filter)!=0)return false;
            bool complete=true;
            foreach(string instance in new string(buffer).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries)){
                var number=DeviceNumber(instance);
                if(number==null)continue;
                try{
                    using(var dev=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\"+instance,false)){
                        var key=dev==null?null:dev.GetValue("Driver") as string;
                        if(String.IsNullOrEmpty(key)||!Regex.IsMatch(key,@"^\{[a-fA-F0-9-]+\}\\[0-9]+$")){complete=false;continue;}
                        using(var driver=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\"+key,false)){
                            var name=driver==null?null:driver.GetValue("ProviderName") as string;
                            if(String.IsNullOrWhiteSpace(name)){complete=false;continue;}
                            if(maker.IsMatch(name))Add(providers,number+" "+name+" "+driver.GetValue("DriverVersion"));
                            else if(name.IndexOf("Microsoft",StringComparison.OrdinalIgnoreCase)>=0)Add(generic,number+" 系统组件");
                        }
                    }
                }catch(Exception){complete=false;}
            }
            return complete;
        }
        internal static string Inspect(){
            var apps=new List<string>();var running=new List<string>();var providers=new List<string>();
            bool noApps=false,noServices=false,noPnp=false;
            foreach(var hive in new[]{Registry.LocalMachine,Registry.CurrentUser})
            foreach(string path in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"}){
                try{
                    using(var uninstall=hive.OpenSubKey(path,false)){
                        if(uninstall==null)continue;
                        foreach(string name in uninstall.GetSubKeyNames()){
                            using(var app=uninstall.OpenSubKey(name,false)){
                                if(app==null)continue;
                                var title=app.GetValue("DisplayName") as string;
                                if(!String.IsNullOrWhiteSpace(title)&&maker.IsMatch(title))Add(apps,title+" "+(app.GetValue("DisplayVersion") as string));
                            }
                        }
                    }
                }catch(Exception){noApps=true;}
            }
            try{
                foreach(var s in ServiceController.GetServices())using(s){
                    if(!services.IsMatch(s.ServiceName+" "+s.DisplayName))continue;
                    try{Add(running,s.ServiceName+(s.Status==ServiceControllerStatus.Running?" 运行中":s.Status==ServiceControllerStatus.Stopped?" 未运行":" "+s.Status));}
                    catch(Exception){Add(running,s.ServiceName+" 状态未知");}
                }
            }catch(Exception){noServices=true;}
            var generic=new List<string>();
            foreach(string bus in new[]{"HID","USB"}){
                try{if(!Present(bus,providers,generic))noPnp=true;}catch(Exception){noPnp=true;}
            }
            var parts=providers.Count>0?providers:generic;
            return Line("驱动软件",apps,noApps)+"\n"+Line("相关服务",running,noServices)+"\n"+Line("设备组件",parts,noPnp);
        }
        static string Line(string title,List<string> values,bool failed){
            string absent=title=="驱动软件"?"未查到安装记录":title=="相关服务"?"未匹配已知服务":"未匹配已知设备";
            return title+"　"+(values.Count>0?String.Join("、",values):failed?"当前无法读取":absent);
        }
        static Task<string> job;
        internal static Task<string> Query(){
            if(job==null||job.IsCompleted)job=Task.Run((Func<string>)Inspect);
            return job;
        }
    }
    sealed partial class PenInput {
        internal string LocalSignal(){
            bool received=false,seen=false,prior=false;
            foreach(var p in pens.Values){
                if(p.LastPositive>=0&&clock.Elapsed.TotalMilliseconds-p.LastPositive<1500)
                    return "近期测到笔压 · "+p.Model+" / 报告 "+p.PositiveReport;
                prior|=p.Pressed;received|=p.Received;seen|=p.ReportBytes>0;
            }
            return prior?"本轮曾收到笔压，当前未落笔":received?"收到笔数据，尚未测到笔压":seen?"已收包，尚未解析出笔数据":"尚未收到 HID 笔数据";
        }
    }
    sealed partial class MainWindow {
        Border AddDriverCard(Window window,StackPanel panel){
            var block=new StackPanel();
            var heading=new DockPanel();
            var refresh=new Button{Style=(Style)root.Resources["Quiet"],Content="重新检查",FontSize=12,Width=76,Height=26,Background=(Brush)root.Resources["Neutral"]};
            DockPanel.SetDock(refresh,Dock.Right);heading.Children.Add(refresh);
            heading.Children.Add(new TextBlock{Text="驱动与笔压 · 仅本机",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
            block.Children.Add(heading);
            var details=new TextBlock{Text="正在读取本机驱动信息…",Margin=new Thickness(0,6,0,4),TextWrapping=TextWrapping.Wrap,LineHeight=19,FontSize=12};
            var signal=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=(Brush)root.Resources["Ink"]};
            block.Children.Add(details);block.Children.Add(signal);
            var card=new Border{Padding=new Thickness(12,8,12,10),CornerRadius=new CornerRadius(12),Background=new SolidColorBrush(Color.FromRgb(248,245,250)),Child=block,Margin=new Thickness(0,0,0,12)};
            panel.Children.Insert(0,card);
            var poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
            Action update=delegate{signal.Text=!live?"请先开启试笔":UseHid?pen.LocalSignal():UseWinTab?"WinTab 模式 · 请在试笔区验证":"当前为仅笔速模式";};
            poll.Tick+=delegate{update();};
            bool closed=false;
            Func<Task> check=async delegate{
                refresh.IsEnabled=false;details.Text="正在读取本机驱动信息…";
                try{
                    var job=DriverInfo.Query();
                    var done=await Task.WhenAny(job,Task.Delay(6500));
                    if(!closed)details.Text=done==job?await job:"驱动查询超时，可继续试笔。";
                }catch(Exception){if(!closed)details.Text="无法读取驱动信息，可继续试笔。";}
                finally{if(!closed)refresh.IsEnabled=true;}
            };
            window.Loaded+=async delegate{update();poll.Start();await check();};
            refresh.Click+=async delegate{await check();};
            window.Closed+=delegate{closed=true;poll.Stop();};
            return card;
        }
    }
}

