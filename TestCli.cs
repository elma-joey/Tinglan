using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;
class TestCli {
    static readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=16000000};
    static void Send(object message) {Console.WriteLine(json.Serialize(message));}
    static int Server(string[] args) {
        if(Array.IndexOf(args,"features.shell_tool=false")<0 || Array.IndexOf(args,"features.apps=false")<0) return 4;
        string line;
        int threads=0;
        var counts=new Dictionary<string,int>();
        var controls=new HashSet<string>();
        while((line=Console.ReadLine())!=null) {
            var msg=json.Deserialize<Dictionary<string,object>>(line);
            if(!msg.ContainsKey("id")) continue;
            object id=msg["id"];
            var p=(Dictionary<string,object>)msg["params"];
            string method=(string)msg["method"];
            if(method=="account/read") Send(new {id,result=new {account=new {type="chatgpt"}}});
            else if(method=="model/list") {
                Send(new {id,result=new {data=new object[]{
                    new {model="gpt-6.3-astra",inputModalities=new[]{"image"},isDefault=true},
                    new {model="gpt-6.2-sol",inputModalities=new[]{"image"}},
                    new {model="gpt-6.1-terra",inputModalities=new[]{"image"},serviceTiers=new[]{new {id="priority"}}}
                }}});
            } else if(method=="thread/start") {
                if(!(bool)p["ephemeral"] || (string)p["sandbox"]!="read-only" ||
                   ((System.Collections.ArrayList)p["environments"]).Count!=0) return 5;
                string model=(string)p["model"],serviceTier=p.ContainsKey("serviceTier")?(string)p["serviceTier"]:"";
                if(model=="gpt-6.1-terra"?serviceTier!="priority":model!="gpt-6.2-sol" || serviceTier!="") return 9;
                string number=(++threads).ToString();
                counts[number]=0;
                if(((System.Collections.ArrayList)p["dynamicTools"]).Count==1) controls.Add(number);
                Send(new {id,result=new {thread=new {id=number},model,serviceTier}});
            } else if(method=="thread/unsubscribe") {
                counts.Remove((string)p["threadId"]);
                Send(new {id,result=new {}});
            } else if(method=="turn/start") {
                string threadId=(string)p["threadId"];
                var parts=(System.Collections.ArrayList)p["input"];
                var text=(string)((Dictionary<string,object>)parts[0])["text"];
                if(!counts.ContainsKey(threadId) || (string)p["effort"]!="low") return 6;
                counts[threadId]++;
                Send(new {id,result=new {turn=new {id="turn"}}});
                string reply=text=="用户：展开讲讲" && counts[threadId]==2 ? "接着聊火星" : "火星";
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
                if(controls.Contains(threadId)) {
                    if(parts.Count!=2) return 10;
                    for(int i=1;i<=2;i++) {
                        var step=new {action=i==1?"click":"type",text=i==1?"搜索":"张三"};
                        Send(new {id=900+i,method="item/tool/call",@params=new {threadId,turnId="turn",callId="step"+i,tool="desktop",arguments=new {steps=new[]{step}}}});
                        var received=json.Deserialize<Dictionary<string,object>>(Console.ReadLine());
                        var result=(Dictionary<string,object>)received["result"];
                        var items=(System.Collections.ArrayList)result["contentItems"];
                        if((int)received["id"]!=900+i || !(bool)result["success"] ||
                           (string)((Dictionary<string,object>)items[1])["imageUrl"]!="data:image/jpeg;base64,frame"+i) return 11;
                    }
                    reply="核对了两个新画面";
                }
                Send(new {method="item/agentMessage/delta",@params=new {threadId,turnId="turn",delta="流式片段"}});
                if(text.EndsWith("用户：等待取消")) { System.Threading.Thread.Sleep(5000); }
                Send(new {method="item/completed",@params=new {threadId,turnId="turn",item=new {type="agentMessage",text=reply}}});
                Send(new {method="turn/completed",@params=new {threadId,turn=new {id="turn",status="completed"}}});
            } else Send(new {id,result=new {}});
        }
        return 0;
    }
    static int Main(string[] args) {
        Console.InputEncoding=Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        if(args.Length>0 && args[0]=="app-server") return Server(args);
        bool chat=Array.IndexOf(args,"--ignore-user-config")>=0;
        if (!chat && String.Join(" ",args).Replace("--model gpt-6.3-astra ","")!="exec --sandbox read-only --ephemeral --skip-git-repo-check --color never -") return 2;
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
