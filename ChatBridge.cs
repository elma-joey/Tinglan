using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// One active Jarvis turn at a time. The project task tab still uses codex exec.
sealed class ChatBridge {
    Process worker;
    readonly JavaScriptSerializer json=new JavaScriptSerializer { MaxJsonLength=16000000 };

    internal static string Node() {
        foreach(string dir in Environment.GetEnvironmentVariable("PATH").Split(';')) {
            if(!Path.IsPathRooted(dir)) continue;
            string file=Path.Combine(dir,"node.exe");
            if(File.Exists(file)) return file;
        }
        return null;
    }
    public void Close() {
        var p=Interlocked.Exchange(ref worker,null);
        if(p==null) return;
        // EOF asks the bridge to stop its own app-server, including any pending turn.
        Task.Run(()=>{
            using(p) {
                try {
                    p.StandardInput.BaseStream.Close();
                    if(!p.WaitForExit(1500)) p.Kill();
                } catch(InvalidOperationException) {} catch(IOException) {}
            }
        });
    }
    class Response {
        public bool ready {get;set;}
        public string delta {get;set;}
        public string answer {get;set;}
        public string error {get;set;}
    }
    async Task<Response> Read(Process p,CancellationToken token) {
        var line=await p.StandardOutput.ReadLineAsync();
        token.ThrowIfCancellationRequested();
        if(line==null) throw new IOException("Codex 连接断开，请重试。");
        var response=json.Deserialize<Response>(line);
        if(response.error!=null) throw new IOException("Codex 连接异常。"+response.error);
        return response;
    }
    internal async Task<string> Ask(string text,string image,Action<string> partial,CancellationToken token,string previous=null) {
        string root=AppDomain.CurrentDomain.BaseDirectory;
        string script=Path.Combine(root,"LingyuServer.cjs");
        string node=Node();
#if SMOKE
        string cli=Path.Combine(root,"checks","TestCli.exe");
#else
        string cli=Codex.Find();
#endif
        if(cli==null) throw new IOException("未找到 Codex CLI，请安装并登录。");
        if(node==null || !File.Exists(script)) {
            if(image!=null) throw new IOException("看屏需要 Node.js 和听澜的通信组件，请检查安装。");
            return await Codex.Chat(text,token);
        }
        token.ThrowIfCancellationRequested();
        if(worker!=null && worker.HasExited) Close();
        bool start=worker==null;
        if(start) {
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Tinglan","Chat");
            Directory.CreateDirectory(dir);
            worker=Process.Start(new ProcessStartInfo(node,"\""+script+"\" \""+cli+"\""){
                WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)
            });
        }
        var p=worker;
        using(token.Register(Close)) {
            try {
                if(start && !(await Read(p,token)).ready) throw new IOException("Codex 初始化失败。");
                var data=Encoding.UTF8.GetBytes(json.Serialize(new {text,image,previous})+"\n");
                await p.StandardInput.BaseStream.WriteAsync(data,0,data.Length,token);
                await p.StandardInput.BaseStream.FlushAsync(token);
                for(;;) {
                    var result=await Read(p,token);
                    if(result.answer!=null) return result.answer;
                    if(result.delta!=null) partial(result.delta);
                }
            } catch {
                Close();
                token.ThrowIfCancellationRequested();
                throw;
            }
        }
    }
}
