using System;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

partial class Assistant {
    bool visualListening;
    static readonly Regex OpenTarget=new Regex(@"^(?:请帮我|帮我|请)?打开(飞书|微信|谷歌浏览器|记事本)[，,、 ]*(?:然后|再|并|接着)?(?=搜索|查找|点击|输入|键入|向[上下])");
    internal static string VisualRequest(string text) {
        var explicitTask=Regex.Match(text,@"^(?:请帮我|帮我|请)?(?:视觉操作|视觉控制|连续操作)[，,:：、 ]*(.*)$");
        if(explicitTask.Success) return explicitTask.Groups[1].Value;
        if(OpenTarget.IsMatch(text)) return text;
        return Regex.IsMatch(text,@"^(?:请帮我|帮我|请)?点击.+(?:然后|接着|再|，|,)(?:点击|输入|搜索|查找|向[上下])") ? text : null;
    }
    internal static LiveCommand CheckedStep(string goal,string action,string label) {
        if(action=="wait") return null;
        if(action=="scroll_up" && Regex.IsMatch(goal,"向上|往上|上滑")) return LiveCommand.Parse("向上滚动");
        if(action=="scroll_down" && Regex.IsMatch(goal,"向下|往下|下滑")) return LiveCommand.Parse("向下滚动");
        if(!String.IsNullOrWhiteSpace(label) && !Regex.IsMatch(label,@"\p{C}") && !LiveCommand.Sensitive.IsMatch(label)) {
            if(action=="click" && label.Length<=32 &&
               (Regex.IsMatch(goal,"(?:点击|单击|点一下)"+Regex.Escape(label)+"(?:按钮|图标)?(?:[，,。 ]|然后|接着|再|$)") ||
                (Regex.IsMatch(goal,"搜索|查找") && Regex.IsMatch(label,@"^(搜索|搜索框|查找|Search)$"))))
                return new LiveCommand{op="click",label=label,gesture="click"};
            if(action=="type" && label.Length<=160 &&
               Regex.IsMatch(goal,@"(?:输入|键入|搜索|查找)(?:文字|文本)?[：: “「]*"+Regex.Escape(label)+@"(?:[」”，,。]|然后|接着|再点击|$)"))
                return new LiveCommand{op="type",label=label};
        }
        throw new InvalidOperationException("该步骤超出指令范围，请手动操作。");
    }
    static string ForegroundApp(IntPtr target) {
        int pid;
        if(target==IntPtr.Zero || LiveCommand.GetWindowThreadProcessId(target,out pid)==0 || pid==Process.GetCurrentProcess().Id) return "";
        using(var app=Process.GetProcessById(pid)) return app.ProcessName;
    }
    async Task WatchStop(CancellationTokenSource limit,CancellationToken token) {
#if !SMOKE
        try {
            while(!token.IsCancellationRequested) {
                var text=await Task.Run(()=>FastSpeech.Listen(true,null,x=>{},token),token);
                string rest;
                Dialogue.SplitWake(text,out rest);
                if(Regex.IsMatch(Dialogue.Clean(rest),@"^(停止操作|停止控制|停下|停止|取消操作)$")) {
                    limit.Cancel();
                    return;
                }
            }
        } catch(OperationCanceledException) { }
          catch(Exception) { if(!token.IsCancellationRequested) limit.Cancel(); }
#else
        await Task.Delay(0);
#endif
    }
    async Task<string> RunVisual(string goal,bool voice,CancellationToken cancel) {
        if(!ScreenEnabled || !ControlOn)
            return "连续操作需要开启按需看屏、实时感知和键鼠控制。每一步都会将主屏截图发给模型。";
        if(String.IsNullOrWhiteSpace(goal) || LiveCommand.Sensitive.IsMatch(goal) || Regex.IsMatch(goal,"不要|取消|别点|禁止|无需|回车|命令行"))
            return "这条指令需要你手动完成。";
        var owner=live;
        using(var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel))
        using(var watch=CancellationTokenSource.CreateLinkedTokenSource(limit.Token)) {
            limit.CancelAfter(90000);
            var token=limit.Token;
            visualListening=voice;
            var microphone=voice?WatchStop(limit,watch.Token):Task.FromResult(0);
            try {
                var task=ControlVisual(goal,owner,limit);
                await Task.WhenAny(task);
                watch.Cancel();
                await microphone;
                return await task;
            } catch(OperationCanceledException) {
                cancel.ThrowIfCancellationRequested();
                return "视觉操作已停止，请检查当前画面。";
            } finally {
                visualListening=false;
            }
        }
    }
    async Task<string> ControlVisual(string goal,LiveDesktop owner,CancellationTokenSource limit) {
        var token=limit.Token;
        Stage(Signal.Processing,"视觉操作","正在核对目标窗口");
        var target=speechWindow;
        var open=OpenTarget.Match(goal);
        if(open.Success) {
            string app=open.Groups[1].Value;
            string expected=app=="飞书"?"Feishu|Lark":app=="微信"?"WeChat|Weixin":app=="谷歌浏览器"?"chrome":"notepad";
            token.ThrowIfCancellationRequested();
            Desktop.Actions["打开"+app]();
            var timer=Stopwatch.StartNew();
            do {
                await Task.Delay(100,token);
                target=LiveCommand.GetForegroundWindow();
                if(Regex.IsMatch(ForegroundApp(target),"^("+expected+")$",RegexOptions.IgnoreCase)) break;
                if(timer.ElapsedMilliseconds>=4500) return "没有检测到"+app+"在前台，请切换窗口后重试。";
            } while(true);
            goal=goal.Substring(open.Length);
        }
        string scope=ForegroundApp(target);
        if(scope=="" || LiveCommand.Restricted(scope)) return "请先切到目标应用，再用全局快捷键或语音唤醒下达指令。";
        Action check=()=>{
            token.ThrowIfCancellationRequested();
            if(live!=owner || !ScreenEnabled || !ControlOn || LiveCommand.GetForegroundWindow()!=target || ForegroundApp(target)!=scope)
                throw new InvalidOperationException("控制已关闭或前台应用有变化。");
        };
        Func<Task<string>> capture=async ()=>{
            check();
            var frame=await owner.Call(new {op="view",fresh=true},token);
            var encoded=await Task.Run(()=>EncodeLive(frame,frame.pixels),token);
            check();
            return encoded;
        };
        var sent=new System.Collections.Generic.HashSet<string>();
        string image=await capture();
        Stage(Signal.Processing,"视觉操作","正在查看当前画面");
        var guard=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(100) };
        guard.Tick+=delegate {
            if(LiveCommand.GetForegroundWindow()!=target || owner!=live || !ControlOn || !ScreenEnabled) limit.Cancel();
        };
        guard.Start();
        try {
            return await bridge.Ask(goal,image,s=>{},token,null,null,false,async (action,label,index)=>{
                check();
                var command=CheckedStep(goal,action,label);
                Stage(Signal.Processing,"视觉操作 "+index+"/8",command==null?"等待画面更新":action=="click"?"核对并点击"+label:action=="type"?"核对输入框":"滚动画面");
                if(command!=null) {
                    string key=action+":"+label;
                    if((action=="click" || action=="type") && !sent.Add(key)) throw new InvalidOperationException("已阻止重复输入或点击。");
                    var result=await command.Execute(owner,target,reading,token);
                    if(!result.StartsWith("已") && !result.StartsWith("文字已输入")) throw new InvalidOperationException(result);
                }
                await Task.Delay(command==null?320:150,token);
                return await capture();
            });
        } finally { guard.Stop(); }
    }
}
