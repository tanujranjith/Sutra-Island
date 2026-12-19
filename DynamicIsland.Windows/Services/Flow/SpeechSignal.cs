using System.Text.RegularExpressions;

namespace DynamicIsland.Windows.Services.Flow;

internal static class SpeechSignal
{
    const int Rate = 16000;
    const int Frame = 320;
    static float Rms(ReadOnlySpan<float> frame)
    {
        double sum = 0;
        foreach (var v in frame) sum += v * v;
        return (float)Math.Sqrt(sum / Math.Max(1, frame.Length));
    }

    // Suppress steady background between words with smooth gain ramps. Never cut a frame.
    internal static string Prepare(float[] samples, bool enhance)
    {
        if (samples.Length < Frame) return "Too short";
        var levels = new float[(samples.Length + Frame - 1) / Frame];
        for (int i=0; i<levels.Length; i++)
            levels[i] = Rms(samples.AsSpan(i*Frame, Math.Min(Frame,samples.Length-i*Frame)));
        var sorted = levels.Order().ToArray();
        float floor = Math.Min(.018f,sorted[sorted.Length/10]);
        float voice = sorted[sorted.Length*9/10];
        float peak = samples.Max(v => Math.Abs(v));
        var status = samples.Count(v=>Math.Abs(v)>.995f) > samples.Length/1000 ? "Clipping · lower microphone gain"
            : voice < .018 ? "Quiet · move closer" : floor > .012 ? "Background noise" : "Clear signal";
        if (!enhance || peak < .015f || voice < .002f) return status;
        float gain = Math.Clamp(Math.Min(.085f/voice,.96f/peak),.95f,3f);
        float current = gain;
        for (int i=0; i<levels.Length; i++)
        {
            float wanted = gain;
            if (voice > floor * 3 && levels[i] < floor*1.45f &&
                levels[Math.Max(0,i-1)] < floor*2 && levels[Math.Min(levels.Length-1,i+1)] < floor*2)
                wanted *= .48f;
            for (int j=i*Frame; j<Math.Min(samples.Length,(i+1)*Frame); j++)
            {
                current += (wanted-current) * (wanted>current ? .03f : .006f);
                samples[j] *= current;
            }
        }
        return status;
    }

    // Commit only after 400 ms of quiet, keeping a margin on both sides.
    internal static int Boundary(float[] audio)
    {
        int quiet=0;
        for (int i=12*Rate; i+Frame<=Math.Min(audio.Length,24*Rate); i+=Frame)
        {
            quiet = Rms(audio.AsSpan(i,Frame)) < .009f ? quiet+1 : 0;
            if (quiet>=20) return i-9*Frame;
        }
        return 0;
    }

    internal static bool Loop(string text) =>
        Regex.IsMatch(text,@"(?:^|\s)([\p{L}\p{N}']+(?:\s+[\p{L}\p{N}']+){1,6})[,.!? ]+(?:\1[,.!? ]+){2}\1(?:[,.!? ]|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));

    internal static string Join(string previous, string next)
    {
        var left=previous.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var right=next.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        for (int n=Math.Min(12,Math.Min(left.Length,right.Length)); n>=4; n--)
            if (left[^n..].SequenceEqual(right[..n],StringComparer.OrdinalIgnoreCase))
                return (previous+" "+string.Join(" ",right[n..])).Trim();
        return (previous+" "+next).Trim();
    }

    internal static double ErrorRate(string reference,string actual)
    {
        static string[] Words(string s) => Regex.Matches(s.ToLowerInvariant(),@"[\p{L}\p{N}]+").Select(m=>m.Value).ToArray();
        var a=Words(reference);
        var b=Words(actual);
        int[] row=Enumerable.Range(0,b.Length+1).ToArray();
        for(int i=1;i<=a.Length;i++)
        {
            int prev=row[0]++;
            for(int j=1;j<=b.Length;j++)
            {
                int old=row[j];
                row[j]=Math.Min(1+Math.Min(row[j-1],old),prev+(a[i-1]==b[j-1]?0:1));
                prev=old;
            }
        }
        return (double)row[^1]/Math.Max(1,a.Length);
    }
}
