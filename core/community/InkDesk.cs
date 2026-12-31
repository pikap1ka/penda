// Copyright 2026 pika. SPDX-License-Identifier: Apache-2.0
using System;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Threading;
using Penda.Core;
using Penda.Contracts;

class InkDesk:Window {
    Grid ui;
    Canvas paper;
    ComboBox brushes;
    Slider volume;
    IPenCore core;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
    Point last;
    double before;
    bool down,live;
    T Part<T>(string key) where T:FrameworkElement {return (T)ui.FindName(key);}
    InkDesk(){
        using(var file=typeof(InkDesk).Assembly.GetManifestResourceStream("Window.xaml"))ui=(Grid)XamlReader.Load(file);
        Title="墨迹试音台"; Width=860;Height=620;MinWidth=720;MinHeight=480;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Content=ui;
        paper=Part<Canvas>("Paper");brushes=Part<ComboBox>("Brushes");volume=Part<Slider>("Volume");
        core=new Engine(); core.Initialize(Api.Offline);
        Part<TextBlock>("Identity").Text=core.Id;
        foreach(var b in ((IBrushCatalog)core).GetBrushes())
            brushes.Items.Add(new ComboBoxItem{Content=b.Group+"  /  "+b.Name,ToolTip=b.Description});
        brushes.SelectedIndex=Math.Min(3,brushes.Items.Count-1);
        brushes.SelectionChanged+=delegate{Update();};
        volume.ValueChanged+=delegate{Update();};
        Part<Button>("Listen").Click+=delegate{ChangeMode(!live);};
        Part<Button>("Clear").Click+=delegate{paper.Children.Clear();Part<TextBlock>("Hint").Visibility=Visibility.Visible;};
        paper.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
            if(!paper.CaptureMouse())return;
            before=clock.Elapsed.TotalMilliseconds;last=e.GetPosition(paper);down=true;
            Part<TextBlock>("Hint").Visibility=Visibility.Collapsed;Draw(e);
        };
        paper.MouseMove+=delegate(object s,MouseEventArgs e){if(down)Draw(e);};
        paper.MouseLeftButtonUp+=delegate{End();};paper.LostMouseCapture+=delegate{End();};
        Deactivated+=delegate{End();};
        timer.Tick+=delegate{
            if(live&&core.Failed){ChangeMode(false);State("播放设备不可用，已停止试音");return;}
            if(down&&clock.Elapsed.TotalMilliseconds-before>40)core.Process(new PenFrame(clock.Elapsed.TotalMilliseconds,0,force,true));
        };
        Closed+=delegate{timer.Stop();core.Dispose();};
        BuildEditors();Update();State("默认静音   ·   试音只响应画布内的笔画");timer.Start();
    }
    void State(string text){Part<TextBlock>("State").Text=text;}
    void Update(){
        core.Update(new Parameters(brushes.SelectedIndex,volume.Value/100,0,50,50));
        Part<TextBlock>("Gain").Text=volume.Value.ToString("0")+"%";
    }
    void ChangeMode(bool on){
        End();
        var old=(IParameterSet)core;
        var next=new Engine();
        try{
            next.Initialize(on?0:Api.Offline);
            foreach(var v in old.GetControls())((IParameterSet)next).SetValue(v.Key,old.GetValue(v.Key));
        }catch(Exception e){next.Dispose();State(e.Message);return;}
        core.Dispose();core=next;live=on;Update();
        Part<Button>("Listen").Content=on?"停止试音":"开启试音";
        State(on?"试音已开启   ·   在画布上拖动听笔触变化":"已静音");
    }
    double force;
    void Draw(MouseEventArgs e){
        var pt=e.GetPosition(paper);
        double now=clock.Elapsed.TotalMilliseconds;
        double speed=Math.Min(1,(pt-last).Length/Math.Max(1,now-before));
        var points=e.StylusDevice==null?null:e.StylusDevice.GetStylusPoints(paper);
        force=points!=null&&points.Count>0?points[points.Count-1].PressureFactor:.55;
        var f=new PenFrame(now,speed,force,true){
            X=Math.Max(-1,Math.Min(1,pt.X*2/Math.Max(1,paper.ActualWidth)-1)),
            Y=Math.Max(-1,Math.Min(1,pt.Y*2/Math.Max(1,paper.ActualHeight)-1))};
        var result=core.Process(f);
        var line=new System.Windows.Shapes.Line{X1=last.X,Y1=last.Y,X2=pt.X,Y2=pt.Y,
            Stroke=(Brush)ui.Resources["Accent"],StrokeThickness=1+result.Pressure*7,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        if(paper.Children.Count>=5000)paper.Children.RemoveRange(0,250);
        paper.Children.Add(line);
        State(String.Format("{0}   ·   原始笔压 {1:P0}   ·   映射 {2:P0}   ·   笔速 {3:P0}",
            live?"试音中":"已静音",force,result.Pressure,speed));
        last=pt;before=now;
    }
    void End(){
        if(!down)return;
        down=false;
        core.Process(new PenFrame(clock.Elapsed.TotalMilliseconds,0,0,true));
        if(paper.IsMouseCaptured)paper.ReleaseMouseCapture();
    }
    void BuildEditors(){
        var panel=Part<StackPanel>("Controls");string group=null;
        foreach(var parameter in ((IParameterSet)core).GetControls()){
            var p=parameter;
            if(p.Group!=group){
                group=p.Group;
                panel.Children.Add(new TextBlock{Text=group,FontWeight=FontWeights.Bold,
                    Foreground=(Brush)ui.Resources["Accent"],Margin=new Thickness(0,8,0,6)});
            }
            var title=new TextBlock{Text=p.Name,Margin=new Thickness(0,5,0,4)};
            panel.Children.Add(title);
            Action<double> change=delegate(double n){((IParameterSet)core).SetValue(p.Key,n);};
            if(p.Kind==ControlKind.Switch){
                var toggle=new CheckBox{Content="启用",IsChecked=p.Initial==1};
                toggle.Click+=delegate{change(toggle.IsChecked==true?1:0);};panel.Children.Add(toggle);
            }else if(p.Kind==ControlKind.Choice){
                var combo=new ComboBox{ItemsSource=p.Choices,SelectedIndex=(int)p.Initial};
                combo.SelectionChanged+=delegate{change(combo.SelectedIndex);};panel.Children.Add(combo);
            }else{
                var slider=new Slider{Minimum=p.Min,Maximum=p.Max,TickFrequency=p.Step,IsSnapToTickEnabled=true,Value=p.Initial};
                Action refresh=delegate{title.Text=p.Name+"    "+slider.Value.ToString("0.##")+p.Unit;};
                slider.ValueChanged+=delegate{change(slider.Value);refresh();};
                refresh();panel.Children.Add(slider);
            }
        }
    }
    void Test(string output){
        timer.Stop();ui.Measure(new Size(840,580));ui.Arrange(new Rect(0,0,840,580));ui.UpdateLayout();
        var image=new RenderTargetBitmap(840,580,96,96,PixelFormats.Pbgra32);image.Render(ui);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using(var f=File.Create(output))png.Save(f);
        brushes.SelectedIndex=brushes.Items.Count-1;
        var panel=Part<StackPanel>("Controls");
        foreach(var v in panel.Children)if(v is Slider){((Slider)v).Value=130;break;}
        var a=core.Process(new PenFrame(0,.57,.5,true));core.Render(new short[882]);
        if(!a.Active||core.TotalSound!=1||Math.Abs(a.Pressure-.65)>1e-8)throw new Exception("SDK smoke failed");
        Close();
    }
    [STAThread]static int Main(string[] args){
        var app=new Application();var w=new InkDesk();
        if(args.Length==2&&args[0]=="--check"){w.Test(args[1]);return 0;}
        return app.Run(w);
    }
}
