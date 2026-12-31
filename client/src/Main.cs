// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using Penda.Contracts;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path=System.IO.Path;

namespace Penda {
    sealed partial class MainWindow:Window {
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(12)};
        readonly Grid root;
        readonly Slider texture,volume,impact,space;
        readonly CoreHost core;
        readonly bool simulate;
        bool startWithSound=true;
        int savedImpact=70,savedSpace=72;
        readonly RadioButton penMode,compatMode;
        readonly Button[] choices=new Button[7];
        readonly Ellipse statusDot;
        readonly TextBlock state,source,result,pressure,speed;
        readonly ProgressBar press,motion;
        readonly Grid pad;
        readonly Rectangle[] dots=new Rectangle[7];
        const int PointerIndex=4;
        readonly string[] sources={"Wacom Pro","共享 HID","WinTab","HID","仅笔速"};
        string peakLabel;
        readonly Stroke[] strokes={new Stroke(),new Stroke(),new Stroke(),new Stroke(),new Stroke()};
        readonly WinTab driver=new WinTab();
        readonly string prefs;
        GlobalPen pointer;
        PenInput pen;
        IPenCore sound;
        OutputState lastState;
        double sessionStart;
        int inputGeneration;
        bool live,win,raw,dirty;
        int peakSource=-1;
        double peak;
        double Now {get{return clock.Elapsed.TotalMilliseconds;}}
        T Ui<T>(string key) where T:FrameworkElement{return (T)root.FindName(key);}
        internal MainWindow(CoreHost host,bool simulated){
            core=host;simulate=simulated;
            Title=Release.Title;SizeToContent=SizeToContent.WidthAndHeight;
            WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;ResizeMode=ResizeMode.CanMinimize;
            FontFamily=new FontFamily("Microsoft YaHei UI");UseLayoutRounding=true;
            using(var stream=DisplayData.Open("Main.xaml"))root=(Grid)XamlReader.Load(stream);
            Content=root;
            SetupAdapter();
            LoadArtwork();
            Ui<TextBlock>("BuildLabel").Text=Release.Label;
            Icon=DisplayArt.WindowIcon();
            Ui<Grid>("Header").MouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
                if(e.ButtonState==System.Windows.Input.MouseButtonState.Pressed)DragMove();
            };
            Ui<Button>("Minimize").Click+=delegate{WindowState=WindowState.Minimized;};
            Closed+=delegate{EndDesktopSession();};
            Ui<Button>("CloseWindow").Click+=delegate{Close();};
            texture=Ui<Slider>("Texture");volume=Ui<Slider>("Volume");
            penMode=Ui<RadioButton>("PenMode");compatMode=Ui<RadioButton>("CompatMode");
            statusDot=Ui<Ellipse>("StatusDot");
            impact=Ui<Slider>("Impact");
            space=Ui<Slider>("Space");
            pad=Ui<Grid>("Pad");
            state=Ui<TextBlock>("State");source=Ui<TextBlock>("Source");result=Ui<TextBlock>("Result");
            pressure=Ui<TextBlock>("P");speed=Ui<TextBlock>("S");press=Ui<ProgressBar>("Press");motion=Ui<ProgressBar>("Motion");
            {
                prefs=Path.Combine(core.Data,Release.Settings);
                try{
                    bool firstUse=!File.Exists(prefs);
                    dirty=firstUse;
                    var v=firstUse?null:File.ReadAllLines(prefs);
                    if(v!=null&&v.Length>=3&&(v.Length<=6||v.Length==8||v.Length==12)){
                        int a=int.Parse(v[0]),b=int.Parse(v[1]),c=int.Parse(v[2]);
                        int slot=Preset.Slot(a);
                        if(slot>=0&&b>=0&&b<=200&&c>=0&&c<=1){
                            texture.Value=slot;volume.Value=Math.Min(volume.Maximum,b);
                            chosen=c==0?"auto":"compat";
                            if(v.Length>=4&&DeviceChoice.Valid(v[3])&&DeviceChoice.SpeedOnly(v[3])==(c==1))chosen=v[3];
                            (c==0?penMode:compatMode).IsChecked=true;
                            int mode;
                            if(v.Length>=5&&int.TryParse(v[4],out mode)&&mode>=0&&mode<4)
                                outputMode=savedOutput=mode;
                            speedAssist=savedAssist=v.Length>=6&&v[5]=="1";
                            savedCurve=PressureCurve.Load(v);
                            dirty=firstUse||b>volume.Maximum;
                        }
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(OverflowException){}
            }
            LoadSoundOptions();
            LoadExtensions();
            impact.Value=savedImpact;
            space.Value=savedSpace;
            impact.ValueChanged+=delegate{EffectLabels();ParametersChanged();};
            space.ValueChanged+=delegate{EffectLabels();ParametersChanged();};
            EffectLabels();
            var marks=Ui<Panel>("Notches");
            for(int i=0;i<dots.Length;i++){
                var dot=new Rectangle{Width=22,Height=18};
                dots[i]=dot;marks.Children.Add(dot);
                var choice=Preset.Order[i];
                var label=new Button{Style=(Style)root.Resources["Choice"],Content=choice.Name,
                    Margin=new Thickness(5,0,5,0),FontSize=13,ToolTip=choice.Material};
                int slot=i;
                label.Click+=delegate{SelectTexture(slot);texture.Focus();};
                choices[i]=label;Ui<Panel>("Choices").Children.Add(label);
            }
            texture.ValueChanged+=delegate{
                if(repaging)return;
                if((int)Math.Round(texture.Value)>=PageSize){texture.Value=PageSize-1;return;}
                dirty=true;
                Labels();
                ParametersChanged();
            };
            texture.PreviewMouseLeftButtonDown+=delegate{dragTexture=(int)texture.Value;};
            texture.AddHandler(MouseLeftButtonUpEvent,new System.Windows.Input.MouseButtonEventHandler(delegate{
                if(dragTexture!=(int)texture.Value)NotifyTexture();
            }),true);
            volume.ValueChanged+=delegate{dirty=true;Labels();ParametersChanged();};
            RoutedEventHandler modeChanged=delegate{
                if(applying)return;
                if(editing){
                    SelectRoute(compatMode.IsChecked==true?"compat":"auto");
                    return;
                }
                chosen=compatMode.IsChecked==true?"compat":"auto";
                dirty=true;bool resume=live;Stop();Clear();
                if(resume)BeginWriting();
            };
            penMode.Checked+=modeChanged;compatMode.Checked+=modeChanged;
            SetupCore();
            SetupExtensionPanel();
            Ui<Button>("Adapter").Click+=delegate{OpenAdapter();};
            SetupCurve();
            SetupDevices();
            SetupOutput();
            Ui<Button>("Mute").Click+=delegate{ToggleWriting();};
            SetupTrialInk();
            timer.Tick+=delegate{Tick();};
            SourceInitialized+=delegate{
                var hwnd=WindowSource.Get(new WindowInteropHelper(this).Handle);
                if(hwnd==null)return;
                ownHandle=hwnd.Handle;
                if(simulate)return;
                pointer=new GlobalPen(hwnd);pen=new PenInput(hwnd);BindAdapter(pen);
                pen.Sample=delegate(int channel,string label,IntPtr h,double x,double y,double p){
                    if(!live||Compatible)return;
                    FeedHid(channel,label,h,x,y,p,Now);
                };
                pen.Changed=InputLost;
                pen.InterfacesRestored=InterfacesBack;
                pen.ReaderRecovered=delegate{if(live){SplitTrace("共享读取恢复");NotifyReconnected();}};
            };
            Closing+=delegate{
                SaveSoundOptions();
                Stop();if(pen!=null)pen.Dispose();
                CloseAdapter();
                if(!editing)SaveExtensions(false);
                CloseNotices();
                SaveSettings();
            };
            Labels();Clear();Display("未开启","",0,-1);
            if(!simulate)MeasureStartup();
        }
        void MeasureStartup(){
                SettingsView(true);
                root.Measure(new Size(root.Width,double.PositiveInfinity));
                double advancedHeight=root.DesiredSize.Height;
                SettingsView(false);
                root.Measure(new Size(root.Width,double.PositiveInfinity));
                var screen=SystemParameters.WorkArea;
                double k=Math.Min((screen.Width-12)/500,(screen.Height-12)/Math.Max(advancedHeight,root.DesiredSize.Height));
                if(k>0&&k<1)root.LayoutTransform=new ScaleTransform(k,k);
        }
        void TextureLabels(){
            int n=(int)Math.Round(texture.Value);
            var choice=CurrentBrush;
            texture.ToolTip=BrushDetails(choice);
            System.Windows.Automation.AutomationProperties.SetHelpText(texture,BrushDetails(choice));
            RefreshCatalog();
            for(int i=0;i<dots.Length;i++){
                dots[i].Opacity=i==n||i>=PageSize?0:1;
                choices[i].IsEnabled=i<PageSize;
                choices[i].Visibility=i<PageSize?Visibility.Visible:Visibility.Collapsed;
                dots[i].Visibility=choices[i].Visibility;
                if(i<PageSize){
                    var brush=ext.Brushes[page*7+i];
                    choices[i].Content=ShortName(brush.Name,Math.Min(10,Math.Max(4,32/PageSize)));
                    choices[i].MaxWidth=PageSize==7?double.PositiveInfinity:128;
                    choices[i].FontSize=brush.Name.Length>3?11:13;
                    choices[i].Margin=brush.Name.Length>3?new Thickness(1,0,1,0):new Thickness(5,0,5,0);
                    choices[i].ToolTip=BrushDetails(brush);
                }
                string tile=(i<n?"Notch":"Next")+(i<PageSize?ext.Brushes[page*7+i].BaseSlot:i);
                dots[i].Fill=(Brush)root.Resources[tile];
                choices[i].Background=i==n?(Brush)root.Resources["Selection"]:Brushes.Transparent;
                choices[i].FontWeight=i==n?FontWeights.Bold:FontWeights.Normal;
            }
            Ui<TextBlock>("PadName").Text=ShortName(choice.Name,7);
            Ui<TextBlock>("PadName").ToolTip=BrushDetails(choice);
        }
        void Labels(){
            TextureLabels();
            Ui<ProgressBar>("VolumeFill").Value=volume.Value;
            Actions();
        }
        int dragTexture;
        bool WritingEnabled { get { return editing?resumeWriting:live; } }
        void Actions(){
            bool enabled=WritingEnabled;
            var level=Ui<TextBlock>("Level");
            level.Text=enabled?Math.Round(volume.Value)+"%":"已静音";
            level.FontSize=enabled?15:13;
            level.FontWeight=enabled?FontWeights.Bold:FontWeights.Medium;
            Ui<ProgressBar>("VolumeFill").Foreground=enabled?(Brush)root.Resources["Blue"]:MutedBrush;
            Ui<Rectangle>("SpeakerIcon").Fill=enabled?SpeakerInk:MutedSpeaker;
            var button=Ui<Button>("Mute");
            button.ToolTip=enabled?"静音":"恢复书写音";
            System.Windows.Automation.AutomationProperties.SetName(button,(string)button.ToolTip);
        }
        static readonly Brush MutedBrush=new SolidColorBrush(Color.FromRgb(199,188,209));
        void ToggleWriting(){
            bool enable=!WritingEnabled;
            if(editing)resumeWriting=enable;
            if(!enable){Stop();DismissDeviceNotice();}
            else if(!live)BeginWriting();
            if(editing&&enable&&!live)resumeWriting=false;
            Actions();
            SaveSoundOptions();
        }
        void SelectTexture(int slot){
            if(slot<0||slot>=PageSize||slot==(int)texture.Value)return;
            texture.Value=slot;
            NotifyTexture();
        }
        void Clear(){
            peak=0;peakSource=-1;lastInput=null;
            result.Text="其他窗口峰值笔压  —";
            result.ToolTip=null;
        }
        void BeginWriting(){
            if(live||closed||(!simulate&&!sessionStarted))return;
            string stage="BeginWriting.StartInputs";
            try{
                Clear();
                StartInputs();
                live=true;
                stage="BeginWriting.OpenOutput";
                OpenOutput();
                stage="BeginWriting.Actions";
                Actions();
                if(!simulate)timer.Start();
                Tick();
            }catch(Exception e){OutputFailure(e,stage);}
        }
        void Stop(){
            timer.Stop();
            live=false;
            CloseInputs();
            CloseOutput();
            Actions();
            Display("未开启","",0,-1);
        }
        static readonly string[] percentages=MakePercentages();
        static string[] MakePercentages(){
            var labels=new string[101];for(int n=0;n<=100;n++)labels[n]=n+"%";return labels;
        }
        static string Percent(double value){return percentages[Math.Max(0,Math.Min(100,(int)Math.Round(value*100)))];}
        void Display(string title,string input,double s,double p){
            if(state.Text!=title)state.Text=title;if(source.Text!=input)source.Text=input;
            statusDot.Fill=live?(Brush)root.Resources["Live"]:Brushes.DarkGray;
            press.Value=Math.Max(0,p);motion.Value=s;
            if(plot.IsVisible)ShowSignal(p);
            string a=p<0?"—":Percent(p),b=Percent(s);
            if(pressure.Text!=a)pressure.Text=a;if(speed.Text!=b)speed.Text=b;
        }
        void RecordPeak(int channel,double p){
            peak=p;peakSource=channel;peakLabel=sources[channel];ShowPeak();
        }
        void ShowPeak(){
            result.Text="其他窗口峰值笔压  "+Math.Max(1,Math.Round(peak*100))+"%";
            result.ToolTip=result.Text+" · "+peakLabel;
        }
        // Prefer moving samples to a stationary packet from another channel.
        // Only the tablet streams contain pressure. The pointer never
        // contributes to the meter or the recorded high-water mark.
        int Select(double now,bool outside,out double v,out double p){
            if(!Compatible)PickHid(now);
            int chosen=-1;v=p=0;
            for(int i=0;i<strokes.Length;i++){
                if(Compatible&&i!=PointerIndex)continue;
                var s=strokes[i];double motionNow=s.Motion(now);
                if(s.Pressure<=0)continue;
                if(i!=PointerIndex&&outside&&s.Pressure>peak){
                    RecordPeak(i,s.Pressure);
                }
                if(chosen<0||(v==0&&motionNow>0)){
                    chosen=i;v=motionNow;p=s.Pressure;
                }
            }
            CaptureTap(now,ref chosen,ref p);
            return chosen;
        }
        void Tick(){
            try{ProcessTick();}catch(Exception e){OutputFailure(e,"Tick");}
        }
        void ProcessTick(){
            double now=Now,s,p;
            if(sound==null)return;
            bool paint=simulate||IsVisible&&WindowState!=WindowState.Minimized;
            if(sound.Failed)throw new InvalidOperationException("音频不可用。"+sound.Status);
            if(live){
                bool hit=!simulate&&IsVisible&&((IsMouseOver&&!pad.IsMouseOver)||choicesBox.IsDropDownOpen);
                bool controls=ControlHit(hit);
                int generation=inputGeneration;
                if(raw)pen.Poll();
                if(generation!=inputGeneration)return;
                int winPackets=-1,winPositive=0;
                if(win)try{
                    int start=driver.Reports,pressed=driver.Pressed;
                    driver.Poll(strokes[2],now);
                    winPackets=driver.Reports-start;winPositive=driver.Pressed-pressed;
                    if(slice!=null)slice.WinSample(winPackets,winPositive);
                }catch(Exception){driver.Dispose();win=false;InputLost();return;}
                if(cursor)pointer.Poll(strokes[PointerIndex],now,controls||(Dedicated&&IsActive),Compatible);
                if(Dedicated&&speedAssist&&HasLivePressure(now))strokes[PointerIndex].Reset();
                if(hit&&slice!=null){
                    PickHid(now);
                    bool down=false;
                    for(int channel=0;channel<PointerIndex;channel++)if(strokes[channel].Pressure>0)down=true;
                    slice.Filter(hit,controls,down);
                }
                if(controls)ResetMotion();
                int i=Select(now,!IsActive,out s,out p);
                var point=simulate?new System.Drawing.Point(500,500):System.Windows.Forms.Cursor.Position;
                var area=simulate?System.Drawing.Rectangle.Empty:TrialArea(point);
                Submit(now,s,p,i,point,area,controls);
                if(i>=0&&i!=PointerIndex&&inputInterrupted)NotifyReconnected();
                if(slice!=null)slice.Frame(i,s);
                if(trial!=null){
                    double force=0;
                    for(int j=0;j<PointerIndex;j++)force=Math.Max(force,strokes[j].Pressure);
                    if(i>=0&&i!=PointerIndex)force=Math.Max(force,p);
                    ObserveTrial(now,force,i>=0&&i!=PointerIndex&&s>0&&p>0,
                        lastState.Active,winPackets,winPositive);
                }
                if(i>=0)lastInput=ReportChannel(i);
                if(paint&&editing)RefreshOutput();
                if(paint&&editing)Display(s>0?"正在书写":p>0?"已落笔":"等待落笔",i<0?InputStatus:sources[i],s,i==PointerIndex||i<0?-1:p);

            }
        }
    }
}
