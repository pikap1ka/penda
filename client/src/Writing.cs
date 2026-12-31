// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using PixelPoint = System.Drawing.Point;
using PixelRect = System.Drawing.Rectangle;
using Path = System.IO.Path;

namespace Penda {
    sealed partial class MainWindow {
        // Kept separate so earlier clients can continue reading the 12-line curve settings.
        string SoundPreferences {
            get { return prefs==null ? null : Path.Combine(Path.GetDirectoryName(prefs),"sound-v1.txt"); }
        }
        void LoadSoundOptions(){
            var file=SoundPreferences;
            if(file==null||!File.Exists(file))return;
            try{
                var lines=File.ReadAllLines(file);
                int hit,width;
                if(lines.Length!=3||!int.TryParse(lines[0],out hit)||!int.TryParse(lines[1],out width)
                    ||hit<0||hit>100||width<0||width>100||(lines[2]!="0"&&lines[2]!="1"))return;
                savedImpact=hit;
                savedSpace=width;
                startWithSound=lines[2]=="1";
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void SaveSoundOptions(){
            string file=SoundPreferences;
            if(file==null)return;
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(temp,new[]{savedImpact.ToString(),savedSpace.ToString(),WritingEnabled?"1":"0"});
                if(File.Exists(file))File.Replace(temp,file,null);
                else File.Move(temp,file);
            }catch(IOException){}catch(UnauthorizedAccessException){}
            finally{
                try{if(File.Exists(temp))File.Delete(temp);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        void EffectLabels(){
            Ui<TextBlock>("ImpactValue").Text=impact.Value+"%";
            Ui<TextBlock>("SpaceValue").Text=space.Value+"%";
        }

        // Temporary input for a muted user may sound only in the pad or a requested diagnostic round.
        bool AllowWriting(bool inPad){
            return WritingEnabled||editing&&(inPad||trial!=null);
        }
        PixelRect TrialArea(PixelPoint point){
            if(!editing||!pad.IsVisible||!(pad.IsMouseOver||pad.IsStylusOver)||WindowFromPoint(point)!=ownHandle)
                return PixelRect.Empty;
            var top=pad.PointToScreen(new Point());
            var bottom=pad.PointToScreen(new Point(pad.ActualWidth,pad.ActualHeight));
            return PixelRect.FromLTRB((int)top.X,(int)top.Y,(int)bottom.X,(int)bottom.Y);
        }
        Canvas ink;
        Polyline line;
        void SetupTrialInk(){
            ink=Ui<Canvas>("PadInk");
            pad.PreviewMouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
                if(Route!="bind"&&countdown==null)AddInk(e.GetPosition(ink));
            };
            pad.PreviewMouseMove+=delegate(object sender,System.Windows.Input.MouseEventArgs e){
                if(line==null)return;
                if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed)AddInk(e.GetPosition(ink));
                else EndInk();
            };
            pad.PreviewMouseLeftButtonUp+=delegate{EndInk();};
            pad.MouseLeave+=delegate{EndInk();};
            pad.LostMouseCapture+=delegate{EndInk();};
        }
        void AddInk(Point p){
            if(line==null){
                Ui<Rectangle>("PadNib").Visibility=Visibility.Collapsed;
                line=new Polyline{
                    Stroke=new SolidColorBrush(Color.FromRgb(183,146,208)),
                    StrokeThickness=3,StrokeLineJoin=PenLineJoin.Round,
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
                };
                ink.Children.Add(line);
                line.Points.Add(new Point(p.X+.05,p.Y));
            }
            if(line.Points.Count>=1024)line.Points.RemoveAt(0);
            line.Points.Add(p);
        }
        void EndInk(){
            var stroke=line;
            if(stroke==null)return;
            line=null;
            var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(430)){BeginTime=TimeSpan.FromMilliseconds(300)};
            fade.Completed+=delegate{
                ink.Children.Remove(stroke);
                if(ink.Children.Count==0)Ui<Rectangle>("PadNib").Visibility=Visibility.Visible;
            };
            stroke.BeginAnimation(OpacityProperty,fade);
        }
        void ClearTrialInk(){
            line=null;
            ink.Children.Clear();
            Ui<Rectangle>("PadNib").Visibility=Visibility.Visible;
        }
    }
}
