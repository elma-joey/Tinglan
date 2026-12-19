using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Controls;
using System.Windows.Threading;

// A local, stdio-only worker. No Codex session or network is needed for control.
sealed class LiveDesktop : IDisposable {
    readonly Process worker;
    readonly SemaphoreSlim pipe=new SemaphoreSlim(1);
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    bool closed;
    internal sealed class Result {
        public string error {get;set;}
        public byte[] pixels,previous;
        public bool hasPrevious {get;set;}
        public bool frame {get;set;}
        public int width {get;set;}
        public int height {get;set;}
        public int samples {get;set;}
        public int version {get;set;}
        public int count {get;set;}
        public int age {get;set;}
        public int x {get;set;}
        public int y {get;set;}
        public bool hit {get;set;}
        public bool changed {get;set;}
        public bool learned {get;set;}
    }
    internal LiveDesktop() {
        var node=ChatBridge.Node();
        if(node==null) throw new IOException("实时感知需要 Windows x64 版 Node.js。");
        var root=AppDomain.CurrentDomain.BaseDirectory;
#if SMOKE
        var script=Path.Combine(root,"desktop","fixture.cjs");
#else
        var script=Path.Combine(root,"desktop","service.cjs");
#endif
        worker=Process.Start(new ProcessStartInfo(node,"\""+script+"\"") {
            WorkingDirectory=root, UseShellExecute=false, CreateNoWindow=true,
            RedirectStandardInput=true, RedirectStandardOutput=true, StandardOutputEncoding=new UTF8Encoding(false)
        });
    }
    public void Dispose() {
        if(closed) return;
        closed=true;
        try { worker.StandardInput.BaseStream.Close(); } catch(IOException) {}
        Task.Run(()=>{ using(worker) { if(!worker.WaitForExit(750)) worker.Kill(); } });
    }
    Result Read() {
        var stream=worker.StandardOutput.BaseStream;
        var reader=new BinaryReader(stream);
        int length=reader.ReadInt32();
        if(length<=0 || length>65536) throw new IOException("感知进程数据无效。");
        var result=json.Deserialize<Result>(Encoding.UTF8.GetString(reader.ReadBytes(length)));
        if(result.frame) {
            if(result.width<1 || result.width>1280 || result.height<1 || result.height>1280) throw new IOException("屏幕尺寸异常。");
            int bytes=result.width*result.height*4;
            result.pixels=reader.ReadBytes(bytes);
            if(result.hasPrevious) result.previous=reader.ReadBytes(bytes);
            if(result.pixels.Length!=bytes || (result.hasPrevious && result.previous.Length!=bytes)) throw new EndOfStreamException();
        }
        return result;
    }
    internal async Task<Result> Call(object request,CancellationToken token) {
        await pipe.WaitAsync(token);
        try {
            if(closed || worker.HasExited) throw new IOException("本地感知进程已关闭，请重新开启。");
            var data=Encoding.UTF8.GetBytes(json.Serialize(request)+"\n");
            token.ThrowIfCancellationRequested();
            await worker.StandardInput.BaseStream.WriteAsync(data,0,data.Length);
            await worker.StandardInput.BaseStream.FlushAsync();
            var read=Task.Run((Func<Result>)Read);
            using(var limit=new CancellationTokenSource()) {
                if(await Task.WhenAny(read,Task.Delay(5000,limit.Token))!=read) {
                    Dispose();
                    throw new IOException("感知超时，已断开。");
                }
                limit.Cancel();
            }
            var result=await read;
            token.ThrowIfCancellationRequested();
            if(result.error!=null) throw new InvalidOperationException(result.error);
            return result;
        } finally {pipe.Release();}
    }
}

partial class Assistant {
    LiveDesktop live;
    bool ControlOn {get {return live!=null && Ui<CheckBox>("Control").IsChecked==true;}}
    readonly DispatcherTimer liveTick=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(380) };
    LiveDesktop.Result activity;
    ScreenText reading;
    bool panicKey;
    void UpdateLiveStatus() {
        if(live!=null) Label("Phase").Text=(ControlOn?"键鼠 · ":"")+"LIVE"+
            (activity==null?"":(activity.changed?" 变化":" 稳定")+" · "+activity.count+" 记忆");
    }
    void DisableLive() {
        liveTick.Stop();
        if(panicKey) Desktop.UnregisterHotKey(handle,2);
        panicKey=false;
        var old=live;
        live=null;
        activity=null;
        reading=null;
        if(old!=null) old.Dispose();
        Ui<CheckBox>("Live").IsChecked=false;
        Ui<CheckBox>("Live").Content="实时感知";
        Ui<CheckBox>("Control").IsChecked=false;
        Ui<CheckBox>("Control").IsEnabled=false;
        if(window.IsLoaded) Refresh();
    }
    void InitLive() {
        var monitor=Ui<CheckBox>("Live");
        var control=Ui<CheckBox>("Control");
        monitor.Unchecked+=delegate {
            if(live==null) return;
            DisableLive();
            if(Busy) Stop();
            Hint();
        };
        monitor.Checked+=async delegate {
            try {
                panicKey=Desktop.RegisterHotKey(handle,2,0x4006,0x7A);
                if(!panicKey) throw new IOException("紧急停止键 Ctrl + Shift + F11 已被占用，未开启实时感知。");
                var owner=live=new LiveDesktop();
                Refresh();
                await owner.Call(new {op="start"},CancellationToken.None);
                if(owner!=live) return;
                control.IsEnabled=true;
                liveTick.Start();
                Hint();
            } catch(Exception ex) {
                if(monitor.IsChecked==true) {DisableLive(); Notify(ex.Message,true);}
            }
        };
        control.Click+=delegate {if(!ControlOn && Busy) Stop(); Refresh(); Hint();};
        liveTick.Tick+=async delegate {
            liveTick.Stop();
            var owner=live;
            if(owner==null) return;
            try {
                var state=await owner.Call(new {op="status"},CancellationToken.None);
                if(owner!=live) return;
                activity=state;
                UpdateLiveStatus();
                if(reading==null || reading.version!=state.version) {
                    var frame=await owner.Call(new {op="view",compare=false},CancellationToken.None);
                    if(owner!=live) return;
                    var result=await Task.Run(()=>ScreenText.Read(frame));
                    if(owner!=live) return;
                    reading=result;
                    Ui<CheckBox>("Live").Content=result.text==null?"实时感知":"识别 "+result.lines+" 行";
                }
                liveTick.Start();
            } catch(Exception ex) {
                if(owner==live) {DisableLive(); Stop(); Notify(ex.Message,true);}
            }
        };
        Btn("Forget").Click+=async delegate {
            var owner=live;
            try {
                if(owner==null) owner=new LiveDesktop();
                await owner.Call(new {op="clear"},CancellationToken.None);
                Notify("已清除本地动作记忆。");
            } catch(Exception ex) {Notify(ex.Message,true);}
            finally { if(owner!=null && owner!=live) owner.Dispose(); }
        };
    }
}
