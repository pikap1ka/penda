// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Penda.Contracts;

namespace Penda {
    sealed partial class MainWindow {
        void SetControl(ControlInfo info,double value){
            try{
                var control=sound as IParameterSet;
                if(control!=null)control.SetValue(info.Key,value);
                ext.Values[info.Key]=value;
            }catch(Exception error){OutputFailure(error);StudioHint(CoreHost.Explain(error));}
        }
        void BuildEditors(){
            var panel=Ui<StackPanel>("Controls");
            panel.Children.Clear();editors.Clear();
            if(ext.Controls.Length==0){
                panel.Children.Add(new TextBlock{Text="此核心未提供可编辑参数。",Margin=new Thickness(8)});
                return;
            }
            string previous=null;
            foreach(var item in ext.Controls){
                string group=String.IsNullOrWhiteSpace(item.Group)?"常规":item.Group;
                if(group!=previous){
                    panel.Children.Add(new TextBlock{Text=group,FontSize=12.5,FontWeight=FontWeights.Bold,
                        Foreground=new SolidColorBrush(Color.FromRgb(142,100,156)),Margin=new Thickness(5,8,0,3)});
                    previous=group;
                }
                AddEditor(panel,item);
            }
        }
        void AddEditor(Panel panel,ControlInfo item){
            var row=new DockPanel{Height=37,Margin=new Thickness(4,0,9,0)};
            panel.Children.Add(row);
            var name=new TextBlock{Text=item.Name,FontSize=13,Width=122,VerticalAlignment=VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=item.Name};
            row.Children.Add(name);
            double value=ext.Values[item.Key];
            Control editor;
            if(item.Kind==ControlKind.Switch){
                var check=new CheckBox{Style=(Style)root.Resources["SdkSwitch"],IsChecked=value>0,Content=value>0?"开启":"关闭",VerticalAlignment=VerticalAlignment.Center,
                    VerticalContentAlignment=VerticalAlignment.Center,Foreground=(Brush)root.Resources["Ink"],FontSize=13};
                check.Click+=delegate{
                    bool on=check.IsChecked==true;check.Content=on?"开启":"关闭";
                    SetControl(item,on?1:0);
                };
                editor=check;
            }else if(item.Kind==ControlKind.Choice){
                var combo=new ComboBox{Style=(Style)root.Resources["SdkCombo"],ItemsSource=item.Choices,SelectedIndex=(int)value,Height=28,FontSize=13,
                    VerticalContentAlignment=VerticalAlignment.Center};
                combo.SelectionChanged+=delegate{if(combo.SelectedIndex>=0)SetControl(item,combo.SelectedIndex);};
                editor=combo;
            }else{
                var readout=new TextBlock{Width=70,FontSize=12.5,TextAlignment=TextAlignment.Right,
                    TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
                DockPanel.SetDock(readout,Dock.Right);row.Children.Add(readout);
                double step=item.Step>0?item.Step:(item.Max-item.Min)/100;
                var track=new Grid{Margin=new Thickness(-9,0,-7,0)};
                var fill=new ProgressBar{Minimum=item.Min,Maximum=item.Max,Height=7,Margin=new Thickness(10,0,10,0),
                    Foreground=(Brush)root.Resources["Live"]};
                track.Children.Add(fill);
                var slider=new Slider{Minimum=item.Min,Maximum=item.Max,Value=value,TickFrequency=step,
                    SmallChange=step,LargeChange=step*5,IsSnapToTickEnabled=item.Step>0,Height=32,
                    VerticalAlignment=VerticalAlignment.Center};
                Action show=delegate{
                    fill.Value=slider.Value;
                    readout.Text=slider.Value.ToString("0.######")+item.Unit;
                    readout.ToolTip=readout.Text;
                };
                show();
                slider.ValueChanged+=delegate{show();SetControl(item,slider.Value);};
                track.Children.Add(slider);row.Children.Add(track);editor=slider;
            }
            System.Windows.Automation.AutomationProperties.SetName(editor,item.Name);
            editor.ToolTip=item.Key;
            editors.Add(item.Key,editor);
            if(!(editor is Slider))row.Children.Add(editor);
        }
    }
}
