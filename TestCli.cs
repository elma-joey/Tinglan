using System;
class TestCli {
    static int Main(string[] args) {
        Console.InputEncoding=Console.OutputEncoding=new System.Text.UTF8Encoding(false);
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
