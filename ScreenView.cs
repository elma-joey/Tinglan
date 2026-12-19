using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Assistant {
    bool ScreenEnabled {get {return Ui<CheckBox>("ScreenMode").IsChecked==true;}}
    string ChatHint {get {return live!=null ? "主屏在本机持续采样。"+(ScreenEnabled?(ControlOn?"视觉操作逐步发主屏截图给模型。":"看屏问答发 1 张图，明确对比时发 2 张。"):"不会自动发图。")+"Ctrl + Shift + F11 停止。":ScreenEnabled ?
        "按需看屏已开启。说「看看屏幕」时会将一张主屏截图和问题发给 Codex。请避开敏感内容。" :
        "本地唤醒和执行口令。普通对话由 Codex 接续，清空可重置上下文。看屏已关闭。";}}

    static string EncodeLive(LiveDesktop.Result frame,byte[] pixels) {
        if(frame.width<1 || frame.width>1280 || frame.height<1 || frame.height>1280 ||
            pixels.Length!=frame.width*frame.height*4) throw new InvalidDataException("屏幕数据无效。");
        using(var raw=new Bitmap(frame.width,frame.height,PixelFormat.Format32bppRgb)) {
            var bits=raw.LockBits(new Rectangle(0,0,raw.Width,raw.Height),ImageLockMode.WriteOnly,raw.PixelFormat);
            try { System.Runtime.InteropServices.Marshal.Copy(pixels,0,bits.Scan0,pixels.Length); }
            finally { raw.UnlockBits(bits); }
            return EncodeScreen(raw);
        }
    }
    static string EncodeScreen(Bitmap raw) {
        double scale=Math.Min(1,1600.0/Math.Max(raw.Width,raw.Height));
        using(var image=new Bitmap((int)(raw.Width*scale),(int)(raw.Height*scale)))
        using(var buffer=new MemoryStream()) {
            using(var g=Graphics.FromImage(image)) {
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(raw,0,0,image.Width,image.Height);
            }
            image.Save(buffer,ImageFormat.Jpeg);
            return Convert.ToBase64String(buffer.ToArray());
        }
    }
#if SMOKE
    internal int captures;
#endif
    async Task<string> CaptureScreen(CancellationToken token) {
        var visible=mini.IsVisible ? mini : window;
        bool hide=visible.IsVisible && visible.WindowState!=WindowState.Minimized;
        bool activate=visible.ShowActivated;
        try {
            if(hide) {visible.Hide(); await Task.Delay(85,token);}
            token.ThrowIfCancellationRequested();
            return await Task.Run(()=>{
#if SMOKE
                captures++;
                using(var fixture=new Bitmap(1920,1080)) return EncodeScreen(fixture);
#else
                var bounds=System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                using(var raw=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format24bppRgb)) {
                    using(var g=Graphics.FromImage(raw))
                        g.CopyFromScreen(bounds.Left,bounds.Top,0,0,bounds.Size);
                    return EncodeScreen(raw);
                }
#endif
            },token);
        } finally {
            if(hide && !visible.Dispatcher.HasShutdownStarted &&
               new System.Windows.Interop.WindowInteropHelper(visible).Handle!=IntPtr.Zero) {
                visible.ShowActivated=false;
                visible.Show();
                visible.ShowActivated=activate;
            }
        }
    }
}
