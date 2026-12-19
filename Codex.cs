using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

static class Codex {
    internal static string Find() {
        string npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"npm\node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe");
        if (File.Exists(npm)) return npm;
        var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach(string path in new[]{@".local\bin\codex.exe",@".codex\packages\standalone\current\bin\codex.exe"}) {
            var local=Path.Combine(home,path);
            if(File.Exists(local)) return local;
        }
        foreach (string dir in Environment.GetEnvironmentVariable("PATH").Split(';')) {
            if (!Path.IsPathRooted(dir)) continue;
            string file = Path.Combine(dir, "codex.exe");
            if (File.Exists(file)) return file;
        }
        foreach(var app in Process.GetProcessesByName("ChatGPT")) using(app) {
            try {
                var folder=Path.GetDirectoryName(app.MainModule.FileName);
                var bundled=Path.Combine(folder,"resources","codex.exe");
                if(folder.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    @"WindowsApps\OpenAI."),StringComparison.OrdinalIgnoreCase) && File.Exists(bundled)) return bundled;
            } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
        }
        return null;
    }

    internal static Task<string> Chat(string message, CancellationToken token) {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Tinglan","Chat");
        Directory.CreateDirectory(dir);
        return Ask(dir,message,token,true);
    }

    internal static async Task<string> Ask(string folder, string message, CancellationToken token, bool chat=false,string model=null) {
#if SMOKE
        var exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "checks", "TestCli.exe");
#else
        var exe = Find();
#endif
        if (exe == null) throw new Exception("未找到 Codex CLI，请安装并登录后重试。");
        if (!Directory.Exists(folder)) throw new Exception("请选择存在的工作目录。");
        var utf8 = new UTF8Encoding(false);
        string flags = chat ? "--ignore-user-config --disable shell_tool --disable apps --disable plugins -c web_search=disabled -c model_reasoning_effort=low " : "";
        if(!chat && model=="gpt-6.3-astra") flags="--model gpt-6.3-astra ";
        var start = new ProcessStartInfo(exe,
            "exec "+flags+"--sandbox read-only --ephemeral --skip-git-repo-check --color never -") {
            WorkingDirectory = folder, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = utf8, StandardErrorEncoding = utf8
        };
        token.ThrowIfCancellationRequested();
        using (var p = Process.Start(start))
        using (token.Register(() => {
            try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) {}
        })) {
            Task<string> output = p.StandardOutput.ReadToEndAsync();
            Task<string> errors = p.StandardError.ReadToEndAsync();
            byte[] data = utf8.GetBytes(message + "\n");
            await p.StandardInput.BaseStream.WriteAsync(data, 0, data.Length, token);
            p.StandardInput.Close();
            await Task.Run(() => p.WaitForExit());
            token.ThrowIfCancellationRequested();
            string answer = (await output).Trim();
            string log = (await errors).Trim();
            if (p.ExitCode != 0 || answer.Length == 0) {
                string reason = "未收到结果，请检查 Codex 登录状态和网络。";
                foreach (string line in log.Split('\n'))
                    if (line.IndexOf("ERROR", StringComparison.OrdinalIgnoreCase) >= 0)
                        reason = line.Trim();
                throw new Exception(reason.Length > 400 ? reason.Substring(0,400) : reason);
            }
            return answer;
        }
    }
}
