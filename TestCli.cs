using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;
class TestCli {
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    static void Send(object message) {Console.WriteLine(json.Serialize(message));}
    static int Server(string[] args) {
        if(Array.IndexOf(args,"features.shell_tool=false")<0 || Array.IndexOf(args,"features.apps=false")<0) return 4;
        string line;
        int threads=0;
        while((line=Console.ReadLine())!=null) {
            var msg=json.Deserialize<Dictionary<string,object>>(line);
            if(!msg.ContainsKey("id")) continue;
            object id=msg["id"];
            var p=(Dictionary<string,object>)msg["params"];
            string method=(string)msg["method"];
            if(method=="thread/start") {
                if(!(bool)p["ephemeral"] || (string)p["sandbox"]!="read-only" ||
                   ((System.Collections.ArrayList)p["environments"]).Count!=0) return 5;
                Send(new {id,result=new {thread=new {id=(++threads).ToString()}}});
            } else if(method=="turn/start") {
                string threadId=(string)p["threadId"];
                var parts=(System.Collections.ArrayList)p["input"];
                var text=(string)((Dictionary<string,object>)parts[0])["text"];
                if(threadId!=threads.ToString()) return 6;
                Send(new {id,result=new {turn=new {id="turn"}}});
                string reply=text.Contains("贾维斯：火星") ? "接着聊火星" : "火星";
                if(parts.Count==3) {
                    var first=(Dictionary<string,object>)parts[1];
                    var last=(Dictionary<string,object>)parts[2];
                    if(!((string)first["url"]).EndsWith("/9j/Yg==") || !((string)last["url"]).EndsWith("/9j/YQ==")) return 8;
                    reply="先旧后新";
                }
                if(parts.Count==2) {
                    var image=(Dictionary<string,object>)parts[1];
                    if((string)image["type"]!="image" || !((string)image["url"]).StartsWith("data:image/jpeg;base64,/9j/")) return 7;
                    reply="看到了测试图片";
                }
                if(text.EndsWith("用户：检查进程")) reply="当前会话 "+threadId;
                Send(new {method="item/agentMessage/delta",@params=new {threadId,delta="流式片段"}});
                if(text.EndsWith("用户：等待取消")) { System.Threading.Thread.Sleep(5000); }
                Send(new {method="item/completed",@params=new {threadId,item=new {type="agentMessage",text=reply}}});
                Send(new {method="turn/completed",@params=new {threadId,turn=new {status="completed"}}});
            } else Send(new {id,result=new {}});
        }
        return 0;
    }
    static int Main(string[] args) {
        Console.InputEncoding=Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        if(args.Length>0 && args[0]=="app-server") return Server(args);
        bool chat=Array.IndexOf(args,"--ignore-user-config")>=0;
        if (!chat && String.Join(" ",args)!="exec --sandbox read-only --ephemeral --skip-git-repo-check --color never -") return 2;
        string message=Console.In.ReadToEnd().Trim();
        if (chat) {
            if (Array.IndexOf(args,"shell_tool")<0 || Array.IndexOf(args,"read-only")<0) return 3;
            Console.WriteLine(message.Contains("贾维斯：火星") ? "接着聊火星" : "火星");
            return 0;
        }
        if (message=="wait") System.Threading.Thread.Sleep(6000);
        Console.WriteLine(message);
        return 0;
    }
}
