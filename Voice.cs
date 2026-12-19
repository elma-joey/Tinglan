using System;
using System.IO;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using SherpaOnnx;

static class Voice {
    static readonly Lazy<OfflineRecognizer> model = new Lazy<OfflineRecognizer>(() => {
        var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "voice");
        var config = new OfflineRecognizerConfig();
        config.ModelConfig.SenseVoice.Model = Path.Combine(root, "model.int8.onnx");
        config.ModelConfig.SenseVoice.Language = "auto";
        config.ModelConfig.SenseVoice.UseInverseTextNormalization = 1;
        config.ModelConfig.Tokens = Path.Combine(root, "tokens.txt");
        config.ModelConfig.NumThreads = 4;
        return new OfflineRecognizer(config);
    });
    internal static void WarmUp() {
        Decode(new short[6400]);
    }
    internal static string Decode(short[] raw) {
        // Give the model context for quiet initial syllables without waiting for more input.
        const int before=4000, after=3200;
        var samples=new float[raw.Length+before+after];
        for(int i=0;i<raw.Length;i++) samples[i+before]=raw[i]/32768f;
        return Decode(samples,16000);
    }
    internal static string Recognize(RecognizedAudio audio) {
        var format = audio.Format;
        if (format.ChannelCount!=1 || format.BitsPerSample!=16 || format.EncodingFormat!=EncodingFormat.Pcm)
            throw new NotSupportedException("需要单声道 PCM 语音。");
        using (var buffer = new MemoryStream()) {
            audio.WriteToAudioStream(buffer);
            var raw = buffer.ToArray();
            // SAPI trims silence tightly. Leave the acoustic model some context at both edges.
            int margin = format.SamplesPerSecond/5;
            float[] samples = new float[raw.Length/2+2*margin];
            for (int i=0; i<raw.Length/2; i++)
                samples[i+margin]=BitConverter.ToInt16(raw,2*i)/32768f;
            return Decode(samples,format.SamplesPerSecond);
        }
    }
    static string Decode(float[] samples,int sampleRate) {
            var recognizer = model.Value;
            lock (recognizer) {
                using(var stream = recognizer.CreateStream()) {
                    stream.AcceptWaveform(sampleRate, samples);
                    recognizer.Decode(stream);
                    return stream.Result.Text.Trim();
                }
            }
    }
}
