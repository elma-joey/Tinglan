using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;

sealed class LiveCommand {
    internal string op,label,gesture;
    static readonly Regex Quick=new Regex(@"^(?:(?:向|往)[上下](?:滚动?|翻)|下滑|上滑|下拉|复制|粘贴|全选|撤销|查找|新建标签页|[上下]一个标签页|放大|缩小|重置缩放|[翻滚]到[顶底]|回到顶部|到底部|[上下]一页)$");
    internal static readonly Regex Sensitive=new Regex(@"发送|确认|确定|同意|授权|删除|清空|卸载|支付|付款|转账|下单|购买|提交|发布|允许|登录|退出|关闭|安装|拒绝|接受|密码|验证码|send|approve|delete|pay|submit|confirm|allow|buy|purchase|install",RegexOptions.IgnoreCase);
    internal static LiveCommand Parse(string text) {
        string rest;
        Dialogue.SplitWake(text,out rest);
        var write=Regex.Match(rest,@"^(?:请|帮我|请帮我|麻烦你)?(?:输入|键入)(?:文字|文本)?[：: ]?(.+)$");
        if(write.Success) return new LiveCommand{op="type",label=write.Groups[1].Value};
        var s=Dialogue.Clean(rest);
        if(s=="朗读屏幕" || s=="读出屏幕文字" || s=="本地读屏") return new LiveCommand{op="read"};
        if(s=="关闭实时感知" || s=="停止控制" || s=="停止感知") return new LiveCommand{op="stop"};
        if(s=="屏幕有变化吗" || s=="屏幕变了吗" || s=="画面有变化吗") return new LiveCommand{op="status"};
        if(Quick.IsMatch(s)) return new LiveCommand{op="quick",label=s};
        var match=Regex.Match(s,@"^(记住这里叫|记住这个按钮叫|点击|单击|双击|右键点击|右键|点一下|鼠标左键|鼠标右键)(.{0,32})$");
        if(!match.Success) return null;
        var verb=match.Groups[1].Value;
        var name=Regex.Replace(match.Groups[2].Value,@"(?:按钮|图标)$","");
        if(name=="这里" || name=="当前位置") name="";
        return new LiveCommand{
            op=verb.StartsWith("记住")?"teach":name.Length==0?"pointer":"click",
            label=name, gesture=verb=="双击"?"double_click":verb.Contains("右键")?"right_click":"click"
        };
    }

    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    internal static bool Restricted(string scope) {
        return Regex.IsMatch(scope,@"^(?:tinglan|cmd|conhost|powershell.*|pwsh|WindowsTerminal|regedit|consent|CredentialUIBroker|LogonUI)$",RegexOptions.IgnoreCase);
    }

    // UI Automation supplies a target, never text or instructions to the model.
    static Point? Resolve(IntPtr window,string label) {
        var root=AutomationElement.FromHandle(window);
        var found=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,label));
        Point? point=null;
        foreach(AutomationElement element in found) {
            var props=element.Current;
            var kind=props.ControlType;
            if(!props.IsEnabled || props.IsOffscreen || props.IsPassword ||
                (kind!=ControlType.Button && kind!=ControlType.TabItem && kind!=ControlType.MenuItem &&
                 kind!=ControlType.CheckBox && kind!=ControlType.Hyperlink && kind!=ControlType.ListItem &&
                 kind!=ControlType.RadioButton && kind!=ControlType.TreeItem && kind!=ControlType.Edit)) continue;
            Point p;
            if(!element.TryGetClickablePoint(out p)) continue;
            if(point!=null) throw new InvalidOperationException("有多个同名目标，请把鼠标移到目标上再说单击。");
            point=p;
        }
        return point;
    }
    static bool Writable(int pid,string scope) {
        var el=AutomationElement.FocusedElement;
        if(el==null) return false;
        var c=el.Current;
        if(c.ProcessId!=pid || !c.IsEnabled || c.IsPassword || Sensitive.IsMatch(c.Name??"")) return false;
        if(c.ControlType==ControlType.Document && scope.Equals("notepad",StringComparison.OrdinalIgnoreCase)) return true;
        if(c.ControlType!=ControlType.Edit) return false;
        object pattern;
        return el.TryGetCurrentPattern(ValuePattern.Pattern,out pattern) && !((ValuePattern)pattern).Current.IsReadOnly;
    }
    internal async Task<string> Execute(LiveDesktop live,IntPtr hwnd,ScreenText reading,CancellationToken token) {
        if(op=="status") {
            var state=await live.Call(new {op},token);
            return state.changed?"主屏刚才有变化。":"最近没有检测到明显变化。";
        }
        if(op!="type" && (Sensitive.IsMatch(label) || Regex.IsMatch(label,@"然后|接着|并且|^再|不要|取消|再点|之后")))
            return "这条操作需要你手动完成。";
        if(op=="teach" && label.Length<2) return "请给按钮取一个至少两个字的名称。";
        if(hwnd==IntPtr.Zero || hwnd!=GetForegroundWindow()) return "前台窗口有变化，已取消。";
        int pid;
        GetWindowThreadProcessId(hwnd,out pid);
        if(pid==Process.GetCurrentProcess().Id) return "请先切到目标窗口，再用全局快捷键或语音唤醒下达口令。";
        string scope;
        using(var process=Process.GetProcessById(pid)) scope=process.ProcessName;
        if(Restricted(scope))
            return "此窗口需要手动操作。";
        long window=hwnd.ToInt64();
        if(op=="type" || label=="粘贴") {
            var editable=Task.Run(()=>Writable(pid,scope),token);
            if(await Task.WhenAny(editable,Task.Delay(1200,token))!=editable || !await editable)
                return "请先聚焦可编辑的普通文本框，密码框和无法验证的输入框不支持自动输入。";
        }
        if(op!="click") {
            await live.Call(new {op,label,gesture,window,scope},token);
            return op=="teach"?"记住了「"+label+"」。":op=="type"?"文字已输入，未按回车。":"已执行。";
        }
        var cached=await live.Call(new {op="lookup",label,gesture,window,scope},token);
        Point? point=cached.hit?new Point(cached.x,cached.y):(Point?)null;
        int version=0;
        if(!point.HasValue) {
            var find=Task.Run(()=>Resolve(hwnd,label),token);
            if(await Task.WhenAny(find,Task.Delay(1800,token))!=find) return "窗口响应超时，已取消点击。";
            point=await find;
            // Use only unambiguous navigation labels from a still-current OCR frame.
            if(!point.HasValue && gesture=="click" && reading!=null && reading.version==cached.version &&
                Regex.IsMatch(label,@"^(设置|帮助|首页|搜索|选项|预览|目录|主页|工具栏|下一页|上一页)$")) {
                point=reading.UniquePoint(label,cached.width,cached.height);
                version=reading.version;
            }
        }
        if(!point.HasValue) return "没有找到唯一目标。把鼠标移到按钮文字上，说「记住这里叫"+label+"」。";
        var p=point.Value;
        var result=await live.Call(new {op,label,gesture,window,scope,x=(int)p.X,y=(int)p.Y,hit=cached.hit,version},token);
        return cached.hit?"已按记忆点击"+label+"。":result.learned?"已点击并记住"+label+"。":"已点击"+label+"。";
    }
}
