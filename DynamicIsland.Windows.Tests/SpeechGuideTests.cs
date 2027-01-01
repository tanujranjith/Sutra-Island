using DynamicIsland.Windows.Models;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class SpeechGuideTests
{
    private static readonly SpeechTest Cpu = new("pc-en","phrase","CPU","base",850,0,4.1);

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3060", "CUDA")]
    [InlineData("AMD Radeon RX", "Vulkan")]
    [InlineData("Intel Arc", "Vulkan")]
    [InlineData("No adapter reported", "Start with the CPU")]
    public void SuggestsAnOptionWithoutClaimingMeasuredSpeed(string hardware, string option)
    {
        var advice = SpeechGuide.Advice(hardware);
        Assert.Contains(option, advice);
        Assert.DoesNotContain("was fastest", advice);
    }

    [Fact]
    public void RejectsMismatchedSamplesModelsAndMachines()
    {
        var gpu = Cpu with { Device = "CUDA", Milliseconds = 240 };
        var report = SpeechGuide.Compare([gpu with { Machine = "pc-fr" }, gpu with { Sample = "other" },
            gpu with { File = "small" }, Cpu], "pc-en", "base");
        Assert.DoesNotContain("CUDA", report);
        Assert.Contains("One device tested", report);
        Assert.DoesNotContain("was fastest", report);
    }

    [Fact]
    public void ComparesActualDeviceAndKeepsSpeedSeparateFromErrors()
    {
        var gpu = Cpu with { Device = SpeechGuide.Device("Cuda")!, Milliseconds = 200, Error = 0.1 };
        Assert.StartsWith("NVIDIA GPU (CUDA) was fastest", SpeechGuide.Compare([Cpu, gpu], "pc-en", "base"));
        Assert.StartsWith("Processor (CPU) was fastest", SpeechGuide.Compare([Cpu, gpu with { Milliseconds = 900 }], "pc-en", "base"));
        Assert.StartsWith("Tied", SpeechGuide.Compare([Cpu, gpu with { Milliseconds = 850 }], "pc-en", "base"));
        Assert.Null(SpeechGuide.Device("Not loaded"));
        Assert.Equal("CPU", SpeechGuide.Device("Cpu"));
    }
}
