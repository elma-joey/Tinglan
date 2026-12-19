using System;
using System.IO;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Threading;

class Smoke {
    static Assistant ui;
    static T Get<T>(string name) where T:class { return (T)ui.window.FindName(name); }
    static void Click(string name) { Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
    static void Check(bool ok,string title) { if (!ok) throw new Exception(title); Console.WriteLine("PASS "+title); }
    static void Snapshot(string file,int width=598,int height=828,bool compact=false) {
        if(!compact) {
            ui.window.Width=width;
            ui.window.Height=height;
            ui.window.UpdateLayout();
        }
        var layout = (FrameworkElement)(compact?ui.mini:ui.window).Content;
        layout.Measure(new Size(width,height));
        layout.Arrange(new Rect(0,0,width,height));
        layout.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var c = visual.RenderOpen()) {
            if(!compact)c.DrawRectangle(ui.window.Background,null,new Rect(0,0,width,height));
            c.DrawRectangle(new VisualBrush(layout){ ViewboxUnits=BrushMappingMode.Absolute, Viewbox=new Rect(0,0,width,height) },null,new Rect(0,0,width,height));
        }
        bitmap.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var s = File.Create(file)) png.Save(s);
    }
    static async Task Voice(string phrase) {
        using (var stream=new MemoryStream())
        using (var tts = new SpeechSynthesizer()) {
            tts.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
            tts.SetOutputToWaveStream(stream);
            tts.Speak(phrase);
            tts.SetOutputToNull();
            stream.Position=0;
            ui.ToggleMic(stream);
            for(int i=0;i<100 && !Get<Button>("Local").IsEnabled;i++) await Task.Delay(100);
            Console.WriteLine("ASR "+Get<TextBox>("Input").Text+" | "+Get<TextBlock>("Notice").Text);
        }
    }
    static MemoryStream Speech(string phrase) {
        var stream=new MemoryStream();
        using(var tts=new SpeechSynthesizer()) {
            tts.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
            tts.SetOutputToAudioStream(stream,new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
                System.Speech.AudioFormat.AudioBitsPerSample.Sixteen,System.Speech.AudioFormat.AudioChannel.Mono));
            tts.Speak(phrase);
            tts.SetOutputToNull();
        }
        stream.Position=0;
        return stream;
    }
    static void QueueVoice(string phrase) {
        ui.samples.Enqueue(Speech(phrase));
    }
    // Pace PCM like a real device so the speculative decode can finish during the pause.
    sealed class Playback : MemoryStream {
        readonly System.Diagnostics.Stopwatch time=new System.Diagnostics.Stopwatch();
        internal Playback(byte[] pcm):base(pcm) {}
        public override int Read(byte[] buffer,int offset,int count) {
            if(!time.IsRunning) time.Start();
            int n=base.Read(buffer,offset,count);
            int wait=(int)(Position/32-time.ElapsedMilliseconds);
            if(wait>0) Thread.Sleep(wait);
            return n;
        }
    }
    static void CheckSpeech(string phrase,string expected) {
        using(var data=Speech(phrase)) {
            data.SetLength(data.Length+32000);
            byte[] pcm=data.ToArray();
            int end=0;
            for(int i=0;i<pcm.Length;i+=2)
                if(Math.Abs((int)BitConverter.ToInt16(pcm,i))>500) end=i/32;
            using(var playback=new Playback(pcm)) {
                var text=FastSpeech.Listen(false,playback,x=>{},CancellationToken.None);
                long tail=playback.Position/32-end;
                Console.WriteLine("Playback: "+text+" | trailing audio "+tail+" ms");
                Check(tail>=0 && tail<750 && (expected==null ?
                    Dialogue.Command(text)==null && Dialogue.Reply(text)=="好的，我不操作。" :
                    Dialogue.Command(text)==expected),"paced command: "+phrase);
            }
        }
    }
    static async Task Idle() {
        for(int i=0;i<300 && !Get<Button>("Local").IsEnabled;i++) await Task.Delay(50);
        Check(Get<Button>("Local").IsEnabled,"microphone released");
    }
    static async Task Test() {
        Check(Dialogue.Command("打开飞书")=="打开飞书" && Dialogue.Command("帮我把飞书打开一下")=="打开飞书","Feishu intent kept local");
        Check(Dialogue.WantsScreen("贾维斯，帮我看看这个报错") && Dialogue.WantsScreen("屏幕上有什么？")
            && Dialogue.WantsScreen("请识别一下屏幕上的文字") && !Dialogue.WantsScreen("看屏功能怎么用")
            && !Dialogue.WantsScreen("看看屏幕，但不要发送截图"),"explicit screen requests only");
        ui=new Assistant();
        ui.window.ShowInTaskbar=false;
        ui.window.ShowActivated=false;
        ui.window.Opacity=0;
        ui.window.Show();
        Console.WriteLine(Get<TextBlock>("KeyHint").Text);
        ui.window.Hide();
        for(int i=0;i<100 && Get<Button>("Connection").Content.ToString().Contains("正在连接");i++) await Task.Delay(30);
        Snapshot("small.png",480,606);
        Snapshot("jarvis.png");
        ui.mini.Opacity=0;
        Click("Float");
        Check(ui.mini.IsVisible && !ui.window.IsVisible,"compact mode");
        Snapshot("mini.png",356,72,true);
        ((Button)ui.mini.FindName("Expand")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!ui.mini.IsVisible && ui.window.IsVisible,"return to full window");
        ui.window.Hide();
        Click("Local");
        Snapshot("desktop.png");
        string last="";
        foreach(var cmd in new System.Collections.Generic.List<string>(Desktop.Actions.Keys)) {
            var word=cmd;
            Desktop.Actions[word]=()=>last=word;
        }
        var input=Get<TextBox>("Input");
        ui.Heard("打开计算器",.3f);
        Check(last=="","low confidence");
        input.Text="打开计算器 & other";
        Click("Send");
        Check(last=="","reject arbitrary commands");
        foreach(var cmd in Desktop.Actions.Keys) {
            last="";
            await Voice(cmd);
            Check(last==cmd,"voice action: "+cmd);
        }
        last="";
        input.Text="打开记事本";
        Click("Agent");
        await Voice("请帮我检查这个项目");
        Check(input.Text=="请帮我检查这个项目" && Get<TextBox>("Result").Text.Length==0,"accurate dictation into draft");
        input.Text="打开计算器";
        ui.Heard("请帮我检查这个项目",.98f);
        Check(last=="","separate modes");
        Click("Local");
        Check(input.Text=="打开记事本","local draft");
        Click("Agent");
        Check(input.Text.Contains("请帮我检查这个项目"),"codex draft");
        Click("Clear");
        Snapshot("codex.png");
        Check(Codex.Find()!=null,"CLI discovery");
        string dir = Directory.GetCurrentDirectory();
        string prompt="检查项目 & echo 你好 | 100%";
        string answer=await Codex.Ask(dir,prompt,CancellationToken.None);
        Check(answer==prompt,"UTF-8 stdin and stdout");
        using(var ct=new CancellationTokenSource(500)) {
            try { await Codex.Ask(dir,"wait",ct.Token); throw new Exception("cancel"); }
            catch (OperationCanceledException) { Console.WriteLine("PASS cancellation"); }
        }
        input.Text=prompt;
        Click("Send");
        for(int i=0;i<50 && !Get<Button>("Local").IsEnabled;i++) await Task.Delay(100);
        Check(Get<TextBox>("Result").Text==prompt,"response in UI");
        Click("Chat");
        Check(Dialogue.Command("请帮我把计算器打开一下。")=="打开计算器","natural command");
        Check(Dialogue.Command("声音调小一点")=="调小音量","volume");
        Check(Dialogue.Command("不要打开画图")==null && Dialogue.Command("打开计算器再打开画图")==null,"no partial commands");
        QueueVoice("打开飞书");
        Click("Mic"); await Idle();
        Check(last=="打开飞书" && Get<TextBox>("Transcript").Text.Contains("已打开飞书") && ui.spoken==1,"mic -> local Feishu and spoken confirmation without Codex");
        Check(Dialogue.Command("不要打开飞书")==null && Dialogue.Reply("不要打开飞书")=="好的，我不操作。","negative command stays local");
        Check(Dialogue.Command("打开未知应用")==null && Dialogue.Reply("打开未知应用")!=null,"unsupported app stays local");
        await Task.Run(()=>{
            CheckSpeech("贾维斯，打开飞书","打开飞书");
            CheckSpeech("帮我把飞书打开一下","打开飞书");
            CheckSpeech("不要打开飞书",null);
        });
        var open=Desktop.Actions["打开飞书"];
        Desktop.Actions["打开飞书"]=()=>{throw new InvalidOperationException("测试快捷方式缺失");};
        input.Text="打开飞书";
        Click("Send"); await Idle();
        Check(Get<TextBox>("Transcript").Text.Contains("无法打开飞书。测试快捷方式缺失"),"local launch failure reported");
        Desktop.Actions["打开飞书"]=open;
        int beforeWake=ui.spoken;
        last="";
        Click("Clear");
        QueueVoice("打开画图");
        QueueVoice("贾维斯");
        QueueVoice("帮我把计算器打开一下");
        QueueVoice("现在几点了");
        QueueVoice("休息吧");
        QueueVoice("打开记事本");
        QueueVoice("贾维斯");
        QueueVoice("停止监听");
        Click("Wake");
        Snapshot("standby.png");
        for (int i=0;i<200 && Get<Button>("Wake").IsEnabled;i++) {
            if (Get<TextBlock>("State").Text=="正在说话") {
                Snapshot("speaking.png");
                Click("Float");
                Check(Get<TextBlock>("State").Text=="正在说话","switch without cancelling speech");
                Snapshot("mini-reply.png",356,126,true);
                break;
            }
            await Task.Delay(25);
        }
        await Idle();
        ((Button)ui.mini.FindName("Expand")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ui.window.Hide();
        var dialog=Get<TextBox>("Transcript");
        Console.WriteLine(dialog.Text);
        Console.WriteLine(Get<TextBlock>("Notice").Text);
        Console.WriteLine("TTS waves: "+ui.spoken);
        Check(last=="打开计算器" && dialog.Text.Contains("现在是") && dialog.Text.Contains("已停止监听") && !dialog.Text.Contains("记事本") && !dialog.Text.Contains("画图"),"wake, command, follow-up, sleep, wake, off");
        Check(ui.spoken-beforeWake==6,"spoken replies");
        QueueVoice("贾维斯，帮我打开计算器");
        QueueVoice("停止监听");
        last="";
        Click("Wake"); await Idle();
        Check(last=="打开计算器" && ui.samples.Count==0,"wake and command in one phrase");
        QueueVoice("贾维斯");
        Click("Wake");
        Click("Wake");
        await Idle();
        Check(Get<TextBlock>("State").Text=="麦克风已关闭" && ui.samples.Count==0,"cancel wake listener");
        int speechCount=ui.spoken;
        Click("Clear");
        Get<CheckBox>("ReadAloud").IsChecked=false;
        input.Text="帮我看看屏幕上的报错"; Click("Send"); await Idle();
        Check(dialog.Text.Contains("看屏已关闭") && ui.captures==0,"screen opt-in required");
        Click("Clear");
        input.Text="聊一聊太阳系"; Click("Send"); Snapshot("thinking.png"); await Idle();
        input.Text="展开讲讲"; Click("Send"); await Idle();
        Check(dialog.Text.Contains("接着聊火星") && ui.spoken==speechCount,"context and silent mode");
        input.Text="检查进程"; Click("Send"); await Idle();
        Check(dialog.Text.Contains("当前会话 1") && !dialog.Text.Contains("流式片段"),"one warm thread, final replaces deltas");
        Check(Get<Button>("Connection").Content.ToString().Contains("GPT-6.1 Terra  ·  Priority"),"connected model and tier");
        input.Text="打开飞书，搜索张三"; Click("Send"); await Idle();
        Check(dialog.Text.Contains("连续操作需要开启") && ui.captures==0,"control requires three switches");
        Check(Assistant.VisualRequest("打开飞书")==null && Assistant.VisualRequest("视觉操作，向下滚动")=="向下滚动","local vs visual routing");
        int denied=0;
        foreach(var action in new[]{"click","type","scroll_down","shell"}) {
            try {Assistant.CheckedStep("搜索张三",action,action=="click"?"发送":"李四");}
            catch(InvalidOperationException) {denied++;}
        }
        Check(denied==4,"deny unrelated actions and injected text");
        Get<CheckBox>("ScreenMode").IsChecked=true;
        ui.window.Show();
        input.Text="看看屏幕上的报错"; Click("Send"); await Idle();
        Check(ui.window.IsVisible && ui.captures==1 && dialog.Text.Contains("看到了测试图片"),"one JPEG and window restored");
        ui.window.Hide();
        input.Text="不要看屏幕"; Click("Send"); await Idle();
        input.Text="打开飞书"; Click("Send"); await Idle();
        input.Text="聊聊太阳系"; Click("Send"); await Idle();
        Check(ui.captures==1 && dialog.Text.EndsWith("火星"),"no image for negative, local or ordinary prompts");
        Get<CheckBox>("ScreenMode").IsChecked=false;
        input.Text="再看看屏幕"; Click("Send"); await Idle();
        Check(ui.captures==1 && dialog.Text.EndsWith("再说「看看屏幕」。"),"disabling screen sharing stops new captures");
        input.Text="等待取消"; Click("Send");
        for(int i=0;i<80 && !dialog.Text.Contains("流式片段");i++) await Task.Delay(30);
        Check(dialog.Text.Contains("流式片段"),"stream before completion");
        Click("Send"); await Idle();
        Check(!dialog.Text.Contains("流式片段"),"cancel stream");
        input.Text="检查进程"; Click("Send"); await Idle();
        Check(dialog.Text.EndsWith("当前会话 1"),"reconnect after cancellation");
        Click("Clear");
        input.Text="检查进程"; Click("Send"); await Idle();
        Check(dialog.Text.EndsWith("当前会话 2"),"clear rotates warm thread");
        input.Text="换个话题"; Click("Send"); await Idle();
        Check(!dialog.Text.Contains("接着聊火星"),"clear context");
        Check(LiveCommand.Parse("不要点击设置")==null && LiveCommand.Parse("请点击设置按钮").label=="设置" &&
            LiveCommand.Parse("输入 Hello world!").label=="Hello world!" && LiveCommand.Sensitive.IsMatch("确认发送"),"explicit control syntax");
        input.Text="输入文字：测试内容"; Click("Send"); await Idle();
        Check(!dialog.Text.Contains("测试内容") && dialog.Text.Contains("先打开实时感知"),"control off and no dictation leak");
        var monitor=Get<CheckBox>("Live");
        monitor.IsChecked=true;
        for(int i=0;i<100 && !Get<CheckBox>("Control").IsEnabled;i++) await Task.Delay(40);
        Console.WriteLine("Live: "+monitor.IsChecked+" / "+Get<TextBlock>("Notice").Text);
        Check(Get<CheckBox>("Control").IsEnabled && Get<CheckBox>("Control").IsChecked!=true,"local worker starts without input permission");
        input.Text="屏幕有变化吗"; Click("Send"); await Idle();
        Check(dialog.Text.Contains("最近没有检测到明显变化"),"local changes without model");
        Get<CheckBox>("ScreenMode").IsChecked=true;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        input.Text="看看屏幕"; Click("Send"); await Idle();
        Console.WriteLine("Mock live screen answer ms "+watch.ElapsedMilliseconds);
        Check(dialog.Text.EndsWith("看到了测试图片") && ui.captures==1,"use latest live frame");
        input.Text="对比刚才的屏幕"; Click("Send"); await Idle();
        Check(dialog.Text.Contains("最近没有两张不同的画面"),"no history fabricated for a stable screen");
        var connection=new ChatBridge();
        try {
            using(var limit=new CancellationTokenSource(5000)) {
                string comparison=await connection.Ask("比较两张图片","/9j/YQ==",s=>{},limit.Token,"/9j/Yg==");
                Check(comparison=="先旧后新","two-image request preserves order");
                Check(connection.CodeModel=="gpt-6.3-astra","project model discovered");
                string status="";
                connection.Status=(title,detail)=>status=title;
                await connection.Ask("分析这份长文",null,s=>{},limit.Token,null,null,true);
                Check(status.Contains("Sol") && !status.Contains("Priority"),"isolated document model and tier");
                string visualAnswer=await connection.Ask("搜索张三","/9j/YQ==",s=>{},limit.Token,null,null,false,(action,label,serial)=>{
                    var step=Assistant.CheckedStep("搜索张三",action,label);
                    Check(step.op==(serial==1?"click":"type"),"checked visual step "+serial);
                    return Task.FromResult("frame"+serial);
                });
                Check(visualAnswer=="核对了两个新画面" && status.Contains("Terra"),"desktop tool rechecks both frames");
                string current="";
                for(int i=1;i<=17;i++) {
                    current=await connection.Ask("用户：检查进程",null,s=>{},limit.Token);
                    if(i<=16 && current!="当前会话 1") throw new Exception("chat was rotated early");
                }
                Check(current=="当前会话 5","16 turns on warm chat then rotate, images and tools isolated");
            }
        } finally {connection.Close();}
        monitor.IsChecked=false;
        Check(!Get<CheckBox>("Control").IsEnabled,"turn off monitoring disables control");
        Get<CheckBox>("ScreenMode").IsChecked=false;
        Click("Clear");
        input.Text="让代码助手检查这个项目"; Click("Float"); Click("Send"); await Idle();
        Check(ui.window.IsVisible && !ui.mini.IsVisible && input.Text.Contains("检查这个项目") && Get<TextBox>("Result").Text==prompt,"restore to draft only");
        ui.window.Close();
    }
    [STAThread] static int Main() {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        int code=1;
        app.Startup+=async delegate {
            try { await Test(); code=0; } catch(Exception ex) { Console.WriteLine(ex); }
            app.Shutdown();
        };
        app.Run();
        return code;
    }
}
