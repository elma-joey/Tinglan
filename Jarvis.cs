using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Speech.Synthesis;
using System.Speech.Recognition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Assistant {
    const string ChatHint = "唤醒监听在本机进行。对话时，常用口令在本地执行，其他问题及最近 4 轮问答会发送到 Codex。";
    bool chat, wake;
    string chatDraft="", status="", heading="";
    TextBox transcript;
    CancellationTokenSource session;
    readonly Queue<string> turns = new Queue<string>();
#if SMOKE
    internal readonly Queue<Stream> samples=new Queue<Stream>();
    internal int spoken;
#endif

    void InitChat() {
        transcript=Ui<TextBox>("Transcript");
        Btn("Chat").Click+=delegate { Mode(false,true); };
        Btn("Wake").Click+=delegate { if (Busy) Stop(); else RunChat(true,null); };
        foreach(string name in new[]{"ExampleTime","ExampleAction","ExampleChat"}) {
            var b=Btn(name);
            b.Click+=delegate { input.Text=(string)b.Content; input.Focus(); input.SelectAll(); };
        }
    }
    void ShowExamples() {
        Ui<RowDefinition>("HeroRow").Height =
            new GridLength(!chat || transcript.Text.Length>0 ? 1.4 : 2.6,GridUnitType.Star);
        if (chat) {
            Label("Caption").Text=transcript.Text.Length==0?"试着说":"当前对话";
            Btn("Clear").Visibility=transcript.Text.Length==0 && input.Text.Length==0 ? Visibility.Hidden : Visibility.Visible;
        } else Btn("Clear").Visibility=Visibility.Visible;
        transcript.Visibility=chat && transcript.Text.Length>0 ? Visibility.Visible : Visibility.Collapsed;
        Ui<FrameworkElement>("Prompts").Visibility=chat && transcript.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void ClearChat() {
        turns.Clear();
        Subtitle("");
        transcript.Clear();
        Refresh();
        ShowExamples();
    }
    void AddLine(string name, string message) {
        if (transcript.Text.Length>12000) transcript.Text=transcript.Text.Substring(transcript.Text.IndexOf('\n',4000)+1);
        Subtitle(name+"   "+message);
        transcript.AppendText((transcript.Text.Length==0 ? "" : "\n\n")+name+"   "+message);
        ShowExamples();
        transcript.ScrollToEnd();
    }
    void Stage(Signal kind,string state,string title) {
        signal=kind;
        status=state;
        heading=title;
        Refresh();
    }
    void RefreshChat() {
        Btn("Wake").Content=wake ? "关闭语音唤醒" : "开启语音唤醒";
        Btn("Wake").Foreground=wake ? peach : mint;
        Btn("Wake").IsEnabled=wake || !Busy;
        Btn("Send").Content=Busy ? "停止" : "发送";
        Label("State").Text=Busy ? status : "麦克风已关闭";
        Label("Headline").Text=Busy ? heading : "你好，我是贾维斯";
        Label("KeyHint").Text=Busy ? (wake && signal==Signal.Listening ? "说「休息吧」结束对话   /   Esc 停止监听" :
            signal==Signal.Speaking || signal==Signal.Processing ? "收音已暂停   /   Esc 停止" : "按 Esc 或点击声环停止") : keyText;
        DisplaySignal(Busy ? signal : Signal.Off);
    }

    async Task<string> Listen(bool waiting, CancellationToken token) {
        Stage(waiting ? Signal.Standby : Signal.Listening, waiting ? "等待唤醒" : "正在收音",waiting ? "说「贾维斯」唤醒我" : "我在听，请说");
        using (var ear=Desktop.Engine(true))
        using (var limit=CancellationTokenSource.CreateLinkedTokenSource(token)) {
            if (waiting) {
                ear.InitialSilenceTimeout=TimeSpan.Zero;
                ear.SpeechDetected+=(s,e)=>{
                    try { limit.CancelAfter(TimeSpan.FromSeconds(30)); }
                    catch (ObjectDisposedException) {}
                };
                ear.EndSilenceTimeout=TimeSpan.FromMilliseconds(850);
                ear.EndSilenceTimeoutAmbiguous=TimeSpan.FromMilliseconds(1100);
            } else {
                ear.InitialSilenceTimeout=TimeSpan.FromSeconds(12);
                limit.CancelAfter(TimeSpan.FromSeconds(30));
            }
            var done=new TaskCompletionSource<RecognitionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            RecognitionResult rejected=null;
            ear.SpeechRecognitionRejected+=(s,ev)=>rejected=ev.Result;
            ear.RecognizeCompleted+=(s,ev)=>{
                if (ev.Error!=null) done.TrySetException(ev.Error);
                else done.TrySetResult(ev.Cancelled ? null : ev.Result ?? rejected);
            };
            if (!waiting) ear.AudioLevelUpdated+=(s,ev)=>window.Dispatcher.BeginInvoke(new Action(()=>{
                if(!done.Task.IsCompleted && !token.IsCancellationRequested) DrawWave(ev.AudioLevel);
            }));
#if SMOKE
            if (samples.Count==0) throw new Exception("Missing voice fixture");
            ear.SetInputToWaveStream(samples.Dequeue());
#else
            ear.SetInputToDefaultAudioDevice();
#endif
            ear.RecognizeAsync(RecognizeMode.Single);
            using (limit.Token.Register(()=>done.TrySetCanceled())) {
                RecognitionResult hit;
                try { hit=await done.Task; }
                catch (OperationCanceledException) {
                    ear.RecognizeAsyncCancel();
                    token.ThrowIfCancellationRequested();
                    return "";
                }
                token.ThrowIfCancellationRequested();
                if (hit==null || hit.Audio==null) return "";
                if (!waiting) Stage(Signal.Processing,"本地转写","正在听懂你的话");
                var audio=hit.Audio;
                string text=await Task.Run(()=>Voice.Recognize(audio),token);
                token.ThrowIfCancellationRequested();
#if SMOKE
                Console.WriteLine("Heard: "+text+" / "+hit.Text);
#endif
                return text;
            }
        }
    }

    async Task Speak(string answer,CancellationToken token) {
        if (Ui<CheckBox>("ReadAloud").IsChecked!=true) return;
        Stage(Signal.Speaking,"正在说话","正在语音回复");
        try {
            using(var speaker=new SpeechSynthesizer()) {
                speaker.SelectVoiceByHints(VoiceGender.NotSet,VoiceAge.NotSet,0,CultureInfo.GetCultureInfo("zh-CN"));
                var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                speaker.VisemeReached+=(s,e)=>window.Dispatcher.BeginInvoke(new Action(()=>{
                    if (!token.IsCancellationRequested && signal==Signal.Speaking)
                        DrawWave(e.Viseme==0 ? 0 : 28+e.Viseme%7*7);
                }));
                speaker.SpeakCompleted+=(s,e)=>{
                    if (e.Error!=null) done.TrySetException(e.Error);
                    else done.TrySetResult(true);
                };
#if SMOKE
                using (var wave=new MemoryStream()) {
                speaker.SetOutputToWaveStream(wave);
#endif
                speaker.SpeakAsync(answer.Length>240 ? answer.Substring(0,240)+"。其余内容请看屏幕。" : answer);
                using(token.Register(()=>speaker.SpeakAsyncCancelAll())) await done.Task;
#if SMOKE
                speaker.SetOutputToNull();
                if (wave.Length>1000) {
                    if (spoken==0) File.WriteAllBytes("reply.wav",wave.ToArray());
                    spoken++;
                }
                }
#endif
            }
            await Task.Delay(280,token);
        } catch (OperationCanceledException) { throw; }
          catch (Exception ex) { Notify("语音输出不可用，请查看文字。"+ex.Message,true); }
    }

    async void RunChat(bool continuous,string typed) {
        if (Busy) return;
        wake=continuous;
        session=new CancellationTokenSource();
        var token=session.Token;
        string draft=null;
        bool waiting=continuous;
        string lastCommand=null;
        bool failed=false;
        try {
            Notify(ChatHint);
            do {
                token.ThrowIfCancellationRequested();
                var text=typed ?? await Listen(waiting,token);
                string rest;
                bool named=Dialogue.SplitWake(text,out rest);
                if (waiting && !named) {
                    await Task.Delay(80,token);
                    continue;
                }
                if (String.IsNullOrWhiteSpace(text)) {
                    if (!continuous) Notify("没有听清，请再说一次。",true);
                    waiting=true;
                    turns.Clear();
                    lastCommand=null;
                    continue;
                }
                waiting=false;
                if (named) text=rest;
                if (named && text.Length==0) {
                    AddLine("贾维斯","我在，请说。");
                    await Speak("我在，请说。",token);
                    continue;
                }
                AddLine("你",text);
                string clean=Dialogue.Clean(text);
                bool off=clean=="关闭唤醒" || clean=="关闭语音唤醒" || clean=="停止监听" || clean=="关闭麦克风";
                if (off || clean=="结束对话" || clean=="休息" || clean=="再见" || clean=="先这样" || clean=="不用了") {
                    turns.Clear();
                    lastCommand=null;
                    string goodbye=off ? "好的，已停止监听。" : continuous ? "好的，需要时再叫我。" : "好的，再见。";
                    AddLine("贾维斯",goodbye);
                    await Speak(goodbye,token);
                    if (off) break;
                    waiting=true;
                    continue;
                }
                draft=Dialogue.Draft(text);
                if (draft!=null) {
                    await Speak("请在代码助手里确认任务。",token);
                    break;
                }
                var command=Dialogue.Command(text);
                if (lastCommand=="调大音量" || lastCommand=="调小音量") {
                    if (clean=="大" || clean=="大点" || clean=="调大") command="调大音量";
                    if (clean=="小" || clean=="小点" || clean=="调小") command="调小音量";
                }
                lastCommand=command;
                string answer;
                if (command!=null) {
                    Desktop.Actions[command]();
                    answer="已"+command+"。";
                } else {
                    answer=Dialogue.Reply(text);
                    if (answer==null) {
                        Stage(Signal.Processing,"Codex 对话","正在思考");
                        using (var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)) {
                            timeout.CancelAfter(TimeSpan.FromSeconds(75));
                            answer=await Codex.Chat(Dialogue.Prompt(turns,text),timeout.Token);
                        }
                    }
                }
                token.ThrowIfCancellationRequested();
                AddLine("贾维斯",answer);
                turns.Enqueue("用户："+text+"\n贾维斯："+answer.Substring(0,Math.Min(answer.Length,500)));
                while(turns.Count>4) turns.Dequeue();
                await Speak(answer,token);
            } while(continuous);
        } catch (Exception ex) {
            draft=null;
            if (token.IsCancellationRequested) { turns.Clear(); Notify("已停止，麦克风已关闭。"); }
            else {
                string detail=ex is OperationCanceledException ? "回答超时，请稍后再试。" : ex.Message;
                failed=true;
                Notify("本次对话已停止。"+detail,true);
                AddLine("提示",detail);
            }
        } finally {
            wake=false;
            session.Dispose();
            session=null;
            Refresh();
            if(failed) DisplaySignal(Signal.Error);
        }
        if (draft!=null && !token.IsCancellationRequested) {
            Mode(true);
            if (draft.Length>0) input.AppendText((input.Text.Length>0 ? "\n" : "")+draft);
            Notify("已转到 Codex 草稿。请核对任务及工作目录，再点击发送。");
            Expand();
        }
    }
}
