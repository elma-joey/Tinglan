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

    Task<Response> startup;
    bool reset;
    internal string CodeModel {get;private set;}
    internal Action<string,string> Status;
    internal void ResetContext() {reset=true;}
    public void Close() {
        var p=Interlocked.Exchange(ref worker,null);
        startup=null;
        CodeModel=null;
        if(p==null) return;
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
        public string model {get;set;}
        public string tier {get;set;}
        public string code {get;set;}
        public string delta {get;set;}
        public string answer {get;set;}
        public string error {get;set;}
        public string step {get;set;}
        public string label {get;set;}
        public int serial {get;set;}
    }
    async Task<Response> Read(Process p,CancellationToken token) {
        var line=await p.StandardOutput.ReadLineAsync();
        token.ThrowIfCancellationRequested();
        if(line==null) throw new IOException("Codex 连接断开，请重试。");
        var response=json.Deserialize<Response>(line);
        if(response.error!=null) throw new IOException(response.error);
        return response;
    }
    void Report(string title,string detail) {
        if(Status!=null) Status(title,detail);
    }
    void Connected(Response result,long ms) {
        string model=result.model.Replace("gpt-","GPT-").Replace("-terra"," Terra").Replace("-astra"," Astra").Replace("-sol"," Sol");
        Report("ChatGPT  ·  "+model+(result.tier=="priority"?"  ·  Priority":"")+(ms>0?"  ·  "+ms+" ms":""),
            "已连接本机 Codex。"+(ms>0?"时间为本轮请求到首段回复或首步指令。":"已就绪。")+"点击重新检测账号和模型。");
    }
    async Task<Response> Initialize(Process p) {
        try {
            var info=await Read(p,CancellationToken.None);
            if(!info.ready || String.IsNullOrEmpty(info.model)) throw new IOException("Codex 初始化失败。");
            if(p!=worker) throw new OperationCanceledException();
            CodeModel=info.code=="gpt-6.3-astra"?info.code:null;
            Connected(info,0);
            return info;
        } catch(Exception ex) {
            if(worker==p) {Close(); Report("ChatGPT 未连接  ·  点击重试",ex.Message);}
            throw;
        }
    }
    Task<Response> Connect() {
        if(worker!=null && !worker.HasExited && startup!=null) return startup;
        Close();
        string root=AppDomain.CurrentDomain.BaseDirectory;
        string script=Path.Combine(root,"LingyuServer.cjs");
        string node=Node();
#if SMOKE
        string cli=Path.Combine(root,"checks","TestCli.exe");
#else
        string cli=Codex.Find();
#endif
        if(cli==null) throw new IOException("未找到 Codex CLI，请安装后运行 codex login。");
        if(node==null || !File.Exists(script)) throw new IOException("需要 Node.js 和听澜通信组件。");
        Report("正在连接 ChatGPT…","检测账号、可用模型和加速档位，不发送语音或画面。");
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Tinglan","Chat");
        Directory.CreateDirectory(dir);
        worker=Process.Start(new ProcessStartInfo(node,"\""+script+"\" \""+cli+"\""){
            WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)
        });
        startup=Initialize(worker);
        return startup;
    }
    internal async Task Warm() {
        try { await Connect(); }
        catch(Exception ex) {if(worker==null) Report("ChatGPT 未连接  ·  点击重试",ex.Message);}
    }
    static async Task Write(Process p,byte[] data,CancellationToken token) {
        await p.StandardInput.BaseStream.WriteAsync(data,0,data.Length,token);
        await p.StandardInput.BaseStream.FlushAsync(token);
    }
    internal async Task<string> Ask(string text,string image,Action<string> partial,CancellationToken token,
        string previous=null,string current=null,bool document=false,Func<string,string,int,Task<string>> execute=null) {
        if(image==null && Node()==null && execute==null) return await Codex.Chat(text,token);
        if(execute!=null && image==null) throw new InvalidOperationException("缺少画面，不能开始操作。");
        token.ThrowIfCancellationRequested();
        var watch=Stopwatch.StartNew();
        var ready=Connect();
        var p=worker;
        long first=0;
        using(token.Register(Close)) {
            try {
                await ready;
                token.ThrowIfCancellationRequested();
                var payload=new {text,image,previous,current,document,reset,control=execute!=null};
                if(image==null && !document) reset=false;
                var data=await Task.Run(()=>Encoding.UTF8.GetBytes(json.Serialize(payload)+"\n"),token);
                await Write(p,data,token);
                int serial=0;
                for(;;) {
                    var result=await Read(p,token);
                    if(first==0) {
                        first=Math.Max(1,watch.ElapsedMilliseconds);
                        if(!String.IsNullOrEmpty(result.model)) Connected(result,first);
                    }
                    if(result.answer!=null) {Connected(result,first);return result.answer;}
                    if(result.delta!=null) partial(result.delta);
                    if(result.step!=null) {
                        if(execute==null || result.serial!=++serial || serial>8)
                            throw new IOException("已停止异常的桌面请求。");
                        string next=await execute(result.step,result.label,serial);
                        token.ThrowIfCancellationRequested();
                        var response=new {serial,image=next,result="已完成本步输入，请核对新画面。"};
                        var bytes=await Task.Run(()=>Encoding.UTF8.GetBytes(json.Serialize(response)+"\n"),token);
                        await Write(p,bytes,token);
                    }
                }
            } catch {
                if(worker==p) Close();
                Report("ChatGPT 已断开  ·  点击重连","下一次提问将重新连接。");
                token.ThrowIfCancellationRequested();
                throw;
            }
        }
    }
}
