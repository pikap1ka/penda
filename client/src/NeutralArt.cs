// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Media;

namespace Penda {
    // A standalone vector theme. All measurements are in each control's design space.
    static class NeutralArt {
        static readonly Brush Ink=ColorBrush(0x54486F), Slate=ColorBrush(0x776A91),
            Paper=ColorBrush(0xFFFDF7), Mist=ColorBrush(0xE2F4F6), Mint=ColorBrush(0x9AE4D9),
            Teal=ColorBrush(0x247E87), Rose=ColorBrush(0xDF6387), Blush=ColorBrush(0xFFB1BF),
            Sky=ColorBrush(0x7ECFEB), Honey=ColorBrush(0xFFCB79), Cream=ColorBrush(0xFFF1D3);

        static Brush ColorBrush(int rgb){
            var brush=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
            brush.Freeze();
            return brush;
        }
        sealed class Tile {
            readonly Rect bounds;
            readonly DrawingGroup group=new DrawingGroup();
            internal Tile(double width,double height){
                bounds=new Rect(0,0,width,height);
                Add(new RectangleGeometry(bounds),Brushes.Transparent,null,0);
            }
            void Add(Geometry geometry,Brush fill,Brush stroke,double width){
                var pen=stroke==null?null:new Pen(stroke,width){
                    StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round
                };
                group.Children.Add(new GeometryDrawing(fill,pen,geometry));
            }
            internal void Path(string data,Brush fill,Brush stroke=null,double width=0){
                Add(Geometry.Parse(data),fill,stroke,width);
            }
            internal void Line(string data,Brush ink,double width){
                Path(data,null,ink,width);
            }
            internal void Dot(double x,double y,double radius,Brush fill,Brush stroke=null,double width=0){
                Add(new EllipseGeometry(new Point(x,y),radius,radius),fill,stroke,width);
            }
            internal void Box(double x,double y,double w,double h,double radius,Brush fill,Brush stroke=null,double width=0){
                Add(new RectangleGeometry(new Rect(x,y,w,h),radius,radius),fill,stroke,width);
            }
            internal DrawingBrush Paint(){
                var result=new DrawingBrush(group){
                    ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds,Stretch=Stretch.Uniform
                };
                result.Freeze();
                return result;
            }
        }

        internal static ImageSource Icon(){
            var a=new Tile(64,64);
            a.Box(1,1,62,62,16,Ink);
            a.Path("M13 50 L18 28 32 18 46 32 36 46 Z",Cream);
            a.Line("M13 50 L27 36",Ink,3.5);
            a.Dot(28,35,4.8,Ink);
            a.Path("M35 15 L39 11 Q43 7 47 11 L53 17 Q57 21 53 25 L49 29 Z",Mint);
            a.Line("M38 53 L41 53 45 47 49 53 53 53",Blush,3);
            var icon=new DrawingImage(a.Paint().Drawing);
            icon.Freeze();
            return icon;
        }

        static DrawingBrush Title(){
            var a=new Tile(165,73);
            // Keep the upper right clear for the separate edition label.
            a.Line("M6 18 H14 M19 14 V22 M25 9 V27 M31 13 V23 M37 6 V30 M43 12 V24 M49 16 V20 M54 18 H57",Teal,3.5);
            // Geometric uppercase lettering drawn on a 32-unit grid.
            a.Path("M4 67 V35 H18 C34 35 34 58 18 58 H11 V67 Z M11 41 V52 H17 C25 52 25 41 17 41 Z",Ink);
            a.Path("M36 35 H59 V41 H43 V48 H57 V54 H43 V61 H59 V67 H36 Z",Ink);
            a.Path("M66 67 V35 H73 L87 55 V35 H94 V67 H87 L73 47 V67 Z",Ink);
            a.Path("M102 35 H114 C136 35 136 67 114 67 H102 Z M109 41 V61 H114 C126 61 126 41 114 41 Z",Ink);
            a.Path("M132 67 L144 35 H152 L164 67 H156 L154 60 H142 L140 67 Z M144 54 H152 L148 42 Z",Teal);
            return a.Paint();
        }
        static DrawingBrush Banner(){
            // The 239-square canvas starts above the header. The working area is the middle band.
            var a=new Tile(239,239);
            a.Dot(122,119,61,Mist);
            a.Path("M81 166 Q100 181 129 179 Q166 175 181 137 Q162 147 141 148 Q100 148 81 166Z",Mint);
            a.Line("M43 153 H51 Q55 153 57 145 Q62 116 67 151 Q72 179 77 158 Q79 152 90 152",Teal,4.3);
            a.Path("M115 99 L153 61 Q161 53 170 61 L181 72 Q190 81 182 89 L144 127Z",Mint,Ink,4);
            a.Path("M174 68 L181 75 Q186 80 181 87 L145 124 137 116Z",Sky);
            a.Line("M129 94 L156 67 Q160 63 163 65",Paper,4.5);
            a.Path("M89 153 L97 115 117 97 145 125 127 145Z",Cream,Ink,4);
            a.Path("M98 149 L126 143 142 125 132 115 118 138Z",Honey);
            a.Line("M89 153 L114 128",Ink,3.6);
            a.Dot(114,128,6.3,Ink);
            a.Dot(114,128,2.2,Paper);
            a.Path("M109 97 Q106 94 109 91 L113 87 Q116 84 119 87 L155 123 Q158 126 155 129 L151 133 Q148 136 145 133Z",Blush,Ink,3.7);
            a.Line("M119 92 L124 97",Paper,3.2);
            a.Path("M76 77 Q78 88 88 90 Q78 92 76 103 Q74 92 64 90 Q74 88 76 77Z",Honey,Ink,2.6);
            a.Dot(95,72,3,Teal);
            a.Dot(54,113,3.5,Rose);
            a.Line("M154 155 L161 150 M159 164 L171 162 M156 171 L163 175",Teal,3.8);
            return a.Paint();
        }
        static DrawingBrush Thumb(){
            var a=new Tile(46,37);
            a.Box(3.5,5,39,29,14.5,Ink);
            a.Box(3.5,3,39,29,14.5,Paper,Ink,2.5);
            a.Line("M11 17.5 V18 M17 13.5 V21.5 M23 9.5 V25.5 M29 14.5 V20.5 M35 17.5 V18",Teal,3.4);
            return a.Paint();
        }
        static DrawingBrush Speaker(bool mute){
            var a=new Tile(31,27.35);
            a.Path("M4 9 H8 L15 3 Q17 2 17 4 V23 Q17 25 15 24 L8 18 H4 Q2 18 2 16 V11 Q2 9 4 9Z",
                mute?Blush:Mint,Ink,2.3);
            if(mute)a.Line("M21 10 L28 17 M28 10 L21 17",Rose,2.9);
            else a.Line("M21 9 Q25 13.5 21 18 M25 5 Q33 13.5 25 22",Ink,2.3);
            return a.Paint();
        }
        static DrawingBrush Nib(){
            var a=new Tile(35,31);
            a.Path("M4 28 L8 12 16 6 27 17 21 25Z",Cream,Ink,2.4);
            a.Path("M16 6 L19 3 Q21 1 23 3 L30 10 Q32 12 30 14 L27 17Z",Mint,Ink,2.3);
            a.Line("M4 28 L14 18",Ink,2.2);
            a.Dot(14,18,2.8,Ink);
            return a.Paint();
        }
        static DrawingBrush Tablet(){
            var a=new Tile(21,21);
            a.Box(1.7,4.4,17.5,14,2.8,Mist,Ink,1.9);
            a.Line("M5.4 5 V18 M8.8 15 H15",Slate,1.4);
            a.Path("M10 12 L10.7 9 17 2 Q18 1 19 2 Q20 3 19 4 L13 11Z",Honey,Ink,1.5);
            return a.Paint();
        }
        static DrawingBrush Notch(int shape,Brush fill){
            var a=new Tile(22,18);
            if(shape==0)a.Dot(11,9,6,fill,Ink,1.9);
            else if(shape==1)a.Box(5.4,3,11.2,12,3.8,fill,Ink,1.9);
            else a.Path("M9 3 Q11 1 13 3 L17 7 Q19 9 17 11 L13 15 Q11 17 9 15 L5 11 Q3 9 5 7Z",fill,Ink,1.9);
            a.Dot(9.6,7.1,1.55,Paper);
            return a.Paint();
        }
        static readonly string[] Samples={
            "M3 13 C15 13 20 4 39 5",
            "M3 10 C13 -3 25 22 39 7",
            "M3 12 L12 5 H20 L27 12 H39",
            "M3 12 L11 5 15 12 23 5 27 12 37 5",
            "M3 11 C8 1 17 5 13 11 C10 17 6 12 13 10 C21 7 23 11 29 8 L39 6",
            "M3 11 L9 6 10 12 17 5 18 13 23 6 25 11 31 5 32 12 39 7",
            "M3 10 L7 5 10 12 15 4 18 13 22 7 26 14 30 5 33 11 39 6"
        };
        static DrawingBrush Sample(int slot,bool active){
            var a=new Tile(42,18);
            a.Line(Samples[slot],active?Teal:Slate,active?3.8:3.1);
            if(slot>=5){
                a.Dot(4,4,1.4,active?Rose:Slate);
                a.Dot(38,14,1.5,active?Rose:Slate);
            }
            return a.Paint();
        }
        static DrawingBrush Control(int slot){
            var a=new Tile(20,20);
            switch(slot){
                case 27:
                    a.Box(1.8,3,16.4,14,2.6,Mist,Ink,2);
                    a.Line("M2 7 H18",Ink,1.8);
                    break;
                case 28: a.Line("M13.5 3 L6.5 10 13.5 17",Ink,2.5);break;
                case 29: a.Line("M2.5 10 L7.8 15.5 17.5 4.5",Teal,3);break;
                case 30: a.Line("M4.5 4.5 L15.5 15.5 M15.5 4.5 L4.5 15.5",Ink,2.5);break;
                case 31: a.Line("M3 13.5 H17",Ink,2.5);break;
                case 32:
                    a.Line("M2.5 4 H17.5 M2.5 10 H17.5 M2.5 16 H17.5",Ink,1.8);
                    a.Dot(7,4,2.3,Blush,Ink,1.5);
                    a.Dot(13,10,2.3,Mint,Ink,1.5);
                    a.Dot(8,16,2.3,Paper,Ink,1.5);
                    break;
                case 33: a.Line("M3 7 L10 14 17 7",Ink,2.7);break;
                case 34:
                    a.Line("M16.6 7 A7.1 7.1 0 0 0 3.6 6.5 M3.4 13 A7.1 7.1 0 0 0 16.4 13.5",Ink,2.1);
                    a.Line("M17 2.5 V7.4 H12.1 M3 17.5 V12.6 H7.9",Ink,2.1);
                    break;
                case 35:
                    a.Dot(10,10,8.4,Paper,Ink,1.9);
                    a.Line("M7.3 7.3 C7.6 3.8 13.4 4.1 12.8 7.5 C12.4 9.3 10 9.1 10 11.5",Ink,2);
                    a.Dot(10,14.7,1.2,Ink);
                    break;
                case 36: a.Line("M3.5 10 H16.5",Ink,2.3);break;
                case 37: a.Line("M3.5 10 H16.5 M10 3.5 V16.5",Ink,2.3);break;
                default: throw new ArgumentOutOfRangeException("slot");
            }
            return a.Paint();
        }
        internal static DrawingBrush[] Create(){
            var set=new DrawingBrush[38];
            set[0]=Thumb();set[1]=Speaker(false);set[2]=Speaker(true);
            set[3]=Title();set[4]=Banner();set[5]=Nib();set[6]=Tablet();
            for(int i=0;i<3;i++){
                set[7+i]=Notch(i,Blush);
                set[10+i]=Notch(i,Sky);
            }
            for(int i=0;i<7;i++){
                set[13+i]=Sample(i,false);
                set[20+i]=Sample(i,true);
            }
            for(int i=27;i<set.Length;i++)set[i]=Control(i);
            return set;
        }
    }
}
