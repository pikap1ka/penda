// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Penda {
    internal struct PressureCurve {
        internal readonly int StartX,X,Y;
        internal static readonly PressureCurve Linear=new PressureCurve(50,50);
        internal static readonly PressureCurve Light=new PressureCurve(25,60);
        static int Bound(int n,int min,int max){return Math.Max(min,Math.Min(max,n));}
        internal PressureCurve(int x,int y):this(x,y,0){}
        PressureCurve(int x,int y,int threshold){X=x;Y=y;StartX=threshold;}
        internal PressureCurve Move(int point,int x,int y){
            if(point==0)return new PressureCurve(X,Y,Bound(x,0,X-1));
            if(point==1)return new PressureCurve(Bound(x,Math.Max(5,StartX+1),95),Bound(y,5,95),StartX);
            return this;
        }
        internal static PressureCurve Load(string[] values){
            int x,y,sx=0;
            if((values.Length!=8&&values.Length!=12)||!int.TryParse(values[6],out x)||!int.TryParse(values[7],out y)||
                x<5||x>95||y<5||y>95)return Linear;
            // Earlier builds saved three extra axes. Only the threshold and middle point are editable now.
            if(values.Length==12&&(!int.TryParse(values[8],out sx)||sx<0||sx>=x))sx=0;
            return new PressureCurve(x,y,sx);
        }
    }

    sealed partial class MainWindow {
        PressureCurve curve=PressureCurve.Linear,savedCurve=PressureCurve.Linear;
        Canvas plot;
        Ellipse signal;
        Thumb[] handles;
        int selectedPoint=1;
        const double Side=140;
        void SetupCurve(){
            plot=Ui<Canvas>("CurvePlot");
            signal=Ui<Ellipse>("CurveSignal");
            handles=new[]{Ui<Thumb>("CurveStart"),Ui<Thumb>("CurveHandle")};
            Ui<Button>("CurveReset").Click+=delegate{
                SetCurve(PressureCurve.Linear);
                impact.Value=70;
                space.Value=72;
            };
            // Only actual handles can initiate drags. Empty chart space has no action.
            for(int i=0;i<handles.Length;i++){
                int point=i;
                var thumb=handles[i];
                thumb.DragStarted+=delegate{plot.Focus();CurveKeys(false);SelectPoint(point);};
                thumb.DragDelta+=delegate(object sender,DragDeltaEventArgs e){
                    // WPF reports movement relative to the original grab within this moving thumb.
                    var center=thumb.TranslatePoint(new Point(thumb.ActualWidth/2,thumb.ActualHeight/2),plot);
                    MovePoint(point,new Point(center.X+e.HorizontalChange,center.Y+e.VerticalChange));
                };
            }
            plot.GotKeyboardFocus+=delegate{CurveKeys(true);};
            plot.LostKeyboardFocus+=delegate{CurveKeys(false);};
            plot.KeyDown+=delegate(object sender,KeyEventArgs e){
                CurveKeys(true);
                int step=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?5:1;
                int x=selectedPoint==0?curve.StartX:curve.X,y=curve.Y;
                e.Handled=true;
                switch(e.Key){
                    case Key.D1:case Key.D2:SelectPoint((int)e.Key-(int)Key.D1);return;
                    case Key.Up:if(selectedPoint==0)return;y+=step;break;
                    case Key.Down:if(selectedPoint==0)return;y-=step;break;
                    case Key.Left:x-=step;break;
                    case Key.Right:x+=step;break;
                    case Key.Home:SetCurve(PressureCurve.Linear);return;
                    default:e.Handled=false;return;
                }
                SetCurve(curve.Move(selectedPoint,x,y),selectedPoint);
            };
            SetCurve(savedCurve);
        }
        void MovePoint(int point,Point pos){
            int x=(int)Math.Round(100*pos.X/Side),y=(int)Math.Round(100-100*pos.Y/Side);
            var next=curve.Move(point,x,y);
            if(next.StartX!=curve.StartX||next.X!=curve.X||next.Y!=curve.Y)SetCurve(next,point);
        }
        void CurveKeys(bool show){
            Ui<Grid>("CurveAxis").Visibility=show?Visibility.Collapsed:Visibility.Visible;
            Ui<TextBlock>("CurveReading").Visibility=Ui<Ellipse>("SelectedHandle").Visibility=
                show?Visibility.Visible:Visibility.Collapsed;
        }
        void SelectPoint(int point){
            selectedPoint=point;
            string label=point==0?"起点   "+curve.StartX+"%  →  0%":
                String.Format("中点   {0}%  →  {1}%",curve.X,curve.Y);
            handles[point].ToolTip=label;
            Ui<TextBlock>("CurveReading").Text=label;
            var ring=Ui<Ellipse>("SelectedHandle");
            Canvas.SetLeft(ring,Canvas.GetLeft(handles[point])+(handles[point].Width-ring.Width)/2);
            Canvas.SetTop(ring,Canvas.GetTop(handles[point])+(handles[point].Height-ring.Height)/2);
            plot.SetValue(System.Windows.Automation.AutomationProperties.ItemStatusProperty,label);
        }
        void SetCurve(PressureCurve value,int point=1){
            curve=value;
            DrawCurve();
            // Keep a generous target around the origin, including beyond the chart border.
            // Trim the vertical overlap only when the middle point is very close to the start.
            double dx=Side*(curve.X-curve.StartX)/100,dy=Side*curve.Y/100;
            double height=dx<28?Math.Min(28,Math.Max(12,Math.Floor(dy))):28;
            for(int i=0;i<handles.Length;i++){
                var h=handles[i];
                h.Clip=height<28?new RectangleGeometry(new Rect(0,(28-height)/2,28,height)):null;
                Canvas.SetLeft(h,Side*(i==0?curve.StartX:curve.X)/100-h.Width/2);
                Canvas.SetTop(h,Side-(i==0?0:dy)-h.Height/2);
            }
            SelectPoint(point);
            signal.Visibility=Visibility.Collapsed;
        }
        void DrawCurve(){
            var points=new PointCollection();
            try{
                using(var probe=sound==null?core.Open(Contracts.Api.Offline,CurrentParameters()):null){
                    if(sound!=null)ApplyParameters();
                    var engine=sound??probe;
                    double start=curve.StartX/100.0;
                    for(int i=0;i<=280;i++){
                        double x=start+(1-start)*(.5-.5*Math.Cos(i*Math.PI/280));
                        double mapped=CoreHost.CheckedPressure(engine.MapPressure(Math.Min(1,x)));
                        points.Add(new Point(x*Side,(1-mapped)*Side));
                    }
                }
                RefreshCore();
            }catch(Exception e){
                points.Clear();
                OutputFailure(e);
            }
            Ui<Polyline>("CurveLine").Points=points;
        }
        void ShowSignal(double p){
            if(p<=0){signal.Visibility=Visibility.Collapsed;return;}
            Canvas.SetLeft(signal,p*Side-signal.Width/2);
            Canvas.SetTop(signal,(1-lastState.Pressure)*Side-signal.Height/2);
            signal.Visibility=Visibility.Visible;
        }
    }
}
