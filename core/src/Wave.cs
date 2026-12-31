// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.Runtime.InteropServices;
namespace Penda
{
    static class Wave
    {
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        internal struct Format
        {
            public ushort tag,channels; public uint rate,bytes; public ushort align,bits,extra;
            public Format(uint hz) { tag=1; channels=2; rate=hz; bytes=hz*4; align=4; bits=16; extra=0; }
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Header
        {
            public IntPtr data; public uint length,recorded; public UIntPtr user; public uint flags,loops; public IntPtr next,reserved;
        }
        internal static readonly int Size=Marshal.SizeOf(typeof(Header));
        internal sealed class Buffer : IDisposable
        {
            public IntPtr Data,Ptr;
            public Buffer(int bytes) {
                Data=Marshal.AllocHGlobal(bytes); Ptr=Marshal.AllocHGlobal(Size);
                Marshal.StructureToPtr(new Header{data=Data,length=(uint)bytes},Ptr,false);
            }
            static readonly int flagsOffset=Marshal.OffsetOf(typeof(Header),"flags").ToInt32();
            public bool InQueue {get{return (Marshal.ReadInt32(Ptr,flagsOffset)&16)!=0;}}
            public void Dispose(){ Marshal.FreeHGlobal(Ptr); Marshal.FreeHGlobal(Data); }
        }
        [DllImport("winmm")] internal static extern int waveOutOpen(out IntPtr h,int id,ref Format f,IntPtr cb,IntPtr ctx,int flags);
        [DllImport("winmm")] internal static extern int waveOutPrepareHeader(IntPtr h,IntPtr hdr,int size);
        [DllImport("winmm")] internal static extern int waveOutWrite(IntPtr h,IntPtr hdr,int size);
        [DllImport("winmm")] internal static extern int waveOutUnprepareHeader(IntPtr h,IntPtr hdr,int size);
        [DllImport("winmm")] internal static extern int waveOutReset(IntPtr h);
        [DllImport("winmm")] internal static extern int waveOutClose(IntPtr h);
    }
}
