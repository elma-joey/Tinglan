using System;
using System.IO;
using System.Speech.Recognition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

partial class Assistant {
    [STAThread] static void Main() {
        var app = new Application();
        var ui = new Assistant();
        app.Run(ui.window);
    }

    internal readonly Window window;
    T Ui<T>(string name) where T : class { return (T)window.FindName(name); }
    Button Btn(string name) { return Ui<Button>(name); }
    TextBlock Label(string name) { return Ui<TextBlock>(name); }
    static Brush ColorOf(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
    readonly TextBox input, result;
    readonly Brush mint = ColorOf("#68E7FF"), muted = ColorOf("#91AFC1"), peach = ColorOf("#FFB697");
    string folder = AppDomain.CurrentDomain.BaseDirectory;
    bool agent, hotkey;
    IntPtr handle;
    string localDraft = "", codexDraft = "", keyText = "";
    SpeechRecognitionEngine engine;
    CancellationTokenSource request;
    DispatcherTimer deadline;
    bool Busy { get { return request != null || engine != null || session != null; } }

    internal Assistant() {
        using (var stream = typeof(Assistant).Assembly.GetManifestResourceStream("Main.xaml"))
            window = (Window)XamlReader.Load(stream);
        using (var stream = typeof(Assistant).Assembly.GetManifestResourceStream("Float.xaml"))
            mini = (Window)XamlReader.Load(stream);
        InitViews();
        input = Ui<TextBox>("Input");
        result = Ui<TextBox>("Result");
        window.Height = Math.Min(window.Height, SystemParameters.WorkArea.Height - 12);
        window.SourceInitialized += delegate {
            handle = new WindowInteropHelper(window).Handle;
            HwndSource.FromHwnd(handle).AddHook(Messages);
            string key = "J";
            hotkey = Desktop.RegisterHotKey(handle, 1, 0x4003, 0x4A);
            if (!hotkey) {
                key = "F8";
                hotkey = Desktop.RegisterHotKey(handle, 1, 0x4003, 0x77);
            }
            if (!hotkey) {
                key = "F9";
                hotkey = Desktop.RegisterHotKey(handle, 1, 0x4003, 0x78);
            }
            if (!hotkey) {
                key = "F10";
                hotkey = Desktop.RegisterHotKey(handle, 1, 0x4003, 0x79);
            }
            if (!hotkey) {
                key = "F7";
                hotkey = Desktop.RegisterHotKey(handle, 1, 0x4003, 0x76);
            }
            Label("KeyHint").Text = keyText = hotkey ? "点击声环说话   /   Ctrl + Alt + "+key+" 全局收音" : "点击声环说话  ·  全局快捷键已被占用";
        };
        window.Closed += delegate {
            DisableLive();
            if (hotkey) Desktop.UnregisterHotKey(handle, 1);
            Stop();
            bridge.Close();
        };
        window.PreviewKeyDown += (sender,e) => {
            if (e.Key == Key.Escape) { Stop(); e.Handled = true; }
            else if (!agent && e.Key == Key.Enter && input.IsKeyboardFocused && !Busy) {
                Submit(); e.Handled = true;
            }
        };
        input.TextChanged += delegate {
            Label("Placeholder").Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if(chat) ShowExamples();
        };
        window.ContentRendered+=WarmVoice;
        InitChat();
        InitLive();
        Btn("Local").Click += delegate { Mode(false); };
        Btn("Agent").Click += delegate { Mode(true); };
        Btn("Choose").Click += delegate {
            using (var picker = new System.Windows.Forms.FolderBrowserDialog()) {
                picker.Description = "选择 Codex 工作目录";
                picker.SelectedPath = folder;
                if (picker.ShowDialog() == System.Windows.Forms.DialogResult.OK) {
                    folder = picker.SelectedPath;
                    UpdateFolder();
                }
            }
        };
        foreach (var cmd in Desktop.Actions.Keys) {
            var btn = new Button { Content=cmd, Margin=new Thickness(3), Padding=new Thickness(5,10,5,10) };
            btn.Click += delegate { input.Text = cmd; Submit(); };
            Ui<Panel>("Commands").Children.Add(btn);
        }
        Btn("Clear").Click += delegate { input.Clear(); if(chat) ClearChat(); else if(agent) result.Clear(); Hint(); };
        Btn("Mic").Click += delegate { if(Busy) Stop(); else ToggleMic(); };
        Btn("VoiceKey").Click += delegate { if(Busy) Stop(); else ToggleMic(); };
        Btn("Send").Click += delegate { if (Busy) Stop(); else Submit(); };
        deadline = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        deadline.Tick += delegate { Stop(); Notify("单次收音最长 30 秒，请分段说。", true); };
        Mode(false,true);
    }

    async void WarmVoice(object sender,EventArgs args) {
        window.ContentRendered-=WarmVoice;
        try { await Task.WhenAll(Task.Run((Action)Voice.WarmUp),bridge.Warm()); }
        catch (Exception ex) { Notify("本地语音模型加载失败。"+ex.Message,true); }
    }

    IntPtr Messages(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
        if(msg==0x312 && wParam.ToInt32()==2) {
            handled=true;
            DisableLive();
            Stop();
            Notify("实时感知和键鼠控制已关闭。");
            return IntPtr.Zero;
        }
        if (msg == 0x312 && wParam.ToInt32() == 1) {
            handled = true;
            if (Busy) Stop(); else ToggleMic();
        }
        return IntPtr.Zero;
    }
    void Notify(string text, bool warning=false) {
        Label("Notice").Text = text;
        Label("Notice").Foreground = warning ? peach : muted;
        if (warning) { if(!Busy) DisplaySignal(Signal.Error); Subtitle(text); }
        else if (!Busy && !chat) Subtitle(text.StartsWith("已")?text:"");
    }
    void Hint() {
        Notify(chat ? ChatHint : agent ? "语音在本机转写。点发送后，Codex 可读取所选项目并将任务及相关内容发往模型。"
                     : "本地识别，匹配后立即执行。说「呼叫代码助手」切换到任务听写。");
    }
    void UpdateFolder() {
        Label("Folder").Text = "工作目录   " + folder;
        Label("Folder").ToolTip = folder;
    }
    void Mode(bool useAgent,bool useChat=false) {
        if (Busy) return;
        if(!useChat && live!=null) DisableLive();
        Subtitle("");
        if (chat) chatDraft=input.Text; else if (agent) codexDraft = input.Text; else localDraft = input.Text;
        chat = useChat;
        agent = useAgent;
        input.Text = chat ? chatDraft : agent ? codexDraft : localDraft;
        input.AcceptsReturn = agent;
        input.Height = agent ? 74 : 39;
        Label("Placeholder").Text = chat ? "问点什么，或告诉我想做的事…" : agent ? "说出任务，或在这里输入…" : "输入口令，如“打开记事本”";
        Label("Caption").Text = chat ? "当前对话" : agent ? "Codex 回复" : "可用口令  ·  点击执行";
        foreach (string name in new[]{"Chat","Agent","Local"}) {
            bool current = name == (chat ? "Chat" : agent ? "Agent" : "Local");
            Btn(name).Background = ColorOf(current ? "#68E4FA" : "Transparent");
            Btn(name).Foreground = current ? mint : muted;
        }
        Ui<FrameworkElement>("Workspace").Visibility = result.Visibility = agent ? Visibility.Visible : Visibility.Collapsed;
        Ui<FrameworkElement>("Examples").Visibility = agent || chat ? Visibility.Collapsed : Visibility.Visible;
        Ui<FrameworkElement>("WakeBar").Visibility = transcript.Visibility = chat ? Visibility.Visible : Visibility.Collapsed;
        ShowExamples();
        UpdateFolder();
        Refresh();
        Hint();
    }
    void Refresh() {
        bool hearing = engine != null;
        foreach(string id in new[]{"Chat","Local","Agent","Choose","Clear","Commands","Prompts"})
            Ui<UIElement>(id).IsEnabled = !Busy;
        input.IsReadOnly = Busy;
        Btn("Send").Content = Busy ? "取消" : agent ? "发送给 Codex" : "执行";
        Btn("Send").Background = Busy ? peach : mint;
        Label("State").Text = hearing ? "正在收音" : request != null ? "Codex 运行中" : "麦克风已关闭";
        Label("Headline").Text = hearing ? (agent ? "请说出你的任务" : "请说一句口令") :
            request != null ? "正在等待 Codex 回复" : agent ? "说出你的任务" : "说一句电脑口令";
        Btn("Connection").Visibility=chat ? Visibility.Visible : Visibility.Collapsed;
        if (chat) RefreshChat();
        else { Label("KeyHint").Text=keyText; Btn("Mic").ToolTip="开始或取消本次语音"; }
        if(!chat) DisplaySignal(hearing ? Signal.Listening : request!=null ? Signal.Task : Signal.Off);
    }

    void ReleaseMic() {
        deadline.Stop();
        var e = engine;
        engine = null;
        if (e != null) { e.RecognizeAsyncCancel(); e.Dispose(); }
        Refresh();
    }
    void Stop() {
        if (session!=null) { session.Cancel(); return; }
        if (engine != null) { ReleaseMic(); Notify("已取消本次语音。"); }
        if (request != null) request.Cancel();
    }
    internal void ToggleMic(Stream sample=null) {
        if (chat) { if (Busy) Stop(); else RunChat(false,null); return; }
        if (request != null) return;
        if (engine != null) { Stop(); return; }
        try {
            var e = engine = Desktop.Engine(agent);
            e.AudioLevelUpdated += (s,ev) => window.Dispatcher.BeginInvoke(new Action(() => {
                if (engine == e) DrawWave(ev.AudioLevel);
            }));
            RecognitionResult rejected = null;
            e.SpeechRecognitionRejected += (s,ev) => rejected = ev.Result;
            e.RecognizeCompleted += (s,ev) => window.Dispatcher.BeginInvoke(new Action(async () => {
                if (e != engine) return;
                Exception error = ev.Error;
                var hit = error == null && !ev.Cancelled ? ev.Result ?? (agent ? rejected : null) : null;
                string text = hit == null ? "" : hit.Text;
                float score = hit == null ? 0 : hit.Confidence;
                bool fallback = false;
                if (agent && hit != null) {
                    Label("State").Text = "本地转写中";
                    Label("Headline").Text = "正在转写任务";
                    DisplaySignal(Signal.Processing);
                    try {
                        var audio = hit.Audio;
                        string transcript = await Task.Run(() => Voice.Recognize(audio));
                        if (transcript.Length>0) text = transcript;
                        else fallback = true;
                    } catch (Exception ex) { fallback = true; System.Diagnostics.Debug.WriteLine(ex); }
                    if (e != engine) return;
                }
                ReleaseMic();
                if (error != null) Notify(error.Message,true);
                else if (text == "") Notify("没有听清，请靠近麦克风再试，或直接输入文字。",true);
                else {
                    Heard(text, score);
                    if (fallback) Notify("SenseVoice 未返回文字，已使用 Windows 听写，请核对草稿。",true);
                }
            }));
            if (sample == null) e.SetInputToDefaultAudioDevice(); else e.SetInputToWaveStream(sample);
            Refresh();
            Notify("停顿后自动结束。再按快捷键或点击取消可放弃本次语音。");
            deadline.Start();
            e.RecognizeAsync(RecognizeMode.Single);
        } catch (Exception ex) { ReleaseMic(); Notify("语音不可用，请检查简体中文语音包和麦克风。"+ex.Message,true); }
    }
    internal void Heard(string text, float confidence) {
        if (agent) {
            input.AppendText((input.Text.Length==0 ? "" : "\n")+text);
            input.ScrollToEnd();
            Expand();
            Notify("已写入草稿，请检查文字和工作目录。尚未发送。");
        } else {
            input.Text = text;
            if (confidence < .8f && mini.IsVisible) Expand();
            if (confidence < .8f) Notify("识别把握较低，请核对后手动执行。",true);
            else Submit();
        }
    }
    async void Submit() {
        if (Busy) return;
        var text = input.Text.Trim();
        if (text.Length==0) { Notify("请先说话或输入文字。",true); return; }
        if (chat) { input.Clear(); RunChat(false,text); return; }
        if (!agent) {
            string cmd = Dialogue.Command(text) ?? Desktop.Normalize(text);
            if (cmd == Desktop.Ask) { input.Clear(); Mode(true); ToggleMic(); return; }
            Action run;
            if (!Desktop.Actions.TryGetValue(cmd,out run)) {
                Notify("未匹配可用口令。自由描述的任务请切换到 Codex 任务。",true);
                return;
            }
            try { DisplaySignal(Signal.Off); run(); Notify("已执行  ·  "+cmd); }
            catch (Exception ex) { Notify("无法执行  ·  " + ex.Message,true); }
            return;
        }
        request = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        Refresh();
        result.Text = "正在处理…";
        Notify("已提交只读任务。按 Esc 或点击取消可停止等待。");
        try {
            result.Text = await Codex.Ask(folder,text,request.Token,false,bridge.CodeModel);
            result.ScrollToHome();
            Notify("已收到回复。每次发送都使用独立会话。");
        } catch (Exception ex) {
            result.Text = request.IsCancellationRequested ? "已取消或超过 5 分钟。" : ex.Message;
            Notify("本次任务未完成，草稿已保留。",true);
        } finally { request.Dispose(); request=null; Refresh(); Subtitle(result.Text); }
    }
}
