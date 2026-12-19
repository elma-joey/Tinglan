using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

sealed class ScreenText {
    internal int version,lines;
    internal string text;
    readonly System.Collections.Generic.Dictionary<string,System.Windows.Point?> positions=
        new System.Collections.Generic.Dictionary<string,System.Windows.Point?>();
    internal System.Windows.Point? UniquePoint(string label,int width,int height) {
        System.Windows.Point? p;
        if(!positions.TryGetValue(label,out p) || !p.HasValue) return null;
        return new System.Windows.Point(p.Value.X*width,p.Value.Y*height);
    }
    internal static async Task<ScreenText> Read(LiveDesktop.Result frame) {
        var result=new ScreenText{version=frame.version};
        try {
            var engine=OcrEngine.TryCreateFromUserProfileLanguages();
            if(engine==null && OcrEngine.AvailableRecognizerLanguages.Count>0)
                engine=OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);
            if(engine==null) return result;
            using(var writer=new DataWriter()) {
                writer.WriteBytes(frame.pixels);
                using(var image=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),
                    BitmapPixelFormat.Bgra8,frame.width,frame.height,BitmapAlphaMode.Ignore)) {
                    var op=engine.RecognizeAsync(image);
                    for(int i=0;i<200 && op.Status==Windows.Foundation.AsyncStatus.Started;i++) await Task.Delay(10);
                    if(op.Status==Windows.Foundation.AsyncStatus.Started) {op.Cancel();return result;}
                    var scan=op.GetResults();
                    result.text=scan.Text;
                    result.lines=scan.Lines.Count;
                    foreach(var line in scan.Lines) {
                        var name=line.Text.Replace(" ","");
                        if(name.Length<2 || name.Length>12 || line.Words.Count==0) continue;
                        if(result.positions.ContainsKey(name)) {result.positions[name]=null; continue;}
                        var first=line.Words[0].BoundingRect;
                        var last=line.Words[line.Words.Count-1].BoundingRect;
                        result.positions[name]=new System.Windows.Point((first.Left+last.Right)/2/frame.width,
                            (first.Top+last.Bottom)/2/frame.height);
                    }
                }
            }
        } catch(Exception ex) {System.Diagnostics.Debug.WriteLine(ex.Message);}
        return result;
    }
}

partial class Assistant {
    async Task<string> ReadCurrent(CancellationToken token) {
        var owner=live;
        var state=await owner.Call(new {op="status"},token);
        var text=reading;
        if(text==null || text.version!=state.version) {
            var frame=await owner.Call(new {op="view"},token);
            text=await Task.Run(()=>ScreenText.Read(frame),token);
        }
        token.ThrowIfCancellationRequested();
        if(owner!=live) return "实时感知已关闭。";
        if(text.text==null) return "本机文字识别不可用，请检查 Windows 的 OCR 语言包。";
        if(String.IsNullOrWhiteSpace(text.text)) return "没有识别到文字。";
        return text.text.Length>1600 ? text.text.Substring(0,1600)+"…" : text.text;
    }
}
