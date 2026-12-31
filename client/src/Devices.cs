// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Penda {
    sealed class DeviceChoice {
        public string Name {get;private set;}
        public readonly string Id,Model,Recognized;
        public readonly Tablet Profile;
        public readonly int Maximum;
        public readonly bool Custom;
        public DeviceChoice(string id,string name,string model="",int maximum=0,string recognized="",Tablet profile=null,bool custom=false){
            Custom=custom;
            Id=id;Name=name;Model=model;Maximum=maximum;Recognized=recognized;Profile=profile;
        }
        public static string Key(string kind,string path){
            if(String.IsNullOrEmpty(path))return null;
            using(var hash=SHA256.Create()){
                var data=hash.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
                return kind+"-"+BitConverter.ToString(data,0,16).Replace("-","");
            }
        }
        public static bool Valid(string id){
            if(id=="auto"||id=="compat"||id=="wintab")return true;
            if(String.IsNullOrEmpty(id)||(!id.StartsWith("speed-")&&!id.StartsWith("hid-")))return false;
            string code=id.Substring(id.IndexOf('-')+1);
            return code.Length==32&&Array.TrueForAll(code.ToCharArray(),Uri.IsHexDigit);
        }
        public static bool SpeedOnly(string id){return id=="compat"||id=="bind"||id.StartsWith("speed-");}
    }

    sealed partial class MainWindow {
        string chosen="auto",pending,beforeBinding;
        bool editing,listing,resumeWriting,previousAssist,applying;
        int previousOutput;
        ComboBox choicesBox;
        Button moreInterfaces;
        bool expandedInterfaces;
        List<DeviceChoice> allChoices=new List<DeviceChoice>();
        readonly List<Tablet> identified=new List<Tablet>();
        readonly List<Tablet> missingInterface=new List<Tablet>();
        bool Compatible {get{return DeviceChoice.SpeedOnly(Route);}}
        string Route {get{return editing?pending:chosen;}}
        bool UseWinTab {get{return Route=="wintab";}}
        bool UsePointer {get{return Compatible||Route=="auto"||(Dedicated&&speedAssist);}}
        string InputStatus {
            get{
                if(simulate)return "模拟输入";
                if(Compatible&&!cursor)return "输入未连接";
                if(Route=="bind")return "等待绑定";
                if(Route.StartsWith("speed-"))return pointer.BoundPresent?"已绑定 · 仅笔速":"设备未连接";
                if(Compatible)return "兼容模式";
                if(Route=="wintab")return win?"WinTab":"WinTab 未连接";
                if(Route.StartsWith("hid-")&&pen.Count==0)return "设备未连接";
                string available=pen.Available;if(available.Length>0)return available;
                return win?"WinTab":"设备未连接";
            }
        }
        void SetupDevices(){
            choicesBox=Ui<ComboBox>("DeviceList");
            choicesBox.DropDownOpened+=delegate{
                if(!editing||expandedInterfaces)return;
                foreach(DeviceChoice item in choicesBox.Items)
                    if(item.Id.StartsWith("hid-")&&!item.Custom&&item.Id!=pending){DisplayChoices();break;}
            };
            choicesBox.ApplyTemplate();
            moreInterfaces=(Button)choicesBox.Template.FindName("MoreInterfaces",choicesBox);
            moreInterfaces.Click+=delegate{
                expandedInterfaces=!expandedInterfaces;
                DisplayChoices();
            };
            Ui<Button>("PenTrial").Click+=delegate{OpenPenTrial();};
            Ui<Button>("Diagnostics").Click+=delegate{ShowReport(this,null);};
            Ui<RadioButton>("CoreTab").Checked+=delegate{SettingsPage("Core");};
            Ui<RadioButton>("InputTab").Checked+=delegate{SettingsPage("Input");};
            Ui<RadioButton>("CurveTab").Checked+=delegate{SettingsPage("Curve");};
            
            Ui<Button>("Devices").Click+=delegate{OpenSettings();};
            Ui<Button>("CancelDevice").Click+=delegate{FinishSettings(false);};
            Ui<Button>("ApplyDevice").Click+=delegate{FinishSettings(true);};
            Ui<Button>("RefreshDevices").Click+=delegate{
                ReloadDevices();Guide();
                if(live)ReconnectInputs();else TestRoute();
            };
            Ui<Button>("BindPointer").Click+=delegate{
                if(!editing)return;
                if(pending=="bind"){CancelBinding();return;}
                beforeBinding=pending;
                pending="bind";ReloadDevices();TestRoute();
            };
            KeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
                if(e.Key!=System.Windows.Input.Key.Escape||!editing||pending!="bind"||
                    choicesBox.IsDropDownOpen||Ui<Grid>("Settings").Visibility!=Visibility.Visible)return;
                e.Handled=true;
                if(!e.IsRepeat)CancelBinding();
            };
            Ui<Button>("ImportProfile").Click+=delegate{OpenLocalProfile();};
            choicesBox.SelectionChanged+=delegate{
                if(listing||!editing||choicesBox.SelectedItem==null)return;
                bool wasBinding=pending=="bind";
                pending=((DeviceChoice)choicesBox.SelectedItem).Id;
                if(wasBinding&&pending!="bind"){
                    beforeBinding=null;
                    allChoices.RemoveAll(d=>d.Id=="bind");
                    DisplayChoices();
                }
                TestRoute();
            };
        }
        void CancelBinding(){
            if(!editing||pending!="bind")return;
            pending=beforeBinding??chosen;
            beforeBinding=null;
            ReloadDevices();
            TestRoute();
        }
        void SettingsPage(string page){
            bool input=page=="Input";
            Ui<FrameworkElement>("InputPage").Visibility=input?Visibility.Visible:Visibility.Collapsed;
            Ui<FrameworkElement>("CurvePage").Visibility=page=="Curve"?Visibility.Visible:Visibility.Collapsed;
            Ui<FrameworkElement>("CorePage").Visibility=page=="Core"?Visibility.Visible:Visibility.Collapsed;
            signal.Visibility=Visibility.Collapsed;
            if(editing&&!live&&pending!=null&&pen!=null)TestRoute();
        }
        void SettingsView(bool open){
            Ui<FrameworkElement>("HomeControls").Visibility=open?Visibility.Collapsed:Visibility.Visible;
            Ui<FrameworkElement>("Settings").Visibility=open?Visibility.Visible:Visibility.Collapsed;
            Ui<Grid>("StudioHost").Visibility=Visibility.Collapsed;
            if(!open)ClearTrialInk();
        }
        void FitSettings(){
            if(!IsVisible)return;
            root.UpdateLayout();
            var windowSource=WindowSource.Get(ownHandle);
            if(windowSource==null)return;
            var area=System.Windows.Forms.Screen.FromHandle(ownHandle).WorkingArea;
            var scale=windowSource.CompositionTarget.TransformFromDevice;
            Left=Math.Max(area.Left*scale.M11,Math.Min(Left,area.Right*scale.M11-root.DesiredSize.Width));
            Top=Math.Max(area.Top*scale.M22,Math.Min(Top,area.Bottom*scale.M22-root.DesiredSize.Height));
        }
        void OpenSettings(){
            if(editing){SettingsView(true);return;}
            SnapshotExtensions();
            previousOutput=outputMode;previousAssist=speedAssist;
            resumeWriting=live;
            pending=chosen;expandedInterfaces=false;
            Ui<RadioButton>("InputTab").IsChecked=true;editing=true;
            SettingsView(true);ReloadDevices();if(!live)BeginWriting();
            Guide();
            FitSettings();
        }
        void FinishSettings(bool save){
            if(!editing||(save&&pending=="bind"))return;
            if(save&&!SaveExtensions(true))return;
            if(!save)RestoreExtensions();
            if(trialWindow!=null)trialWindow.Close();
            // Keep the existing session when the selected source has not
            // changed. Opening settings or saving must not reorder WinTab.
            bool keep=live&&resumeWriting&&(save||(pending==chosen&&previousAssist==speedAssist));
            if(!keep)Stop();
            if(save){
                savedImpact=(int)impact.Value;savedSpace=(int)space.Value;
                SaveSoundOptions();
                chosen=pending;savedOutput=outputMode;savedAssist=speedAssist;savedCurve=curve;dirty=true;
                SaveSettings();
            }else{
                impact.Value=savedImpact;space.Value=savedSpace;
                SetCurve(savedCurve);
                speedAssist=previousAssist;
                Ui<CheckBox>("SpeedAssist").IsChecked=previousAssist;
                applying=true;
                try{Ui<RadioButton>("Audio"+previousOutput).IsChecked=true;}
                finally{applying=false;}
            }
            editing=false;
            pending=beforeBinding=null;
            SyncInputMode();
            SettingsView(false);
            Actions();
            if(!resumeWriting||Compatible)DismissDeviceNotice();
            if(keep){if(pointer!=null)pointer.TryBind=null;return;}
            Clear();
            if(resumeWriting)BeginWriting();
        }
        void SyncInputMode(){
            applying=true;
            try{(Compatible?compatMode:penMode).IsChecked=true;}
            finally{applying=false;}
        }
        void ReloadDevices(List<DeviceChoice> detected=null){
            var items=new List<DeviceChoice>{
                new DeviceChoice("auto","自动识别（推荐）"),
                new DeviceChoice("wintab","WinTab · 可能影响绘画软件压感"),
                new DeviceChoice("compat","兼容模式 · 仅笔速")
            };
            identified.Clear();missingInterface.Clear();
            foreach(var item in detected??(simulate?new List<DeviceChoice>():PenInput.Devices(identified))){
                if(item.Profile!=null&&!identified.Contains(item.Profile))identified.Add(item.Profile);
                int same=items.FindAll(d=>d.Name==item.Name||d.Name.StartsWith(item.Name+" · #")).Count;
                items.Add(same==0?item:new DeviceChoice(item.Id,item.Name+" · #"+(same+1),item.Model,item.Maximum,item.Recognized,item.Profile,item.Custom));
            }
            var seenModels=new HashSet<string>();
            identified.RemoveAll(t=>!seenModels.Add(t.Name));
            foreach(var model in identified)if(!items.Exists(d=>d.Profile!=null&&d.Profile.Name==model.Name))missingInterface.Add(model);
            if(pending=="bind")items.Add(new DeviceChoice("bind","请在下方试笔区落笔"));
            string bound=pending.StartsWith("speed-")?pending:chosen;
            if(bound.StartsWith("speed-"))items.Add(new DeviceChoice(bound,"手动绑定的设备 · 仅笔速"));
            if(!items.Exists(d=>d.Id==pending))items.Add(new DeviceChoice(pending,"已选设备未连接"));
            allChoices=items;
            DisplayChoices();
        }
        void DisplayChoices(){
            var visible=new List<DeviceChoice>();
            visible.Add(allChoices[0]);
            visible.AddRange(allChoices.FindAll(d=>d.Custom));
            visible.AddRange(allChoices.FindAll(d=>d.Id!="auto"&&!d.Custom&&!d.Id.StartsWith("hid-")));
            var other=allChoices.FindAll(d=>!d.Custom&&d.Id.StartsWith("hid-"));
            visible.AddRange(other.FindAll(d=>expandedInterfaces||d.Id==pending));
            moreInterfaces.Visibility=other.Exists(d=>d.Id!=pending)?Visibility.Visible:Visibility.Collapsed;
            moreInterfaces.Content=expandedInterfaces?"收起其他 HID 接口":"展开其他 HID 接口";
            listing=true;
            try{
                choicesBox.ItemsSource=visible;
                choicesBox.SelectedItem=visible.Find(d=>d.Id==pending);
            }finally{listing=false;}
        }
        void SelectRoute(string id){
            choicesBox.SelectedItem=allChoices.Find(d=>d.Id==id);
        }
        void Guide(){
            string help;
            if(pending=="bind")help="只用数位笔在下方试笔区按下并拖动。不要用鼠标点那里，否则会绑定鼠标。没有反应时可改选兼容模式。";
            else if(pending.StartsWith("speed-"))help="只响应绑定设备的拖动，不读取笔压。请试画并检查笔速。若鼠标也会触发，请重新绑定或改选自动识别。";
            else if(pending=="compat")help="只按笔速发声。驱动未标明输入来源时，部分鼠标也可能触发。需要区分设备时可用笔手动绑定。";
            else if(pending=="wintab")help="本地配置仍无效时再试 WinTab。绘画软件可试 TabletPC，驱动开启 Windows Ink。画笔失压请恢复原设置。";
            else if(pending=="auto"){
                string hint=identified.Count==0?"自动匹配型号和通用 HID 接口。":identified.Count==1?
                    "识别到"+identified[0].Kind+" "+identified[0].Name:"识别到 "+identified.Count+" 款设备，可展开列表查看。";
                if(allChoices.Exists(d=>d.Custom))hint="已匹配本地配置，可在列表中单独选择。";
                help=hint+(missingInterface.Count>0?"\n有设备未提供可用的专用接口，请试画确认通用笔压。":
                    "\n直接在下方试画，或到绘画软件试画后回来查看峰值笔压。");
            }
            else if(allChoices.Exists(d=>d.Id==pending&&d.Custom))help="正在使用本地配置。请从轻到重试画，确认笔压随力度变化，抬笔后归零。";
            else help="只测试所选的数位笔接口。请到绘画软件试画，确认能读到笔压。切换接口或连接方式后，可重新检测并选择。";
            var label=Ui<TextBlock>("DeviceHelp");
            label.ToolTip=help;
            string model=identified.Count==0?"等待识别设备":identified[0].Name;
            if(identified.Count>1)model="已识别 "+identified.Count+" 款设备";
            var selected=choicesBox.SelectedItem as DeviceChoice;
            if(pending=="bind")model="用笔在试笔区拖动，按 Esc 取消";
            else if(pending=="wintab")model="WinTab · 请试画确认压感";
            else if(Compatible)model=pending=="compat"?"仅根据笔速发声":"已绑定 · 仅笔速";
            else if(selected!=null&&pending!="auto")model=selected.Name;
            else if(allChoices.Exists(d=>d.Custom))model="已匹配本地配置";
            label.Text=model;
            SyncInputMode();
            Ui<CheckBox>("SpeedAssist").IsEnabled=Dedicated;
            plot.ToolTip=Compatible?"当前仅按笔速发声，笔压曲线暂不生效。":"按 1 选起点、2 选中点，方向键微调，按住 Shift 每次调 5%。";

            
            Ui<Button>("BindPointer").Content=pending=="bind"?"取消绑定":"手动绑定笔速";
            Ui<Button>("PenTrial").IsEnabled=pending!="bind";
            Ui<Button>("ApplyDevice").IsEnabled=pending!="bind";
            Ui<Button>("ApplyDevice").Opacity=pending=="bind"?.45:1;
        }
        void TestRoute(){
            if(live)ReconnectInputs();else BeginWriting();
            Guide();
            if(live&&pending=="bind")result.Text="等待绑定";
        }
        bool CapturePointer(string key){
            if(!editing||pending!="bind"||!IsActive||!IsVisible||choicesBox.IsDropDownOpen)return false;
            var point=System.Windows.Forms.Cursor.Position;
            var local=pad.PointFromScreen(new Point(point.X,point.Y));
            if(!new Rect(pad.RenderSize).Contains(local))return false;
            beforeBinding=null;
            pending=key;
            Dispatcher.BeginInvoke(new Action(delegate{
                if(!editing||pending!=key)return;
                pointer.TryBind=null;ReloadDevices();Guide();
                result.Text="已选中输入设备，请继续画几笔检查笔速。";
            }));
            return true;
        }
        static string InputLabel(string route){
            if(route.StartsWith("hid-"))return "指定 HID";
            if(DeviceChoice.SpeedOnly(route))return "仅笔速";
            return route=="wintab"?"WinTab":"自动";
        }
        static string ReportChannel(int channel){
            return channel==PointerIndex?"仅笔速":channel==2?"WinTab":channel==1?"共享 HID":"HID";
        }
        string Report(){
            var text=new StringBuilder(Title+" · 设备检测报告");
            text.AppendLine().AppendLine("来源："+InputLabel(Route));
            text.AppendLine(Tablet.DatabaseStatus);
            if(!Compatible)text.AppendFormat("笔压曲线 {0}%→0% / {1}%→{2}% / 100%→100%",curve.StartX,curve.X,curve.Y).AppendLine();
            text.AppendLine("WinTab："+(win?"已打开":UseWinTab?"未打开":"未选用"));
            if(UseHid)text.AppendLine("HID 注册："+(raw?"已注册，当前接口 "+pen.Count:"未注册"));
            if(missingInterface.Count>0)text.AppendLine(missingInterface.Count+" 款设备未找到匹配的笔压接口");
            foreach(DeviceChoice item in allChoices)if(item.Model.Length!=0){
                string status=UseHid&&raw?pen.InputStatus(item.Id):null;
                if(item.Profile!=null)text.AppendLine(item.Profile.Kind+" · 已匹配设备库");
                text.AppendLine((Route==item.Id?"* ":"")+"HID "+item.Model+"  笔压上限 "+item.Maximum+
                    (status==null?"":"  "+status));
            }
            text.AppendLine("实际接收："+(lastInput??"暂未收到落笔信号"));
            text.AppendLine("其他窗口峰值："+(peak>0?Math.Max(1,Math.Round(peak*100))+"% · "+ReportChannel(peakSource):"未测到"));
            if(!String.IsNullOrEmpty(lastDiscovery))text.AppendLine().AppendLine("最近一次深度解析 · "+lastDiscovery);
            return text.AppendLine().Append(OutputReport()).ToString();
        }
        string lastInput;
        void ShowReport(Window owner,string trialReport){
            var dialog=new Window{Owner=owner,Title="Penda Developer Edition · 本机诊断报告",Width=500,Height=400,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
            var body=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Padding=new Thickness(12),Text=(trialReport==null?"":trialReport+Environment.NewLine)+Report()};
            dialog.Content=body;dialog.ShowDialog();
        }
        void SaveSettings(){
            if(prefs==null||!dirty)return;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(prefs));
                File.WriteAllLines(prefs,new[]{Preset.Order[CurrentBrush.BaseSlot].Id.ToString(),
                    Math.Round(volume.Value).ToString(),DeviceChoice.SpeedOnly(chosen)?"1":"0",chosen,savedOutput.ToString(),savedAssist?"1":"0",
                    savedCurve.X.ToString(),savedCurve.Y.ToString(),savedCurve.StartX.ToString(),
                    "0","100","100"});
                dirty=false;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
