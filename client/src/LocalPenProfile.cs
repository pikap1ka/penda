// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Penda {
    sealed partial class LocalPenProfile {
        internal struct Field {internal ushort Page,Usage,Link;}
        internal int Vid,Pid,Collection,Report;
        internal Field X,Y,Pressure;
        internal string Json;
        internal bool VerifiedPressure;
        internal static readonly string Path=System.IO.Path.Combine(Release.DataRoot,Release.Profile);
        static Dictionary<string,object> Object(object raw,params string[] keys){
            var d=raw as Dictionary<string,object>;
            if(d==null||d.Count!=keys.Length)throw new InvalidDataException("配置字段不符合格式。");
            foreach(string key in keys)if(!d.ContainsKey(key))throw new InvalidDataException("缺少字段 "+key);
            return d;
        }
        static int Number(object raw,int limit){
            if(!(raw is int)||(int)raw<0||(int)raw>limit)throw new InvalidDataException("字段编号超出范围。");
            return (int)raw;
        }
        static int Hex(object raw){
            string s=raw as string;
            if(s==null||!Regex.IsMatch(s,@"\A[0-9A-Fa-f]{4}\z"))throw new InvalidDataException("设备编号应为四位十六进制。");
            return Int32.Parse(s,NumberStyles.HexNumber,CultureInfo.InvariantCulture);
        }
        static Field ParseField(object raw){
            var d=Object(raw,"page","usage","link");
            var f=new Field{Page=(ushort)Number(d["page"],65535),Usage=(ushort)Number(d["usage"],65535),Link=(ushort)Number(d["link"],65535)};
            if((f.Page!=1&&f.Page!=13&&f.Page<0xff00)||f.Usage==0)throw new InvalidDataException("只支持笔字段和自定义笔字段。");
            return f;
        }
        internal static LocalPenProfile Parse(string json){
            var raw=new JavaScriptSerializer{MaxJsonLength=4096,RecursionLimit=7}.DeserializeObject(json);
            var map=raw as Dictionary<string,object>;
            if(map!=null&&map.ContainsKey("schema")){
                int schema=Number(map["schema"],3);
                if(schema==3)return ParseLearned(raw,json);
                if(schema==2)return ParsePacket(raw,json);
            }
            var d=Object(raw,
                "schema","vid","pid","collection","report","x","y","pressure");
            if(Number(d["schema"],1)!=1)throw new InvalidDataException("不支持此配置版本。");
            var p=new LocalPenProfile{Vid=Hex(d["vid"]),Pid=Hex(d["pid"]),Collection=Number(d["collection"],2),Report=Number(d["report"],255),
                X=ParseField(d["x"]),Y=ParseField(d["y"]),Pressure=ParseField(d["pressure"]),Json=json};
            if(p.Vid==0||p.Collection==0||p.X.Equals(p.Y)||p.X.Equals(p.Pressure)||p.Y.Equals(p.Pressure))throw new InvalidDataException("设备接口或轴字段无效。");
            return p;
        }
        internal static LocalPenProfile Read(string path){
            using(var f=File.OpenRead(path)){
                if(f.Length>4096)throw new InvalidDataException("配置文件最多 4 KB。");
                using(var r=new StreamReader(f,new UTF8Encoding(false,true)))return Parse(r.ReadToEnd());
            }
        }
        internal static LocalPenProfile Load(){try{return Read(Path);}catch(Exception){return null;}}
        internal void Save(){
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            string temp=Path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllText(temp,Json,new UTF8Encoding(false));if(File.Exists(Path))File.Replace(temp,Path,null);else File.Move(temp,Path);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        static object JsonField(PenInput.Axis a){return new{page=a.Page,usage=a.Usage,link=a.Link};}
        internal static LocalPenProfile Create(int vid,int pid,int collection,PenInput.Axis x,PenInput.Axis y,PenInput.Axis pressure){
            if(vid<=0||vid>65535||pid<0||pid>65535||(collection!=1&&collection!=2)||x==null||y==null||pressure==null||
               x.Report!=pressure.Report||y.Report!=pressure.Report||(long)pressure.Max-pressure.Min<=1)return null;
            return Parse(new JavaScriptSerializer().Serialize(new{schema=1,vid=vid.ToString("X4"),pid=pid.ToString("X4"),collection,
                report=pressure.Report,x=JsonField(x),y=JsonField(y),pressure=JsonField(pressure)}));
        }
        public override string ToString(){if(Learned)return String.Format("{0} · 五步候选 · 报告 {1:X2}",Binding==M20?"GM156HD(TP)":Vid.ToString("X4")+":"+Pid.ToString("X4"),Report);if(VerifiedPressure)return String.Format("本轮有笔压 · {0:X4}:{1:X4} · 报告 {2}",Vid,Pid,Report);if(Packet)return String.Format("{0:X4}:{1:X4} · 专用报告 {2:X2} · 偏移 {3}",Vid,Pid,Report,Offset);return String.Format("{0:X4}:{1:X4} · 接口 {2} · 报告 {3} · Link {4}/{5}/{6}",Vid,Pid,Collection,Report,X.Link,Y.Link,Pressure.Link);}
        internal bool Matches(int vid,int pid,int page,int collection){return Vid==vid&&Pid==pid&&page==(Packet?Page:13)&&collection==Collection;}
        internal PenInput.Axis Select(List<PenInput.Axis> axes,Field field){
            PenInput.Axis one=null;
            foreach(var a in axes)if(a.Page==field.Page&&a.Usage==field.Usage&&a.Link==field.Link&&a.Report==Report&&a.Bits>0&&a.Bits<=32){
                if(one!=null)return null;
                one=a;
            }
            return one;
        }
        static string Format(Field f){return String.Format("Usage {0:X4}/{1:X4} · Link {2}",f.Page,f.Usage,f.Link);}
        internal string Preview(){
            if(Learned)return String.Format("{0} · {1:X4}:{2:X4} · 报告 {3:X2} · {4} 字节\n横向 {5} / 纵向 {6} / 笔压 {7} · 估算上限 {8}\n试笔推断结果。导入后请确认轻重变化、抬笔归零和画布连续出声。",Binding==M20?"GM156HD(TP) 候选":"五步候选",Vid,Pid,Report,Length,Horizontal,Vertical,Offset,Maximum);
            if(Packet)return String.Format("设备 {0:X4}:{1:X4} · 专用笔接口 {2:X4}/{3:X4}\n报告 0x{4:X2} · {5} 字节\n笔压偏移 {6}–{7} · 量程 0–{8}\n坐标使用该型号的内置解析。",Vid,Pid,Page,Collection,Report,Length,Offset,Offset+1,Maximum);return String.Format("设备 {0:X4}:{1:X4}\n接口 000D/{2:X4} · 报告 ID {3}\n横向 {4}\n纵向 {5}\n笔压 {6}",Vid,Pid,Collection,Report,Format(X),Format(Y),Format(Pressure));}
    }
    sealed partial class MainWindow {
        string lastDiscovery;
        void OpenLocalProfile(){
            if(simulate)return;
            var current=LocalPenProfile.Load();
            var window=new Window{Owner=this,Title="Penda Developer Edition · 本地设备配置",Width=430,SizeToContent=SizeToContent.Height,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
            var panel=new StackPanel{Margin=new Thickness(18,12,18,18)};
            Button tutorial;
            window.Content=ProfilePage(panel,out tutorial);
            window.SizeChanged+=delegate{
                if(!window.IsVisible||Double.IsNaN(window.Top))return;
                var screen=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(window).Handle);
                var src=PresentationSource.FromVisual(window);
                if(src==null||src.CompositionTarget==null)return;
                var area=screen.WorkingArea;
                var scale=src.CompositionTarget.TransformFromDevice.M22;
                window.Top=Math.Max(area.Top*scale,Math.Min(window.Top,area.Bottom*scale-window.ActualHeight));
            };
            var hint=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=current==null?"快速检测读取标准笔字段。仍无笔压时，点「深度解析」，在本窗口的试笔区画几笔。8 秒预检通过后，再按提示完成五步。仅在本机分析，不保存笔迹。": "当前本地配置\n"+current.Preview()};panel.Children.Add(hint);
            var scan=new Button{Content="快速检测 · 标准 HID 字段"};
            var deep=new Button{Content="深度解析 · 分步试笔"};
            var list=new ComboBox{Margin=new Thickness(0,8,0,0),MinHeight=28,Visibility=Visibility.Collapsed};
            var apply=new Button{Content="导入选中的配置",IsEnabled=false,Visibility=Visibility.Collapsed};
            var save=new Button{Content="另存选中的配置…",IsEnabled=false,Visibility=Visibility.Collapsed};
            var pick=new Button{Content="选择并预览 JSON…"};var remove=new Button{Content="移除配置",IsEnabled=current!=null};
            foreach(var b in new[]{deep,scan,apply,save,pick,remove}){b.Style=(Style)root.Resources["Quiet"];b.MinHeight=32;b.Margin=new Thickness(0,8,0,0);panel.Children.Add(b);}
            panel.Children.Insert(3,list);
            hint.MinHeight=98;
            var warning=new TextBlock{FontSize=15,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap,
                Foreground=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(139,47,83))};
            var alert=new Border{CornerRadius=new CornerRadius(9),Padding=new Thickness(12,9,12,9),
                Background=(System.Windows.Media.Brush)root.Resources["SoftPink"],Child=warning,Margin=new Thickness(0,0,0,8),Visibility=Visibility.Collapsed};
            Action clear=delegate{alert.Visibility=Visibility.Collapsed;};
            Action<string,string> error=(title,description)=>{
                warning.Text=title;hint.Text=description;
                alert.Visibility=Visibility.Visible;alert.BringIntoView();
            };
            bool changed=false;
            Action<LocalPenProfile> use=profile=>{
                if(!PenInput.Supports(profile)){error("请回到快速检测，核对连接方式","配置与当前接口不匹配。请连接原设备，确认 USB 或蓝牙与生成配置时一致。");return;}
                if(MessageBox.Show(window,profile.Preview()+"\n\n确认后立即替换本地配置，设置的「取消」不会撤销导入。请用自动识别或列表中的本地配置试画。",window.Title,MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                profile.Save();changed=true;window.Close();
            };
            list.SelectionChanged+=delegate{
                var p=list.SelectedItem as LocalPenProfile;apply.IsEnabled=save.IsEnabled=p!=null;
                if(p!=null){clear();hint.Text=(p.VerifiedPressure?"此接口本轮收到过笔压，建议优先试用。\n":"")+p.Preview();}
            };
            var clock=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
            var watch=new System.Diagnostics.Stopwatch();
            PenInput.DeepScan session=null;
            var steps=new[]{"悬空靠近板面，左右水平往返，保持笔尖不接触。","悬空靠近板面，上下竖直往返，保持笔尖不接触。","轻触板面，连续画小圈，保持轻压。","在同一区域继续画小圈，使用正常书写力度。","抬起笔尖，保持接近板面，悬空移动，不要触板。"};
            int stage=0;
            bool repeatPressure=false,previewing=false;
            long nextPreview=0;
            Action<long,string> showPreview=(ms,status)=>{
                hint.Text="预检 · 还剩 "+(8-ms/1000)+" 秒。试笔区不显示笔迹，请看下方读数。\n"+status;
            };
            var box=new ComboBox{ItemsSource=new[]{"1 · 悬停横移","2 · 悬停竖移","3 · 轻压画圈","4 · 正常按压","5 · 抬笔后悬停"},MinHeight=30};
            var run=new Button{Content="开始本步",Style=(Style)root.Resources["Quiet"],MinHeight=34};
            var controls=new StackPanel{Visibility=Visibility.Collapsed};
            controls.Children.Add(box);controls.Children.Add(run);panel.Children.Insert(1,controls);panel.Children.Insert(0,alert);
            var driverCard=AddDriverCard(window,panel);
            var scanPad=new ScanPad(root.Resources);
            panel.Children.Insert(0,scanPad);
            Action<bool> showPad=active=>{
                driverCard.Visibility=active?Visibility.Collapsed:Visibility.Visible;
                scanPad.Visibility=active?Visibility.Visible:Visibility.Collapsed;
                if(active){
                    scanPad.ShowStep(-1);
                    scanPad.BringIntoView();
                }
            };
            Action<int,string> retry=(index,why)=>{
                box.SelectedIndex=index;hint.MinHeight=0;
                error("建议重测第 "+(index+1)+" 步 · "+box.SelectedItem.ToString().Substring(4),
                    why+"\n"+steps[index]+"\n其他步骤已保留。准备 4 秒，采样 12 秒。");
                run.Content="重测第 "+(index+1)+" 步";
                run.Background=(System.Windows.Media.Brush)root.Resources["SoftPink"];
            };
            Action resetNotice=delegate{hint.MinHeight=98;clear();run.Content="开始本步";run.ClearValue(Button.BackgroundProperty);};
            Action<string> guide=msg=>{hint.Text=msg+"\n"+steps[stage]+"\n点「开始本步」后，在上方试笔区操作。准备 4 秒，采样 12 秒。";};
            box.SelectionChanged+=delegate{
                if(box.SelectedIndex<0)return;
                resetNotice();stage=box.SelectedIndex;scanPad.ShowStep(stage);guide("第 "+(stage+1)+" / 5 步");
            };
            run.Click+=delegate{
                if(session==null||watch.IsRunning)return;
                resetNotice();scanPad.BringIntoView();tutorial.IsEnabled=box.IsEnabled=run.IsEnabled=false;session.Reset(stage);watch.Restart();
            };
            Action<string> end=message=>{
                previewing=false;showPad(false);
                resetNotice();controls.Visibility=Visibility.Collapsed;
                clock.Stop();watch.Stop();tutorial.IsEnabled=true;window.Topmost=false;
                if(session!=null){session.Dispose();session=null;}
                deep.Content="深度解析 · 分步试笔";
                scan.Visibility=pick.Visibility=remove.Visibility=Visibility.Visible;
                hint.Text=message;
            };
            window.Closed+=delegate{end("");};
            window.KeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
                if(e.Key!=System.Windows.Input.Key.Escape||list.IsDropDownOpen)return;
                e.Handled=true;
                if(e.IsRepeat)return;
                if(session!=null)end("已取消，未更改配置。");
                else window.Close();
            };
            deep.Click+=delegate{
                if(session!=null){end("已取消，未更改配置。");return;}
                repeatPressure=false;resetNotice();list.ItemsSource=null;list.Visibility=apply.Visibility=save.Visibility=Visibility.Collapsed;
                try{
                    session=new PenInput.DeepScan(pen);
                    lastDiscovery="正在预检";
                    if(session.FieldCount<3&&session.VendorCount==0){
                        lastDiscovery="没有可供试笔的接口或字段。";end("");error("未找到可解析的笔接口","请在驱动里确认笔压正常，再选自动识别并重新检测。");return;
                    }
                    scan.Visibility=pick.Visibility=remove.Visibility=Visibility.Collapsed;
                    window.Topmost=true;deep.Content="取消解析";
                    showPad(true);previewing=true;tutorial.IsEnabled=false;nextPreview=0;
                    session.Phase=0;watch.Restart();clock.Start();
                    showPreview(0,"正在等待笔数据…");
                }catch{end("");error("请重新连接设备","无法打开笔接口。请检查驱动后重新开始深度解析。");}
            };
            clock.Tick+=delegate{
                if(session==null)return;
                try{
                    long ms=watch.ElapsedMilliseconds;
                    if(previewing){
                        session.Poll();
                        if(ms<8000){
                            if(ms>=nextPreview){showPreview(ms,session.Summary());nextPreview=ms+150;}
                            return;
                        }
                        watch.Stop();previewing=false;tutorial.IsEnabled=true;
                        string summary=session.Summary();
                        lastDiscovery="预检（8 秒）\n"+session.Report();
                        if(!session.Ready){
                            string why=session.Failure();lastDiscovery+="\n"+why;end("");
                            error("未通过预检，已停止",summary+"\n"+why+"\n点「深度解析」可重试。");return;
                        }
                        session.FinishPreview();
                        controls.Visibility=Visibility.Visible;box.SelectedIndex=0;box.IsEnabled=run.IsEnabled=true;
                        guide("预检已收到可用样本。\n"+summary);return;
                    }
                    session.Phase=watch.IsRunning&&ms>=4000&&ms<16000?stage:-1;
                    session.Poll();
                    if(!watch.IsRunning)return;
                    int n=session.Samples(stage);
                    if(ms<16000){
                        hint.Text=String.Format("第 {0}/5 步 · {1} · 剩余 {2} 秒\n{3}\n有效读数 {4} 次 · {5}。请勿点击按钮。",stage+1,ms<4000?"准备":"采样",((ms<4000?4000:16000)-ms+999)/1000,steps[stage],n,session.VendorCount==0?"专用接口未参与":"专用包 "+session.VendorSamples(stage)+" 个");
                        return;
                    }
                    watch.Stop();tutorial.IsEnabled=box.IsEnabled=run.IsEnabled=true;
                    lastDiscovery="第 "+(stage+1)+" 步采样结束\n"+session.Report();
                    if(n<12){
                        retry(stage,n==0?"本步没有收到可读数据，请检查连接或尝试快速检测。":"仅收到 "+n+" 次读数，请持续移动或轻微改变力度。");
                        return;
                    }
                    for(int i=0;i<5;i++)if(session.Samples(i)<12){
                        int previous=stage;box.SelectedIndex=i;guide("上一步读数 "+n+" 次，"+(session.VendorCount==0?"专用接口未参与。":"专用包 "+session.VendorSamples(previous)+" 个。"));return;
                    }
                    var profiles=session.Results();
                    if(profiles.Count==0){
                        int suggested;string reason=session.Diagnosis(out suggested);
                        lastDiscovery+="\n"+reason;
                        if(suggested<0){end("");error("请检查连接，再从第 1 步开始",reason);return;}
                        if(stage==2&&suggested==2&&repeatPressure){
                            suggested=3;reason="请用正常书写力度画小圈，与第 3 步的轻压拉开差距。";
                        }
                        repeatPressure=suggested==2;
                        retry(suggested,reason);return;
                    }
                    lastDiscovery+="\n生成候选 "+profiles.Count+" 份，需导入试画确认。";
                    bool missed=session.VendorCount>0&&!profiles.Exists(p=>p.Packet);
                    string detail=missed?session.Diagnosis():"";
                    end("");list.ItemsSource=profiles;list.Visibility=apply.Visibility=save.Visibility=Visibility.Visible;
                    list.SelectedIndex=0;
                    if(missed)error("仅得到标准配置，可先导入试用",hint.Text+"\n"+detail);
                }catch{end("");error("读取中断，请从第 1 步重新开始","本轮已结束。请重新连接设备，再点「深度解析」。");}
            };
            scan.Click+=delegate{
                try{
                    clear();var profiles=pen.LocalProfiles();list.ItemsSource=profiles;
                    list.Visibility=apply.Visibility=save.Visibility=profiles.Count==0?Visibility.Collapsed:Visibility.Visible;
                    if(profiles.Count==0)error("快速检测未匹配，请尝试深度解析","确认驱动能读到笔压后，点「深度解析」，直接在本窗口的试笔区画几笔。通过 8 秒预检后再开始第 1 步。");
                    else list.SelectedIndex=0;
                }catch(Exception){error("请回到「设备与输入」","重新连接设备后点「重新检测」，再尝试快速检测。");}
            };
            apply.Click+=delegate{
                try{var p=list.SelectedItem as LocalPenProfile;if(p!=null)use(p);}
                catch(Exception){error("请重新导入","无法保存配置。请检查文件权限后重试。");}
            };
            save.Click+=delegate{
                var p=list.SelectedItem as LocalPenProfile;if(p==null)return;
                var dialog=new Microsoft.Win32.SaveFileDialog{Filter="设备配置 (*.json)|*.json",DefaultExt=".json",FileName="PendaDeveloper-"+p.Vid.ToString("X4")+"-"+p.Pid.ToString("X4")+".json"};
                try{if(dialog.ShowDialog(window)==true)File.WriteAllText(dialog.FileName,p.Json,new UTF8Encoding(false));}
                catch(Exception){error("请重新另存配置","请选择可写入的文件夹。");}
            };
            pick.Click+=delegate{
                var dialog=new Microsoft.Win32.OpenFileDialog{Filter="设备配置 (*.json)|*.json",CheckFileExists=true,Multiselect=false};
                if(dialog.ShowDialog(window)!=true)return;
                try{
                    use(LocalPenProfile.Read(dialog.FileName));
                }catch(Exception){error("请重新选择 JSON 文件","请选择本工具另存的配置文件。如果没有可用文件，请回到快速检测。");}
            };
            remove.Click+=delegate{
                try{File.Delete(LocalPenProfile.Path);changed=true;window.Close();}
                catch(Exception){error("请重新移除配置","请检查配置文件的读写权限。");}
            };
            window.ShowDialog();
            if(changed){
                bool wasCustom=allChoices.Exists(item=>item.Custom&&item.Id==pending);
                ReloadDevices();
                if(wasCustom&&!allChoices.Exists(item=>item.Custom&&item.Id==pending)){
                    pending="auto";DisplayChoices();
                }
                Guide();if(live)ReconnectInputs();else TestRoute();
            }
        }
    }
}

