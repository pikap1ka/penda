// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Penda {
    sealed partial class MainWindow {
        bool cursor,connecting;
        bool UseHid {get{return Route=="auto"||Route.StartsWith("hid-");}}

        // Only explicit WinTab selection opens a driver context. Recovery
        // extends the existing HID session without calling this method.
        void StartInputs(){
            if(simulate)return;
            if(UsePointer){
                pointer.BoundKey=Route.StartsWith("speed-")?Route:null;
                if(Route=="bind")pointer.TryBind=CapturePointer;
                cursor=pointer.Start();
            }
            if(UseHid){
                pen.Selected=Route=="auto"?null:Route;
                raw=pen.Start();
            }
            if(UseWinTab){
                try{driver.Open(new WindowInteropHelper(this).Handle);win=true;}
                catch(Exception){driver.Dispose();win=false;}
            }
        }
        void CloseInputs(){
            cursor=win=raw=false;
            if(pointer!=null)pointer.Dispose();
            if(pen!=null)pen.Stop();
            driver.Dispose();
            ResetMotion();tracks.Clear();lastTip=null;ignorePointerUntil=0;
        }
        void ResetSession(){
            // Poll can signal a disconnect inside Tick. Discard that tick, including its old timestamp.
            inputGeneration++;
            if(sound!=null){sound.CancelLanding();sound.Stop();}
            inContact=false;tip=new TipSample();
            sessionStart=Now;lastState=new Contracts.OutputState();
        }
        void InputLost(){
            if(!live)return;
            ResetSession();
            SplitTrace("输入连接变化");
            NotifyInputChange();
            ResetMotion();tracks.Clear();lastTip=null;ignorePointerUntil=0;
            Clear();
            result.Text=editing?"连接有变化，若无笔压请点设备右侧的回转箭头。":"连接有变化，若无笔压请点「重新连接」。";
        }
        void ReconnectInputs(){
            if(!live||connecting)return;
            connecting=true;
            timer.Stop();
            try{
                try{ResetSession();}catch(Exception e){OutputFailure(e);return;}
                CloseInputs();
                Clear();
                StartInputs();
                if(simulate)result.Text="重新连接模拟输入";
                else if(Route=="bind")result.Text="请用笔在此区域按下并拖动";
                else if(Compatible&&!cursor||Route.StartsWith("speed-")&&!pointer.BoundPresent||
                        Route=="wintab"&&!win||UseHid&&(!raw||pen.Count==0)&&!win)
                    result.Text="未找到所选输入，请检查设备连接或选择其他来源。";
                else result.Text=Compatible?"已重新检测，请试画确认笔速。":"已重新检测，请到绘画软件试画确认笔压。";
                Display("等待落笔",InputStatus,0,-1);
                NotifyReconnected();
            }catch(Exception){
                CloseInputs();
                Display("连接失败","",0,-1);
                result.Text="请检查设备后再试，或在设备设置中切换来源。";
            }finally{
                connecting=false;
                SplitTrace("手动重连");
                if(live&&sound!=null&&!simulate)timer.Start();
            }
        }
    }
}
