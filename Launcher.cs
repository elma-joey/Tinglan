using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;

[assembly: AssemblyTitle("听澜 Tinglan")]
[assembly: AssemblyProduct("Tinglan")]
[assembly: AssemblyVersion("0.6.0.0")]

static class Launcher {
    static bool Matches(string file,string expected) {
        if (!File.Exists(file)) return false;
        using (var sha=SHA256.Create())
        using (var input=File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")==expected;
    }

    [STAThread]
    static int Main() {
        try {
            var assembly=Assembly.GetExecutingAssembly();
            var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Tinglan","releases",assembly.ManifestModule.ModuleVersionId.ToString("N"));
            Directory.CreateDirectory(root);
            using (var index=new StreamReader(assembly.GetManifestResourceStream("files")))
            using (var zip=new ZipArchive(assembly.GetManifestResourceStream("payload"))) {
                string row;
                while ((row=index.ReadLine())!=null) {
                    var hash=row.Substring(0,64);
                    var name=row.Substring(65);
                    var file=Path.GetFullPath(Path.Combine(root,name));
                    if (!file.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(name);
                    if (Matches(file,hash)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try {
                        using(var source=zip.GetEntry(name).Open())
                        using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
                            source.CopyTo(output);
                        if (!Matches(temp,hash)) throw new InvalidDataException("文件校验失败 "+name);
                        if (File.Exists(file)) File.Replace(temp,file,null);
                        else File.Move(temp,file);
                    } finally { if (File.Exists(temp)) File.Delete(temp); }
                }
            }
            Process.Start(new ProcessStartInfo(Path.Combine(root,"Tinglan.exe")) {
                WorkingDirectory=root, UseShellExecute=false
            });
            return 0;
        } catch (Exception e) {
            MessageBox.Show("无法启动听澜。请确认磁盘空间充足，或从 GitHub Releases 重新下载。\n\n"+e.Message,
                "听澜 Tinglan",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}
