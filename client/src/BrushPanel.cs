// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Penda.Contracts;
using Penda.Sdk;

namespace Penda {
    sealed partial class MainWindow {
        ExtensionState ext;
        int page,savedSlot;
        bool repaging,studioSync,sorted,cachedOrder;
        int cachedGroup=-1;
        string savedFolder;
        short[][][] savedLayers;
        Dictionary<string,double> savedValues;
        readonly List<int> visibleBrushes=new List<int>();
        readonly Dictionary<string,Control> editors=new Dictionary<string,Control>();
        int BrushSlot{get{return Math.Min(ext.Brushes.Length-1,page*7+(int)Math.Round(texture.Value));}}
        int PageSize{get{return Math.Min(7,ext.Brushes.Length-page*7);}}
        int Pages{get{return (ext.Brushes.Length+6)/7;}}
        string PageLabel{get{return (page+1)+" / "+Pages;}}
        BrushInfo CurrentBrush{get{return ext.Brushes[BrushSlot];}}
        static string ShortName(string text,int max){
            var s=new StringInfo(text);
            return s.LengthInTextElements<=max?text:s.SubstringByTextElements(0,max-1)+"…";
        }
        static string BrushGroup(BrushInfo row){return String.IsNullOrWhiteSpace(row.Group)?"其他":row.Group;}
        static string BrushDetails(BrushInfo row){
            return row.Name+" · "+BrushGroup(row)+(String.IsNullOrWhiteSpace(row.Description)?"":"\n"+row.Description);
        }
        void LoadExtensions(){
            ext=core.Extensions;
            int index=ext.Read((int)Math.Round(texture.Value));
            PositionShortcuts(index);
            SnapshotExtensions();
        }
        void SnapshotExtensions(){
            savedSlot=BrushSlot;
            savedValues=new Dictionary<string,double>(ext.Values,StringComparer.Ordinal);
            savedLayers=ext.Samples;savedFolder=ext.WavePath;
        }
        bool SaveExtensions(bool interactive){
            if(!ext.Enabled)return true;
            try{ext.Write(BrushSlot);SnapshotExtensions();return true;}
            catch(Exception e){
                core.LogFailure("brush-settings",e);
                if(!simulate&&interactive)MessageBox.Show(this,CoreHost.Explain(e),"无法保存笔触设置");
                return false;
            }
        }
        void RestoreExtensions(){
            if(!ext.Enabled)return;
            try{
                if(ext.HasBank&&ext.Samples!=savedLayers)ext.ChangeBank(sound,savedFolder,savedLayers);
                ext.ChangeValues(sound,new Dictionary<string,double>(savedValues,StringComparer.Ordinal));
                SelectBrush(savedSlot);
                BuildEditors();RefreshSamples();
            }catch(Exception e){OutputFailure(e);}
        }
        void Flip(int delta){
            if(Pages<=1)return;
            int next=(page+delta+Pages)%Pages;
            SelectBrush(next*7);
        }
        void PositionShortcuts(int index){
            repaging=true;
            try{
                page=index/7;
                int count=PageSize;
                double edge=205.0/count;
                var track=Ui<Border>("TextureTrack");
                track.Visibility=count==1?Visibility.Hidden:Visibility.Visible;
                track.Margin=new Thickness(count==7?29:edge,0,count==7?29:edge,0);
                texture.Margin=new Thickness(count==7?6:edge-23,0,count==7?6:edge-23,0);
                texture.Maximum=Math.Max(1,count-1);
                texture.IsEnabled=count>1;
                texture.Value=index%7;
                Ui<UniformGrid>("Notches").Columns=count;
                Ui<UniformGrid>("Choices").Columns=count;
            }finally{repaging=false;}
        }
        void SelectBrush(int index){
            if(index<0||index>=ext.Brushes.Length)return;
            PositionShortcuts(index);
            dirty=true;Labels();ParametersChanged();
        }
        void RefreshCatalog(){
            Ui<StackPanel>("HomePages").Visibility=Pages>1?Visibility.Visible:Visibility.Collapsed;
            Ui<Button>("HomePage").Content=PageLabel;
            if(!ext.Enabled||studioSync)return;
            BindBrushChoices();
        }
        void BindBrushChoices(){
            var group=Ui<ComboBox>("BrushGroup");
            var chooser=Ui<ComboBox>("BrushChoice");
            studioSync=true;
            try{
                if(group.SelectedIndex>0&&BrushGroup(CurrentBrush)!=(string)group.SelectedItem)group.SelectedIndex=0;
                if(cachedGroup!=group.SelectedIndex||cachedOrder!=sorted){
                    cachedGroup=group.SelectedIndex;cachedOrder=sorted;
                    visibleBrushes.Clear();
                    for(int i=0;i<ext.Brushes.Length;i++)
                        if(group.SelectedIndex<=0||BrushGroup(ext.Brushes[i])==(string)group.SelectedItem)visibleBrushes.Add(i);
                    if(sorted)visibleBrushes.Sort(delegate(int a,int b){
                        int cmp=String.Compare(ext.Brushes[a].Name,ext.Brushes[b].Name,StringComparison.CurrentCulture);
                        return cmp!=0?cmp:a.CompareTo(b);
                    });
                    chooser.Items.Clear();
                    foreach(var index in visibleBrushes){
                        var b=ext.Brushes[index];
                        chooser.Items.Add(new ComboBoxItem{Content=(index+1)+"  "+ShortName(b.Name,10),ToolTip=BrushDetails(b)});
                    }
                }
                chooser.SelectedIndex=visibleBrushes.IndexOf(BrushSlot);
                chooser.ToolTip=BrushDetails(CurrentBrush);
                var detail=Ui<TextBlock>("BrushDetail");
                detail.Text=BrushGroup(CurrentBrush)+" · "+(String.IsNullOrWhiteSpace(CurrentBrush.Description)?CurrentBrush.Name:CurrentBrush.Description);
                detail.ToolTip=BrushDetails(CurrentBrush);
            }finally{studioSync=false;}
        }
        void SetupExtensionPanel(){
            Ui<Button>("HomePrevious").Click+=delegate{Flip(-1);};
            Ui<Button>("HomeNext").Click+=delegate{Flip(1);};
            Ui<Button>("HomePage").Click+=delegate{OpenSettings();ShowStudio();};
            Ui<Button>("OpenStudio").Click+=delegate{ShowStudio();};
            Ui<Button>("StudioBack").Click+=delegate{SettingsView(true);};
            Ui<Button>("SaveStudio").Click+=delegate{FinishSettings(true);};
            Ui<Button>("CancelStudio").Click+=delegate{FinishSettings(false);};
            Ui<ComboBox>("BrushGroup").SelectionChanged+=delegate{
                if(studioSync)return;
                var group=Ui<ComboBox>("BrushGroup");
                if(group.SelectedIndex>0){
                    string name=(string)group.SelectedItem;
                    if(BrushGroup(CurrentBrush)!=name){SelectBrush(Array.FindIndex(ext.Brushes,b=>BrushGroup(b)==name));return;}
                }
                BindBrushChoices();
            };
            Ui<ComboBox>("BrushChoice").SelectionChanged+=delegate{
                int picked=Ui<ComboBox>("BrushChoice").SelectedIndex;
                if(!studioSync&&picked>=0&&picked<visibleBrushes.Count)SelectBrush(visibleBrushes[picked]);
            };
            Ui<Button>("BrushSort").Click+=delegate{
                sorted=!sorted;Ui<Button>("BrushSort").Content=sorted?"核心顺序":"名称排序";
                BindBrushChoices();
            };
            foreach(string id in new[]{"Values","Samples","Meters"}){
                string name=id;
                Ui<RadioButton>(name+"Tab").Checked+=delegate{StudioTab(name);};
            }
            Ui<Button>("Defaults").Click+=delegate{EditAction(delegate{
                ext.ChangeValues(sound,ext.Defaults());BuildEditors();StudioHint("已恢复默认参数，保存设置后保留。");
            });};
            Ui<Button>("ChooseSamples").Click+=delegate{
                if(simulate)return;
                using(var dialog=new System.Windows.Forms.FolderBrowserDialog{Description="选择本机 WAV 素材目录",ShowNewFolderButton=false}){
                    if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK)EditAction(delegate{SelectSamples(dialog.SelectedPath);});
                }
            };
            Ui<Button>("ClearSamples").Click+=delegate{EditAction(delegate{SelectSamples(null);});};
            Ui<Button>("LoadPreset").Click+=delegate{
                if(simulate)return;
                var dialog=new Microsoft.Win32.OpenFileDialog{Filter="笔触预设|*.pendapreset",CheckFileExists=true};
                if(dialog.ShowDialog(this)==true)EditAction(delegate{ImportPreset(dialog.FileName);});
            };
            Ui<Button>("SavePreset").Click+=delegate{
                if(simulate)return;
                var dialog=new Microsoft.Win32.SaveFileDialog{Filter="笔触预设|*.pendapreset",DefaultExt=".pendapreset",FileName="Brush-"+CurrentBrush.Key};
                if(dialog.ShowDialog(this)==true)EditAction(delegate{ExportPreset(dialog.FileName);});
            };
            ResetExtensionPanel();
        }
        void ResetExtensionPanel(){
            Ui<UniformGrid>("SettingsTabs").Columns=ext.Enabled?4:3;
            Ui<Button>("OpenStudio").Visibility=ext.Enabled?Visibility.Visible:Visibility.Collapsed;
            if(!ext.Enabled){
                if(editing)SettingsView(true);
                return;
            }
            Ui<TextBlock>("StudioTitle").Text="笔触参数 · "+core.Id;
            cachedGroup=-1;
            var groups=Ui<ComboBox>("BrushGroup");
            studioSync=true;
            try{
                groups.Items.Clear();groups.Items.Add("全部分组");
                var seen=new HashSet<string>();
                foreach(var row in ext.Brushes)if(seen.Add(BrushGroup(row)))groups.Items.Add(BrushGroup(row));
                groups.SelectedIndex=0;
            }finally{studioSync=false;}
            Ui<RadioButton>("SamplesTab").IsEnabled=ext.HasBank;
            Ui<Button>("Defaults").IsEnabled=ext.Controls.Length>0;
            BuildEditors();RefreshSamples();BindBrushChoices();
        }
        void ShowStudio(){
            if(!ext.Enabled||!editing)return;
            Ui<Grid>("Settings").Visibility=Visibility.Collapsed;
            Ui<Grid>("StudioHost").Visibility=Visibility.Visible;
            Ui<Button>("SaveStudio").IsEnabled=pending!="bind";
            Ui<RadioButton>("ValuesTab").IsChecked=true;
            Ui<ScrollViewer>("ValuesPage").ScrollToHome();
            StudioHint(ext.Notice??"书写时参数即时生效。保存后保留，取消可还原本次编辑。");
            BindBrushChoices();
        }
        void StudioTab(string name){
            foreach(string id in new[]{"Values","Samples","Meters"})
                Ui<FrameworkElement>(id+"Page").Visibility=name==id?Visibility.Visible:Visibility.Collapsed;
            if(name=="Meters")try{RefreshMeters();}catch(Exception error){OutputFailure(error);StudioHint(CoreHost.Explain(error));}
        }
        void StudioHint(string text){Ui<TextBlock>("StudioHint").Text=text;}
        void EditAction(Action action){
            try{action();}
            catch(Exception e){
                var error=CoreHost.Explain(e);
                StudioHint(error);
                if(!simulate)MessageBox.Show(this,error,"未完成本地操作");
            }
        }
        void SelectSamples(string folder){
            if(folder!=null)folder=CoreImage.LocalPath(folder);
            var samples=folder==null?null:LocalPacks.ReadWaves(folder);
            ext.ChangeBank(sound,folder,samples);
            RefreshSamples();StudioHint(folder==null?"已恢复内置素材。":"已加载本地素材，保存设置后记住本目录。");
        }
        void RefreshSamples(){
            var path=Ui<TextBlock>("SampleFolder");
            path.Text=ext.WavePath??"使用核心内置素材";path.ToolTip=path.Text;
            var bank=ext.Samples;
            Ui<TextBlock>("SampleCount").Text=bank==null?"未启用外部音频":
                String.Format("落笔 {0} 段    摩擦 {1} 段    抬笔 {2} 段",bank[0].Length,bank[1].Length,bank[2].Length);
            Ui<Button>("ClearSamples").IsEnabled=bank!=null;
        }
        void ExportPreset(string file){
            if(!String.Equals(Path.GetExtension(file),".pendapreset",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请使用 .pendapreset 扩展名。");
            LocalPacks.SavePreset(file,CurrentBrush.Key,ext.Values);
            StudioHint("已导出笔触标识和参数。");
        }
        void ImportPreset(string file){
            string key;
            var values=LocalPacks.LoadPreset(file,ext.Controls,out key);
            int index=ext.Index(key);
            if(index<0)throw new InvalidDataException("此预设的笔触标识与当前核心不匹配。");
            ext.ChangeValues(sound,values);SelectBrush(index);BuildEditors();
            StudioHint("已导入预设，当前素材目录不变。");
        }
        void RefreshMeters(){
            if(Ui<Grid>("StudioHost").Visibility!=Visibility.Visible||Ui<RadioButton>("MetersTab").IsChecked!=true)return;
            var sb=new StringBuilder();
            sb.AppendLine(core.Label);
            if(sound==null)sb.Append("当前未开启书写音。");
            else{
                sb.AppendLine(LastFrame()).AppendLine(sound.Status);
                var meters=sound as ICoreMeters;
                if(meters!=null){
                    var values=meters.ReadMeters();
                    if(values!=null)for(int i=0;i<Math.Min(128,values.Length);i++)
                        sb.Append(values[i].Name).Append("   ").AppendLine(values[i].Value);
                }
            }
            Ui<TextBlock>("MeterText").Text=sb.ToString();
        }
    }
}
