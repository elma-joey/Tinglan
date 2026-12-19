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
    static void QueueVoice(string phrase) {
        var stream=new MemoryStream();
        using(var tts=new SpeechSynthesizer()) {
            tts.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
            tts.SetOutputToWaveStream(stream);
            tts.Speak(phrase);
            tts.SetOutputToNull();
        }
        stream.Position=0;
        ui.samples.Enqueue(stream);
    }
    static async Task Idle() {
        for(int i=0;i<300 && !Get<Button>("Local").IsEnabled;i++) await Task.Delay(50);
        Check(Get<Button>("Local").IsEnabled,"microphone released");
    }
    static async Task Test() {
        ui=new Assistant();
        ui.window.ShowInTaskbar=false;
        ui.window.ShowActivated=false;
        ui.window.Opacity=0;
        ui.window.Show();
        Console.WriteLine(Get<TextBlock>("KeyHint").Text);
        ui.window.Hide();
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
        Check(ui.spoken==6,"spoken replies");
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
        input.Text="聊一聊太阳系"; Click("Send"); Snapshot("thinking.png"); await Idle();
        input.Text="展开讲讲"; Click("Send"); await Idle();
        Check(dialog.Text.Contains("接着聊火星") && ui.spoken==speechCount,"context and silent mode");
        Click("Clear");
        input.Text="换个话题"; Click("Send"); await Idle();
        Check(!dialog.Text.Contains("接着聊火星"),"clear context");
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
