// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Penda {
    sealed partial class Tablet {
        static readonly Dictionary<uint,List<Tablet>> index,passive;
        static readonly List<Tablet> entries;
        internal static readonly Tablet Q8W;
        static readonly Tablet kamvasPen;
        internal static readonly string DatabaseStatus;

        // One snapshot per process. Never publish valid prefixes of a broken database.
        static Tablet(){
            var data=new Database();
            try{
                string location=typeof(Tablet).Assembly.Location;
                Require(!String.IsNullOrEmpty(location)&&Path.IsPathRooted(location));
                string root=Path.Combine(Path.GetDirectoryName(location),"DeviceDatabase");
                Require((File.GetAttributes(root)&FileAttributes.ReparsePoint)==0);
                data.Read(root,"Tablets.txt");
                data.Read(root,"Passive.txt");
                data.Read(root,"Special.txt");
                DatabaseStatus="设备库已加载。";
            }catch(Exception e){
                string reason=e is FileNotFoundException||e is DirectoryNotFoundException?"缺失":
                    e is InvalidDataException||e is DecoderFallbackException?"格式错误":"无法读取";
                DatabaseStatus=data.FileName+(data.Line==0?"":" 第 "+data.Line+" 行")+" "+reason+
                    "。已停用设备库，仍可使用通用 HID 和本地适配。请修复后重启。";
                data=new Database();
            }
            index=data.Index;entries=data.Entries;passive=data.PassiveIndex;
            Q8W=data.Q8;kamvasPen=data.Kamvas;
        }

        static void Require(bool condition){
            if(!condition)throw new InvalidDataException();
        }
        static int Positive(string s){
            int n;
            if(s.Length>8||!Int32.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out n)||n<=0)
                throw new InvalidDataException();
            return n;
        }
        static bool Label(string s,int max){
            if(s.Length==0||s.Length>max||s.Trim()!=s||s.Contains("..")||s.Contains("//")||
               s.StartsWith("/",StringComparison.Ordinal)||s.EndsWith("/",StringComparison.Ordinal))return false;
            bool word=false;
            foreach(char c in s){
                if(Char.IsLetterOrDigit(c))word=true;
                else if(" ()-./_&+".IndexOf(c)<0)return false;
            }
            return word;
        }
        static void CheckTag(string s){
            Require(s.Length>=1&&s.Length<=32);
            foreach(char c in s)Require(c>='A'&&c<='Z'||c>='a'&&c<='z'||c>='0'&&c<='9'||c=='_');
        }
        static uint Id(string s){
            uint id;
            if(s.Length!=8||!UInt32.TryParse(s,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out id))
                throw new InvalidDataException();
            uint vid=id>>16,pid=id&65535;
            Require(vid>0&&vid<65535&&pid>0&&pid<65535);
            return id;
        }

        // Only formats already implemented by the fixed decoders can be selected.
        // Length is a profile property. W and I also allow a prefixed 193-byte report.
        bool PassiveLength(){
            switch(Layout){
                case 'E': return Length==10;
                case 'G': return Length==12||Length==14;
                case 'H': return Length==8||Length==12;
                case 'I': case 'W': return Length==192;
                case 'K': case 'Z': return Length==14;
                case 'L': return Length==9;
                case 'P': return Length==10||Length==12||Length==14;
                case 'V': case 'T': return Length==13;
                case 'X': return Length==8||Length==10||Length==12||Length==14;
                default: return false;
            }
        }
        void CheckLayout(int vendor){
            if(Passive){
                Require(PassiveLength());
                switch(vendor){
                    case 0x0531: Require(Layout=='W');break;
                    case 0x056a: Require(Layout=='W'||Layout=='I');break;
                    case 0x256c: Require(Layout=='H'||Layout=='G'||Layout=='K');break;
                    case 0x28bd: Require("XPEZ".IndexOf(Layout)>=0);break;
                    case 0x2feb: Require("LTV".IndexOf(Layout)>=0);break;
                    default: throw new InvalidDataException();
                }
            }else{
                if(Layout==0)return;
                Require(vendor==0x056a&&(Layout=='C'||Layout=='I')&&Length==0||
                        vendor==0x256c&&Layout=='U'&&Length==0||
                        vendor==0x28bd&&Layout=='X'&&(Length==8||Length==10||Length==12));
            }
            int maxX=65535,maxY=65535;
            if("IWTV".IndexOf(Layout)>=0||("XPZ".IndexOf(Layout)>=0&&Length>=12))maxX=maxY=0xffffff;
            else if(Layout=='G')maxX=maxY=0x1ffff;
            else if(Layout=='U'||Layout=='K')maxX=0x1ffff;
            Require(MaxX<=maxX&&MaxY<=maxY&&Maximum<=(Layout=='P'?8191:Layout=='Z'?16383:65535));
        }

        sealed class Database {
            internal readonly Dictionary<uint,List<Tablet>> Index=new Dictionary<uint,List<Tablet>>();
            internal readonly Dictionary<uint,List<Tablet>> PassiveIndex=new Dictionary<uint,List<Tablet>>();
            internal readonly List<Tablet> Entries=new List<Tablet>();
            internal Tablet Q8,Kamvas;
            internal string FileName="DeviceDatabase";
            internal int Line;

            static string ReadText(string path){
                Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0);
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    long size=stream.Length;
                    Require(size<=1024*1024);
                    var bytes=new byte[(int)size];
                    int offset=0;
                    while(offset<bytes.Length){
                        int count=stream.Read(bytes,offset,bytes.Length-offset);
                        Require(count>0);
                        offset+=count;
                    }
                    Require(stream.ReadByte()==-1);
                    string text=new UTF8Encoding(false,true).GetString(bytes);
                    if(text.Length>0&&text[0]=='\ufeff')text=text.Substring(1);
                    text=text.Replace("\r\n","\n");
                    Require(text.IndexOf('\r')<0);
                    return text;
                }
            }
            internal void Read(string root,string name){
                FileName=name;Line=0;
                bool special=name=="Special.txt",isPassive=name=="Passive.txt";
                var seen=new HashSet<string>(StringComparer.Ordinal);
                using(var input=new StringReader(ReadText(Path.Combine(root,name)))){
                    string line;
                    while((line=input.ReadLine())!=null){
                        Line++;
                        Require(Line<=8192&&line.Length<=1024);
                        foreach(char c in line){
                            var category=Char.GetUnicodeCategory(c);
                            Require(!Char.IsControl(c)&&category!=UnicodeCategory.Format&&
                                category!=UnicodeCategory.LineSeparator&&category!=UnicodeCategory.ParagraphSeparator);
                        }
                        if(String.IsNullOrWhiteSpace(line)||line.TrimStart().StartsWith("#",StringComparison.Ordinal))continue;
                        Require(seen.Count<4096&&seen.Add(line));
                        string[] f=line.Split('|');
                        Require(f.Length==(special?8:7));
                        string option=null;
                        if(special){
                            option=f[0];
                            Array.Copy(f,1,f,0,7);
                        }
                        Require(Label(f[0],40)&&Label(f[1],64)&&(f[2]==""||Label(f[2],96)));
                        Require(f[3]=="T"||f[3]=="D");
                        if(f[5].Length!=0){
                            var tags=f[5].Split(',');
                            Require(tags.Length<=(isPassive||special?1:16));
                            var unique=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach(string tag in tags){CheckTag(tag);Require(unique.Add(tag));}
                        }
                        var item=new Tablet(f,isPassive||option=="KamvasPen");
                        string[] ids=f[4].Split(',');
                        Require(ids.Length<=(isPassive||special?1:16));
                        var keys=new HashSet<uint>();
                        foreach(string code in ids){
                            uint key=Id(code);
                            Require(keys.Add(key));
                            item.CheckLayout((int)(key>>16));
                            if(special){
                                if(option=="Q8W"){
                                    Require(Q8==null&&key==0x28bd0946&&f[3]=="T"&&f[5]==""&&item.Layout==0);
                                    Q8=item;
                                }else{
                                    Require(option=="KamvasPen"&&Kamvas==null&&key==0x256c2009&&f[3]=="D"&&
                                        item.Firmware.Length==1&&item.Layout=='K');
                                    Kamvas=item;
                                }
                                continue;
                            }
                            Require(item.Layout!='K');
                            var table=isPassive?PassiveIndex:Index;
                            List<Tablet> group;
                            if(!table.TryGetValue(key,out group))table.Add(key,group=new List<Tablet>());
                            group.Add(item);
                        }
                        if(!special&&!isPassive)Entries.Add(item);
                    }
                }
                Require(special||seen.Count>0);
            }
        }
    }
}
