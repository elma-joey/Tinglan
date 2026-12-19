using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// WinMM event-driven input. The same worker owns opening, reading and closing the device.
sealed class Microphone : IDisposable {
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct Format {
        public ushort tag, channels;
        public uint rate, bytesPerSecond;
        public ushort block, bits, extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public IntPtr buffer;
        public uint length, recorded;
        public IntPtr user;
        public uint flags, loops;
        public IntPtr next, reserved;
    }
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr device,uint id,ref Format format,IntPtr callback,IntPtr instance,uint flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr device,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr device,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr device,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr device);

    const int size=640; // 20 ms, 16 kHz, mono PCM16
    static readonly int headerSize=Marshal.SizeOf(typeof(Header));
    readonly IntPtr[] headers=new IntPtr[10];
    readonly AutoResetEvent ready=new AutoResetEvent(false);
    readonly WaitHandle[] events;
    IntPtr device;
    int cursor, prepared;
    static Format Pcm() {
        return new Format{tag=1, channels=1, rate=16000, bytesPerSecond=32000, block=2, bits=16};
    }
    static void Check(int code) {
        if(code!=0) throw new IOException("无法使用默认麦克风，请检查输入设备和麦克风权限（WinMM "+code+"）。");
    }
    public Microphone(CancellationToken token) {
        events=new WaitHandle[]{ready,token.WaitHandle};
        var format=Pcm();
        try {
            Check(waveInOpen(out device,uint.MaxValue,ref format,ready.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,0x50000));
            for(int i=0;i<headers.Length;i++) {
                var ptr=headers[i]=Marshal.AllocHGlobal(headerSize+size);
                Marshal.StructureToPtr(new Header{buffer=ptr+headerSize,length=size},ptr,false);
                Check(waveInPrepareHeader(device,ptr,headerSize));
                prepared++;
                Check(waveInAddBuffer(device,ptr,headerSize));
            }
            Check(waveInStart(device));
        } catch { Dispose(); throw; }
    }
    public void Read(short[] samples,CancellationToken token) {
        var ptr=headers[cursor];
        while(true) {
            token.ThrowIfCancellationRequested();
            var h=(Header)Marshal.PtrToStructure(ptr,typeof(Header));
            if ((h.flags & 1)!=0) {
                if(h.recorded!=size) throw new IOException("麦克风输入中断，请检查默认输入设备。");
                Marshal.Copy(h.buffer,samples,0,size/2);
                Check(waveInAddBuffer(device,ptr,headerSize));
                cursor=(cursor+1)%headers.Length;
                return;
            }
            if (WaitHandle.WaitAny(events,2500)==WaitHandle.WaitTimeout)
                throw new IOException("麦克风没有返回音频，请检查远程声音转发或更换输入设备。");
        }
    }
    public void Dispose() {
        if(device!=IntPtr.Zero) {
            waveInReset(device);
            for(int i=0;i<prepared;i++) {
                // Never release memory still owned by a driver.
                if(waveInUnprepareHeader(device,headers[i],headerSize)!=0) headers[i]=IntPtr.Zero;
            }
            waveInClose(device);
            device=IntPtr.Zero;
        }
        for(int i=0;i<headers.Length;i++) {
            if(headers[i]!=IntPtr.Zero) Marshal.FreeHGlobal(headers[i]);
            headers[i]=IntPtr.Zero;
        }
        ready.Dispose();
    }
}
