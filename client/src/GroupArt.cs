// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Penda {
    static class DisplayArt {
        static readonly DrawingBrush[] images;
        static readonly ImageSource windowIcon;

        static DisplayArt(){
            try {
                // Use the same verified bytes throughout. Never mix the two artwork sets.
                string location=typeof(DisplayArt).Assembly.Location;
                if(string.IsNullOrEmpty(location))throw new FileNotFoundException();
                string folder=Path.Combine(Path.GetDirectoryName(location),"Artwork");
                CheckAttributes(folder,true);
                byte[] small=ReadFile(folder,"UI.1",32769,"35E6DD9C326FF24125F9C3A412610A314BBAC31C201C056EEC4B24F692C389C7");
                byte[] large=ReadFile(folder,"UI.2",70275,"F2AC17CD8FD9E9BF9C9D66459FA9B56EE9A6F2D2A35ED1F14ECCB2BE65079C9D");
                byte[] ico=ReadFile(folder,"Penda.ico",24101,"20C0B3CBCFB506E7A0E8F721DA1CD20CBD7980F98B030BEE7AEE784FBD7494E0");
                double dpi;
                using(var graphics=System.Drawing.Graphics.FromHwnd(IntPtr.Zero))dpi=graphics.DpiX;
                images=ReadAtlas(dpi<=100?small:large);
                using(var stream=new MemoryStream(ico,false)){
                    var frames=new IconBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames;
                    if(frames.Count==0)throw new InvalidDataException();
                    windowIcon=frames[frames.Count-1];
                    windowIcon.Freeze();
                }
            } catch(Exception error) {
                if(error is OutOfMemoryException||error is StackOverflowException||error is AccessViolationException)throw;
                images=NeutralArt.Create();
                windowIcon=NeutralArt.Icon();
            }
        }
        static void CheckAttributes(string path,bool directory){
            var flags=File.GetAttributes(path);
            bool isDirectory=(flags&FileAttributes.Directory)!=0;
            if(isDirectory!=directory||
               (flags&(FileAttributes.ReparsePoint|FileAttributes.Device|FileAttributes.Offline))!=0)
                throw new InvalidDataException();
        }
        static byte[] ReadFile(string folder,string name,int length,string expected){
            string path=Path.Combine(folder,name);
            CheckAttributes(path,false);
            byte[] data=new byte[length];
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(file.Length!=length)throw new InvalidDataException();
                int offset=0;
                while(offset<length){
                    int count=file.Read(data,offset,length-offset);
                    if(count==0)throw new EndOfStreamException();
                    offset+=count;
                }
                if(file.ReadByte()!=-1)throw new InvalidDataException();
            }
            using(var sha=SHA256.Create()){
                if(BitConverter.ToString(sha.ComputeHash(data)).Replace("-","")!=expected)
                    throw new InvalidDataException();
            }
            return data;
        }
        static DrawingBrush[] ReadAtlas(byte[] bytes){
            var result=new DrawingBrush[43];
            using(var stream=new MemoryStream(bytes,false))
            using(var input=new BinaryReader(new DeflateStream(stream,CompressionMode.Decompress))){
                for(int n=0;n<result.Length;n++){
                    int width=input.ReadUInt16(),height=input.ReadUInt16();
                    if(width<1||height<1||width>512||height>512)throw new InvalidDataException();
                    byte[] pixels=input.ReadBytes(width*height*4);
                    if(pixels.Length!=width*height*4)throw new EndOfStreamException();
                    var bitmap=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,pixels,width*4);
                    var visual=new ImageDrawing(bitmap,new Rect(0,0,width,height));
                    RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
                    result[n]=new DrawingBrush(visual){Stretch=Stretch.Uniform};
                    result[n].Freeze();
                }
                if(input.BaseStream.ReadByte()!=-1)throw new InvalidDataException();
            }
            return result;
        }
        internal static ImageSource WindowIcon(){return windowIcon;}
        internal static DrawingBrush One(int n){return images[n];}
        internal static DrawingBrush[] Series(int start,int count){
            var set=new DrawingBrush[count];
            Array.Copy(images,start,set,0,count);
            return set;
        }
    }
    sealed partial class MainWindow {
        internal static readonly DrawingBrush PandaFace=DisplayArt.One(0);
        internal static readonly DrawingBrush SpeakerInk=DisplayArt.One(1);
        internal static readonly DrawingBrush MutedSpeaker=DisplayArt.One(2);
        internal static readonly DrawingBrush LogoInk=DisplayArt.One(3);
        internal static readonly DrawingBrush Hood=DisplayArt.One(4);
        internal static readonly DrawingBrush Nib=DisplayArt.One(5);
        internal static readonly DrawingBrush TabletInk=DisplayArt.One(6);
        internal static readonly DrawingBrush[] pinkMarks=DisplayArt.Series(7,3);
        internal static readonly DrawingBrush[] blueMarks=DisplayArt.Series(10,3);
        internal static readonly DrawingBrush[] normalMarks=DisplayArt.Series(13,7);
        internal static readonly DrawingBrush[] activeMarks=DisplayArt.Series(20,7);
    }
    static class PencilIcons {
        internal static readonly DrawingBrush Check=DisplayArt.One(29);
        internal static readonly DrawingBrush Close=DisplayArt.One(30);
        internal static readonly DrawingBrush Minimize=DisplayArt.One(31);
        internal static readonly DrawingBrush Settings=DisplayArt.One(32);
        internal static readonly DrawingBrush Expand=DisplayArt.One(33);
        internal static readonly DrawingBrush Reconnect=DisplayArt.One(34);
    }
}
