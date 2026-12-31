// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Threading;

namespace Penda {
    // The private event alone wakes this edition. The original program uses the
    // shared event's existence to exclude other builds in this Windows session.
    internal sealed class DesktopGate : IDisposable {
        internal static readonly string PrivateName=@"Local\Penda.DeveloperEdition.Restore.1";
        internal static readonly string SharedName=@"Local\Penda.Restore.7d80b82e";
        internal enum Result {Primary,Restored,OtherEdition,AccessDenied,Unavailable}
        internal EventWaitHandle Restore {get;private set;}
        EventWaitHandle shared;
        DesktopGate(){}

        internal static Result Acquire(string privateName,string sharedName,out DesktopGate owner){
            owner=null;
            var candidate=new DesktopGate();
            try{
                bool first;
                candidate.Restore=new EventWaitHandle(false,EventResetMode.AutoReset,privateName,out first);
                if(!first)return candidate.Restore.Set()?Result.Restored:Result.Unavailable;

                // Create atomically. Never signal or consume the other edition's event.
                candidate.shared=new EventWaitHandle(false,EventResetMode.AutoReset,sharedName,out first);
                if(!first)return Result.OtherEdition;
                owner=candidate;
                return Result.Primary;
            }catch(UnauthorizedAccessException){return Result.AccessDenied;}
            catch(System.Security.SecurityException){return Result.AccessDenied;}
            catch(WaitHandleCannotBeOpenedException){return Result.Unavailable;}
            catch(IOException){return Result.Unavailable;}
            finally{
                // Do not keep a losing handle alive while the warning is on screen.
                if(owner==null)candidate.Dispose();
            }
        }

        public void Dispose(){
            if(shared!=null){shared.Dispose();shared=null;}
            if(Restore!=null){Restore.Dispose();Restore=null;}
        }
    }
}
