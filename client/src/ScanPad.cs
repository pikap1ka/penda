// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Penda {
    // Pointer events keep the pen away from controls. Only the HID scan counts samples.
    sealed class ScanPad : Border {
        readonly TextBlock instruction;
        readonly Brush idle,down;
        static readonly string[] actions={
            "悬空左右移动，不要触板","悬空上下移动，不要触板",
            "轻压笔尖画小圈","用平时写字的力度画小圈","抬笔后悬空移动"
        };
        internal void ShowStep(int step){
            instruction.Text=step<0?"在这里画几笔，再抬笔悬停":actions[step];
        }
        internal ScanPad(ResourceDictionary resources){
            Visibility=Visibility.Collapsed;
            Height=Math.Max(142,Math.Min(204,SystemParameters.WorkArea.Height-384));
            Margin=new Thickness(0,0,0,12);
            CornerRadius=new CornerRadius(14);
            BorderThickness=new Thickness(1.5);
            idle=(Brush)resources["Live"];down=(Brush)resources["Pink"];
            BorderBrush=idle;
            Background=new SolidColorBrush(Color.FromRgb(248,245,252));
            Cursor=Cursors.Cross;
            var surface=new Grid{IsHitTestVisible=false,Margin=new Thickness(7)};
            var dot=new GeometryDrawing(new SolidColorBrush(Color.FromRgb(224,213,237)),null,
                new EllipseGeometry(new Point(9,9),1,1));
            surface.Background=new DrawingBrush(dot){TileMode=TileMode.Tile,
                ViewboxUnits=BrushMappingMode.Absolute,ViewportUnits=BrushMappingMode.Absolute,
                Viewbox=new Rect(0,0,18,18),Viewport=new Rect(0,0,18,18)};
            var message=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                Background=Background};
            message.Children.Add(new TextBlock{Text="试笔区",FontSize=17,FontWeight=FontWeights.SemiBold,
                HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,5,0,0)});
            instruction=new TextBlock{FontSize=14,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(12,5,12,6)};
            ShowStep(-1);message.Children.Add(instruction);
            surface.Children.Add(message);Child=surface;
            Stylus.SetIsPressAndHoldEnabled(this,false);
            Stylus.SetIsFlicksEnabled(this,false);
            MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(CaptureMouse())BorderBrush=down;
                e.Handled=true;
            };
            MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(IsMouseCaptured)ReleaseMouseCapture();
                e.Handled=true;
            };
            LostMouseCapture+=delegate{BorderBrush=idle;};
            IsVisibleChanged+=delegate{if(!IsVisible&&IsMouseCaptured)ReleaseMouseCapture();};
        }
    }
}
