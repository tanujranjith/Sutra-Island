using DynamicIsland.Windows.Models;
using System.Diagnostics;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;

namespace DynamicIsland.Windows.Services.Flow;

internal static class SpeechCalibration
{
    internal const string Sentence = "Please move the meeting to Friday morning and send the updated report to the team.";
    static float[] Sample()
    {
        using var speaker=new SpeechSynthesizer();
        var voice=speaker.GetInstalledVoices().FirstOrDefault(v=>v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName=="en");
        if (voice==null) throw new FlowException("Install an English Windows speech voice to run calibration.");
        speaker.SelectVoice(voice.VoiceInfo.Name);
        using var stream=new MemoryStream();
        speaker.SetOutputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
        speaker.Speak(Sentence);
        speaker.SetOutputToNull();
        byte[] pcm=stream.ToArray();
        if (pcm.Length<32000) throw new FlowException("Windows could not synthesize the test phrase.");
        return Enumerable.Range(0,pcm.Length/2).Select(i=>BitConverter.ToInt16(pcm,i*2)/32768f).ToArray();
    }

    internal static async Task<(string Report,string Best,List<SpeechTest> Tests)> RunAsync(WhisperEngine engine,CancellationToken token, float[]? recording = null)
    {
        var samples=recording ?? Sample();
        var sampleId = recording != null ? "temporary" : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan())));
        var tests = new List<SpeechTest>();
        var results=new List<(string Variant,double Error,long Time)>();
        var lines=new List<string>();
        var variants = new[]{ "tiny","base","small","medium","large-v3-turbo","large-v3" }
            .SelectMany(model=>new[]{ model, model+(model is "tiny" or "base" or "small" ? "-q5_1" : "-q5_0") });
        foreach (var variant in variants)
        {
            token.ThrowIfCancellationRequested();
            var file=SpeechDevice.FileFor(variant,engine.Multilingual);
            var path=engine.PathFor(file);
            if (!engine.Installed(path)) continue;
            using var process=Process.GetCurrentProcess();
            var cpu=process.TotalProcessorTime;
            var watch=Stopwatch.StartNew();
            var heard=await engine.TranscribeAsync(samples,[],token,benchmark:path);
            var load=engine.LastLoadMs;
            var first=watch.ElapsedMilliseconds;
            // Include a warmed measurement so first-run shader compilation cannot dominate calibration.
            var warm=await engine.TranscribeAsync(samples,[],token,benchmark:path);
            watch.Stop();
            process.Refresh();
            double utilization=(process.TotalProcessorTime-cpu).TotalMilliseconds/Math.Max(1,watch.ElapsedMilliseconds)/Environment.ProcessorCount;
            var error=(SpeechSignal.ErrorRate(Sentence,heard)+SpeechSignal.ErrorRate(Sentence,warm))/2;
            long elapsed=watch.ElapsedMilliseconds-first;
            lines.Add($"{SpeechDevice.Label(file)}   ·   {elapsed} ms warm   ·   {load} ms load   ·   {error:P0} word error   ·   {utilization:P0} app CPU   ·   {process.WorkingSet64/1048576} MB app RAM");
            var device = SpeechGuide.Device(SpeechDevice.Backend);
            if (device != null)
                tests.Add(new SpeechTest("", sampleId, device, file, elapsed, error, samples.Length / 16000d));
            results.Add((variant,error,elapsed));
        }
        if(results.Count==0) throw new FlowException("Download a model first.");
        var best=results.OrderBy(r=>r.Error+Math.Max(0,r.Time-1500)/10000d).ThenBy(r=>r.Time).First();
        lines.Add($"Best measured fit · {best.Variant}   /   {samples.Length/16000d:F1} s {(recording == null ? "synthetic sample" : "voice sample")}");
        return (string.Join("\n",lines),best.Variant,tests);
    }
}
