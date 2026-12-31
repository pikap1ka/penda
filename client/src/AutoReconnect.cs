// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;

namespace Penda {
    sealed partial class PenInput {
        // Clock is the current input session's monotonic clock. Idle sessions
        // have no due date and do not enumerate devices or run background jobs.
        internal sealed class RecoveryWindow {
            double due=Double.PositiveInfinity,settleUntil=-1;
            bool retry,waiting;
            internal bool Vendor;
            internal bool Waiting {get{return waiting;}}
            internal void Reset(){
                due=Double.PositiveInfinity;settleUntil=-1;retry=waiting=Vendor=false;
            }
            internal void Lost(double now){
                waiting=true;retry=true;due=now+400;
            }
            internal bool AcceptsArrival(double now){return waiting||now<settleUntil;}
            internal void Arrived(double now){
                if(!AcceptsArrival(now))return;
                // Collapse a burst of interfaces into a single hardware snapshot.
                if(!waiting)waiting=true;
                retry=true;
                due=Math.Min(due,now+280);
            }
            internal bool Due(double now){return waiting&&now>=due;}
            internal void Scanned(double now,bool found){
                if(found){
                    Reset();
                    // Several interfaces of the same tablet may arrive in sequence.
                    settleUntil=now+2200;
                }else{
                    due=retry?now+1600:Double.PositiveInfinity;
                    retry=false;
                }
            }
        }
        readonly RecoveryWindow recovery=new RecoveryWindow();
        internal Action InterfacesRestored;
        internal static bool DeviceInfo(IntPtr handle,bool mouse){
            uint size=32;
            var info=Marshal.AllocHGlobal(32);
            try{
                Marshal.WriteInt32(info,32);
                if(Info(handle,0x2000000b,info,ref size)!=32)return false;
                int type=Marshal.ReadInt32(info,4);
                if(mouse)return type==0;
                return type==2 && Classify(Marshal.ReadInt32(info,8),Marshal.ReadInt32(info,12),
                    (ushort)Marshal.ReadInt16(info,20),(ushort)Marshal.ReadInt16(info,22))!=Format.Ignore;
            }finally{Marshal.FreeHGlobal(info);}
        }
        void RecoverRemoved(double now){
            if(!registered||!recovery.Due(now)||analysis!=null||removed.Count!=0)return;
            int before=pens.Count;
            try{Scan();}
            catch(Exception){/* A disappearing device must not break the existing stream. */}
            bool added=pens.Count>before;
            recovery.Scanned(now,added);
            if(!added)return;
            RefreshVendorStream();
            if(InterfacesRestored!=null)InterfacesRestored();
        }
    }

    sealed partial class MainWindow {
        void InterfacesBack(){
            if(!live||closed||!UseHid)return;
            SplitTrace("断开后重新识别");
            NotifyReconnected();
            if(!editing||pending==null)return;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(delegate{
                if(!closed&&live&&editing&&pending!=null&&UseHid&&!choicesBox.IsDropDownOpen){
                    ReloadDevices();Guide();
                }
            }));
        }
    }
}
