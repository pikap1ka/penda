// Copyright 2026 pika. SPDX-License-Identifier: Apache-2.0
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using Penda.Contracts;

namespace Penda.Sdk {
    public static class LocalPacks {
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        static readonly UTF8Encoding Strict=new UTF8Encoding(false,true);
        static void Require(bool ok,string msg){if(!ok)throw new InvalidDataException(msg);}
        static string CheckLocal(string input){
            string full=Path.GetFullPath(input);
            Require(full.Length>2&&full[1]==':'&&full.IndexOf(':',2)<0,"请选择本机文件。");
            var drive=new DriveInfo(full.Substring(0,3));
            Require(drive.DriveType==DriveType.Fixed||drive.DriveType==DriveType.Removable,"请选择本地磁盘。");
            string path=full.Substring(0,3);
            foreach(string part in full.Substring(3).Split('\\')){
                path=Path.Combine(path,part);
                try{
                    Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"不支持链接、重解析点或云占位文件。");
                }catch(FileNotFoundException){break;}catch(DirectoryNotFoundException){break;}
            }
            return full;
        }
        static short[] ReadPcm(string path){
            using(var r=new BinaryReader(File.OpenRead(CheckLocal(path)))){
                Stream s=r.BaseStream;
                Require(s.Length>=44&&s.Length<=2000000&&r.ReadUInt32()==0x46464952&&r.ReadUInt32()==s.Length-8&&r.ReadUInt32()==0x45564157,"WAV 文件头或长度错误。");
                int channels=0;
                long offset=-1;
                int bytes=0;
                while(s.Position<s.Length){
                    Require(s.Length-s.Position>=8,"WAV 数据块被截断。");
                    uint id=r.ReadUInt32(),len=r.ReadUInt32();
                    long end=s.Position+len+(len&1);
                    Require(end<=s.Length,"WAV 数据长度无效。");
                    if(id==0x20746D66){
                        Require(channels==0&&len>=16&&r.ReadUInt16()==1,"只支持未压缩 PCM WAV。");
                        channels=r.ReadUInt16();
                        Require((channels==1||channels==2)&&r.ReadUInt32()==44100&&r.ReadUInt32()==88200*channels&&r.ReadUInt16()==2*channels&&r.ReadUInt16()==16,"请使用 44.1 kHz、16 位单声道或双声道 PCM。");
                    }else if(id==0x61746164){
                        Require(offset<0,"WAV 含重复音轨。");
                        offset=s.Position;bytes=(int)len;
                    }
                    s.Position=end;
                }
                Require(channels!=0&&offset>=0&&bytes>0&&bytes%(channels*2)==0,"WAV 缺少有效采样。");
                int frames=bytes/(channels*2);
                Require(frames<=441000,"单个声音文件不能超过 10 秒。");
                var mono=new short[frames];
                s.Position=offset;
                for(int i=0;i<frames;i++){
                    int a=r.ReadInt16();
                    mono[i]=(short)(channels==1?a:(a+r.ReadInt16())/2);
                }
                return mono;
            }
        }
        public static short[][][] ReadWaves(string directory){
            string root=CheckLocal(directory);
            Require(Directory.Exists(root),"找不到素材包目录。");
            var result=new short[3][][];
            int total=0;
            for(int i=0;i<3;i++){
                var items=new List<short[]>();
                string stem=new[]{"down","rub","up"}[i];
                for(int j=0;j<8;j++){
                    string path=CheckLocal(Path.Combine(root,stem+(j==0?"":j.ToString(Invariant))+".wav"));
                    if(!File.Exists(path))continue;
                    try{items.Add(ReadPcm(path));}
                    catch(IOException e){throw new InvalidDataException(Path.GetFileName(path)+" · "+e.Message,e);}
                    catch(InvalidDataException e){throw new InvalidDataException(Path.GetFileName(path)+" · "+e.Message,e);}
                    total++;
                }
                result[i]=items.ToArray();
            }
            Require(total!=0,"未找到 down.wav、rub.wav 或 up.wav。");
            return result;
        }
        static void Key(string key) {
            Require(!String.IsNullOrEmpty(key)&&key.Length<=48,"无效的预设键名。");
            foreach(char c in key)Require((c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9')||c=='.'||c=='_'||c=='-',"无效的预设键名。");
        }
        public static void SavePreset(string file,string brushKey,IDictionary<string,double> values){
            Key(brushKey);
            Require(values!=null&&values.Count<=80,"预设项过多。");
            var rows=new List<string>{"PendaPreset/1",brushKey};
            foreach(var v in values){
                Key(v.Key);Require(!Double.IsNaN(v.Value)&&!Double.IsInfinity(v.Value),"预设参数无效。");
                rows.Add(v.Key+"="+v.Value.ToString("R",Invariant));
            }
            string path=CheckLocal(file);
            string tmp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".tmp");
            try{
                File.WriteAllLines(tmp,rows.ToArray(),Strict);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        public static Dictionary<string,double> LoadPreset(string file,ControlInfo[] controls,out string brushKey){
            byte[] raw;
            using(var r=new BinaryReader(File.OpenRead(CheckLocal(file)))){
                Require(r.BaseStream.Length<=16384,"预设文件过大。");
                raw=r.ReadBytes((int)r.BaseStream.Length);
            }
            string text;
            try{text=Strict.GetString(raw).TrimStart('\uFEFF');}
            catch(DecoderFallbackException e){throw new InvalidDataException("请使用 UTF-8 预设文件。",e);}
            var defs=new Dictionary<string,ControlInfo>(StringComparer.Ordinal);
            var values=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var c in controls){Key(c.Key);defs.Add(c.Key,c);values.Add(c.Key,c.Initial);}
            var seen=new HashSet<string>(StringComparer.Ordinal);
            using(var r=new StringReader(text)){
                Require(r.ReadLine()=="PendaPreset/1","预设格式不兼容。");
                brushKey=r.ReadLine();Key(brushKey);
                string line;
                while((line=r.ReadLine())!=null){
                    string[] s=line.Split('=');
                    Require(s.Length==2&&defs.ContainsKey(s[0])&&seen.Add(s[0]),"存在未知或重复的参数。");
                    var c=defs[s[0]];
                    double value;
                    Require(Double.TryParse(s[1],NumberStyles.Float,Invariant,out value)&&value>=c.Min&&value<=c.Max&&!Double.IsInfinity(value),"参数超出支持范围。");
                    if(c.Kind!=ControlKind.Slider)Require(value==Math.Round(value),"选项值必须为整数。");
                    if(c.Step>0){
                        double z=(value-c.Min)/c.Step;
                        Require(Math.Abs(z-Math.Round(z))<1e-6,"预设参数步长不匹配。");
                    }
                    values[s[0]]=value;
                }
            }
            return values;
        }
    }
}
