// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Security.Cryptography;

namespace Penda {
    // Optional precomputed data. A checkout without these files uses the
    // built-in synthesizer by passing a null provider for the entire process.
    static class OptionalSounds {
        internal static readonly Func<string,Stream> Open = Load();
        static byte[] Read(string folder,string name,int length,string sha256){
            string file=Path.Combine(folder,name);
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(stream.Length!=length)throw new InvalidDataException();
                byte[] data=new byte[length];
                int pos=0;
                while(pos<length){
                    int n=stream.Read(data,pos,length-pos);
                    if(n==0)throw new EndOfStreamException();
                    pos+=n;
                }
                if(stream.ReadByte()!=-1)throw new InvalidDataException();
                using(var h=SHA256.Create()){
                    if(BitConverter.ToString(h.ComputeHash(data)).Replace("-","")!=sha256)
                        throw new InvalidDataException();
                }
                return data;
            }
        }

        static Func<string,Stream> Load(){
            try{
                string path=typeof(OptionalSounds).Assembly.Location;
                if(String.IsNullOrEmpty(path)||!Path.IsPathRooted(path))return null;
                string folder=Path.Combine(Path.GetDirectoryName(path),"Sounds");
                if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)return null;
                byte[] honey=Read(folder,"Honey.pcm",211680,"317529F8ADE394BAC3C3EF5184AB389E91800F423DE5B3C67F2F716E861E572E");
                byte[] soft=Read(folder,"SoftContacts.pcm",296352,"0E8BDB967F7C5EA6781334650EE7EC5902ED1425B93055A4D8A7D34123CD4EEA");
                byte[] nylon=Read(folder,"Nylon.csv",36742,"27C12248B08E6A34EDE981F93146A46FEEC1F3EF056C5B690083488D64FDFC58");
                return delegate(string name){
                    switch(name){
                        case "Honey.pcm":return new MemoryStream(honey,false);
                        case "SoftContacts.pcm":return new MemoryStream(soft,false);
                        case "Nylon.csv":return new MemoryStream(nylon,false);
                        default:throw new FileNotFoundException("未知的音库文件。");
                    }
                };
            }catch(IOException){return null;}
            catch(InvalidDataException){return null;}
            catch(UnauthorizedAccessException){return null;}
            catch(System.Security.SecurityException){return null;}
            catch(CryptographicException){return null;}
        }
    }
}
