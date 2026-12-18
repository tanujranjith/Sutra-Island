using System.Diagnostics;
using DynamicIsland.Windows.Services.Flow;
using Whisper.net;

// Pass a synthetic 16 kHz mono PCM WAV followed by paths to installed models.
// Only emit timing and match data. No speech or model downloads.
if(args.Length<2) throw new ArgumentException("Expected WAV and at least one Whisper model");
foreach(var path in args.Skip(1))
{
    var name=Path.GetFileName(path);
    if(!WhisperModelIntegrity.CheckFile(path,name)) throw new InvalidDataException(name);
    var timer=Stopwatch.StartNew();
    using var model=WhisperFactory.FromPath(path);
    Console.WriteLine($"{name} {new FileInfo(path).Length} bytes, load {timer.ElapsedMilliseconds} ms");
    for(var i=0;i<3;i++)
    {
        timer.Restart();
        await using var processor=model.CreateBuilder().WithLanguage("en").WithNoContext().WithSingleSegment()
            .WithThreads(Math.Clamp(Environment.ProcessorCount-1,1,8)).Build();
        using var input=File.OpenRead(args[0]);
        string transcript="";
        await foreach(var segment in processor.ProcessAsync(input)) transcript+=segment.Text;
        var match=transcript.Trim().TrimEnd('.').Equals("Please send the report on Tuesday",StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"Pass {i+1}: {timer.ElapsedMilliseconds} ms, match {match}, process {Environment.WorkingSet/1048576} MiB");
    }
}
