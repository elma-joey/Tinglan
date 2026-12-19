using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Speech.Recognition;

static class Desktop {
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    static void Tap(byte key, byte modifier = 0) {
        if (modifier != 0) keybd_event(modifier, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 2, UIntPtr.Zero);
        if (modifier != 0) keybd_event(modifier, 0, 2, UIntPtr.Zero);
    }
    static void Launch(string program) {
        Process.Start(Path.Combine(Environment.SystemDirectory, program));
    }

    // Only fixed commands can produce an OS action. Input never becomes a shell command.
    internal const string Ask = "呼叫代码助手";
    internal static readonly Dictionary<string, Action> Actions = new Dictionary<string, Action> {
        {"打开记事本", () => Launch("notepad.exe")},
        {"打开计算器", () => Launch("calc.exe")},
        {"打开画图", () => Launch("mspaint.exe")},
        {"打开资源管理器", () => Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))},
        {"切换窗口", () => Tap(0x09, 0x12)},
        {"显示桌面", () => Tap(0x44, 0x5b)},
        {"调大音量", () => Tap(0xaf)},
        {"调小音量", () => Tap(0xae)},
        {"切换静音", () => Tap(0xad)}
    };
    internal static string Normalize(string text) {
        return text.Replace(" ", "").Trim().TrimEnd('。','！','!','.', '？','?');
    }
    internal static SpeechRecognitionEngine Engine(bool dictation) {
        var culture = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
        var e = new SpeechRecognitionEngine(culture);
        try {
            if (dictation) e.LoadGrammar(new DictationGrammar());
            else {
                var words = new Choices();
                foreach (string key in Actions.Keys) words.Add(key);
                words.Add(Ask);
                var builder = new GrammarBuilder { Culture = culture };
                builder.Append(words);
                e.LoadGrammar(new Grammar(builder));
            }
            e.InitialSilenceTimeout = TimeSpan.FromSeconds(7);
            e.EndSilenceTimeout = TimeSpan.FromMilliseconds(dictation ? 1100 : 400);
            e.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(dictation ? 1500 : 650);
            return e;
        } catch { e.Dispose(); throw; }
    }
}
