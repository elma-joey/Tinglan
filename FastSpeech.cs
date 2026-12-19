using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

// 16 kHz, 20 ms frames. Early ASR is provisional: no desktop action or cloud
// request is allowed until a complete utterance has been selected.
static class FastSpeech {
    const int Frame=320, Lead=12*Frame, MaxFrames=1500;
    static bool ShortIntent(string text) {
        string rest;
        bool named=Dialogue.SplitWake(text,out rest);
        if(named && rest.Length==0) return false; // leave time for "贾维斯，打开…"
        return Dialogue.Command(rest)!=null || Dialogue.Reply(rest)!=null || LiveCommand.Parse(rest)!=null ||
            rest=="休息吧" || rest=="停止监听" || rest=="结束对话";
    }

    internal static string Listen(bool waiting,Stream pcm,Action<int> meter,CancellationToken token,Action onset=null) {
        var frame=new short[Frame];
        var audio=new short[Lead+MaxFrames*Frame];
        int start=0, count=0, loud=0, voiced=0, quiet=0, elapsed=0, attempts=0;
        bool started=false;
        Task<string> pending=null;
        double floor=90;
        var raw=pcm==null?null:new byte[Frame*2];
        using(var mic=pcm==null?new Microphone(token):null) {
            for(;;) {
                token.ThrowIfCancellationRequested();
                if(mic!=null) mic.Read(frame,token);
                else {
                    int n=pcm.Read(raw,0,raw.Length);
                    if(n==0 && !started) return "";
                    Buffer.BlockCopy(raw,0,frame,0,n);
                    if(n<raw.Length) Array.Clear(frame,n/2,Frame-n/2);
                }
                elapsed++;
                double power=0;
                for(int i=0;i<Frame;i++) power+=(double)frame[i]*frame[i];
                double rms=Math.Sqrt(power/Frame);
                bool speech=rms>Math.Max(210,Math.Min(1000,2.8*floor));
                if(!waiting && elapsed%2==0) meter((int)Math.Min(100,rms/40));
                if(!started) {
                    if(!waiting && elapsed>=600) return "";
                    if(!speech) floor=.94*floor+.06*rms;
                    Array.Copy(frame,0,audio,start,Frame);
                    start=(start+Frame)%Lead;
                    loud=speech ? loud+1 : 0;
                    if(loud<3) continue;
                    var prefix=new short[Lead];
                    Array.Copy(audio,start,prefix,0,Lead-start);
                    Array.Copy(audio,0,prefix,Lead-start,start);
                    Array.Copy(prefix,audio,Lead);
                    count=Lead;
                    started=true;
                    if(onset!=null) onset();
                    voiced=loud;
                    continue;
                }
                Array.Copy(frame,0,audio,count,Frame);
                count+=Frame;
                if (speech) {
                    voiced++;
                    quiet=0;
                    pending=null;
                } else quiet++;

                if (count>=audio.Length) return ""; // never execute truncated speech
                if (quiet==6 && voiced<5) {
                    started=false;
                    loud=voiced=quiet=start=0;
                    Array.Clear(audio,0,Lead);
                    continue;
                }
                if(quiet==(voiced<=35 ? 6 : 8) && attempts<3 && count<Frame*175) {
                    var clip=new short[count];
                    Array.Copy(audio,clip,count);
                    pending=Task.Run(()=>Voice.Decode(clip),token);
                    // Observe errors even if speech resumes or the user cancels.
                    // A selected task still propagates its error through GetResult().
                    pending.ContinueWith(t=>t.Exception.Handle(ex=>true),TaskContinuationOptions.OnlyOnFaulted);
                    attempts++;
                }
                if (quiet<(voiced<=35?10:13)) continue;
                if (quiet>=27) break;
                if (pending!=null && pending.Status==TaskStatus.RanToCompletion && ShortIntent(pending.Result)) break;
            }
        }
        token.ThrowIfCancellationRequested();
        if(pending!=null) return pending.GetAwaiter().GetResult();
        Array.Resize(ref audio,count);
        return Voice.Decode(audio);
    }
}
