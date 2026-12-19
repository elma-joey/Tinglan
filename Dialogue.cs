using System;
using System.Text.RegularExpressions;
using System.Collections.Generic;

static class Dialogue {
    const string Name = @"(?:[贾甲假佳嘉加家][维威唯伟为微][斯思丝司]|jarvis\b|jarvis(?=[\u4e00-\u9fff]))";
    static readonly Regex Wake = new Regex(@"^(?:你好|嗨|嘿|hey)?"+Name+@"(?:你好|在吗|在不在)?", RegexOptions.IgnoreCase);
    static readonly Regex Punctuation = new Regex(@"[\s。！？、，,.!?：:]+");
    static readonly Regex Polite = new Regex(
        @"^(?:(?:请问|请你|请|帮我|帮忙|给我|麻烦你|麻烦|能不能|能否|能帮我|可以|可不可以|我想要|我想|我要|你能|你可以|现在|先|再|把|一下|用一下|用|将|来个|来一个)+)|(?:(?:一下子|一下|一点点|一些|一点|好吗|可以吗|好不好|行吗|吧|呀|啊|呢|嘛|谢谢你|谢谢)+)$");
    static readonly Dictionary<string,string> Apps = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        {"飞书","打开飞书"},{"Feishu","打开飞书"},{"微信","打开微信"},{"WeChat","打开微信"},
        {"谷歌浏览器","打开谷歌浏览器"},{"Chrome","打开谷歌浏览器"},{"GoogleChrome","打开谷歌浏览器"},
        {"记事本","打开记事本"},{"便签本","打开记事本"},{"计算器","打开计算器"},
        {"画图工具","打开画图"},{"画图","打开画图"},{"画板","打开画图"},
        {"资源管理器","打开资源管理器"},{"文件管理器","打开资源管理器"},
        {"文件资源管理器","打开资源管理器"},{"我的电脑","打开资源管理器"}
    };

    internal static bool SplitWake(string text, out string rest) {
        string s = Regex.Replace(text.Trim(), @"^(?:嗨|嘿|你好|Hey)[，,！!。 ]+", "",RegexOptions.IgnoreCase);
        var m = Wake.Match(s);
        rest = m.Success ? s.Substring(m.Length).TrimStart(' ','，',',','。','!','！','？','?','：',':') : s;
        return m.Success;
    }
    internal static string Clean(string text) {
        string rest;
        SplitWake(text, out rest);
        return Polite.Replace(Punctuation.Replace(rest,""),"");
    }
    internal static string Command(string text) {
        string s=Clean(text);
        if (Desktop.Actions.ContainsKey(s)) return s;
        var app=Regex.Match(s,@"^(?:(?:打开|启动|调出|点开|开)(?:一下|一个|个|我的|系统自带的)?(.+?)|(.+?)(?:给我|帮我)?(?:打开|启动|调出来))$");
        string result;
        if (app.Success && Apps.TryGetValue(app.Groups[1].Value+app.Groups[2].Value,out result)) return result;
        if (Regex.IsMatch(s,@"^(?:切换(?:到)?(?:上一个|另一个|下一个)?窗口|切个窗口|换个窗口|切回去|切到上一个窗口)$")) return "切换窗口";
        if (Regex.IsMatch(s,@"^(?:回到|返回|回|显示|切回|切到|看看)(?:电脑|系统)?桌面$|^最小化所有窗口$")) return "显示桌面";
        if (Regex.IsMatch(s,@"^(?:(?:声音|音量)(?:再|调|开|调得|调到|放|弄)?(?:高些|大些|调大|提高|大|高)|(?:增大|加大|调高|提高|调大|增加)(?:声音|音量)|大声点|大点声|声音大点|音量大点)$")) return "调大音量";
        if (Regex.IsMatch(s,@"^(?:(?:声音|音量)(?:再|调|开|调得|调到|放|弄)?(?:低些|小些|调小|降低|小|低)|(?:减小|降低|调低|调小|减少)(?:声音|音量)|小声点|小点声|声音小点|音量小点)$")) return "调小音量";
        if (s=="切换静音模式") return "切换静音";
        return null;
    }
    internal static string Reply(string text) {
        var s=Clean(text);
        if (Regex.IsMatch(s,@"^(?:打开|启动|点开)[\u4e00-\u9fffA-Za-z0-9]{1,14}$"))
            return "这条打开指令还不支持。可以在电脑口令页查看支持的应用。";
        if (Regex.IsMatch(text.Trim(),@"^(谢谢|谢谢你|多谢)[。！!，,]*$")) return "不客气。";
        if (s=="" || Regex.IsMatch(s,@"^(?:你好|您好|嗨|在吗|你在吗|你在不在|早上好|晚上好|听得见吗|能听见吗|听见我说话吗)$")) return "我在，请说。";
        if (Regex.IsMatch(s,@"^(?:(?:告诉我|看看|看一下)?(?:现?在)?(?:是)?几点(?:钟|了|钟了)?|时间|报时|报个时|现在的时间)$")) return "现在是"+DateTime.Now.ToString("H点mm分")+"。";
        if (Regex.IsMatch(s,@"^(?:今天)?(?:是)?(?:几月几号|几号|星期几|周几|日期|今天星期几)$")) return "今天是"+DateTime.Now.ToString("M月d日dddd",System.Globalization.CultureInfo.GetCultureInfo("zh-CN"))+"。";
        if (s=="你是谁" || s=="你叫什么名字") return "我是贾维斯，你的个人语音助手。";
        if (s=="做什么" || s=="你会什么" || s=="干什么" || s=="做些什么") return "我能打开计算器、切换窗口、调节音量，也能回答问题。你还可以让我给代码助手起草任务。";
        if (Regex.IsMatch(s,@"^(?:不要|别|不用|不许|先别|请勿|不要再|取消)")) return "好的，我不操作。";
        return null;
    }
    internal static bool Document(string text) {
        return text.Length>=1200 || Regex.IsMatch(text,@"(?:总结|审阅|分析|解读|整理|对比|比较).{0,8}(?:长文|文档|报表|报告|合同|论文)");
    }
    internal static bool CompareScreen(string text) {
        return Regex.IsMatch(Clean(text),@"^(?:对比|比较)(?:一下)?(?:刚才和现在的|刚才的|前后的)?(?:主屏|屏幕|画面)(?:变化)?$");
    }
    internal static bool WantsScreen(string text) {
        if(CompareScreen(text)) return true;
        string s=Clean(text);
        if(Regex.IsMatch(s,@"(?<!识)别|不看|不用|不要|禁止|取消|无需|请勿|不发|关闭看屏|看屏功能")) return false;
        return Regex.IsMatch(s,@"^(?:你)?(?:(?:看一看|看一下|看看|看|查看|分析|读一下|读读|解释一下|识别一下|识别|描述一下|检查一下|总结一下)(?:我的?)?(?:现在|当前|这个|电脑|主)?(?:屏幕|主屏|画面|屏上|这个报错|这个错误|这个窗口)|看屏$|(?:当前|现在|我的)?屏幕上(?:有|是|显示|写|这个|的|怎么|什么))");
    }
    internal static string Draft(string text) {
        var match=Regex.Match(text,@"^(?:请|请你|帮我)?(?:让|请|叫|交给|呼叫|告诉)\s*(?:代码助手|codex)[，,：: ]*(.*)$",RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.Trim(' ','。') : null;
    }
    internal static string Prompt(Queue<string> turns,string text) {
        return "你是个人语音助手贾维斯，正在和用户口语对话。结合最近的问答直接回答，默认用简洁中文，最多三句，适合朗读，不用 Markdown。你在纯对话模式，禁止用工具、访问文件或执行命令，不要声称做过任何实际操作。电脑动作只由本地程序处理，不支持的操作请如实说明；涉及项目文件请用户切到 Codex 任务页。下面是对话内容。\n"
            + String.Join("\n",turns) + "\n用户："+text;
    }
}
