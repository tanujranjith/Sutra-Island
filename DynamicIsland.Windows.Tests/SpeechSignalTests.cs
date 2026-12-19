using DynamicIsland.Windows.Services.Flow;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class SpeechSignalTests
{
    [Fact]
    public void CatalogCoversAllCombinations()
    {
        foreach(var model in new[]{"tiny","base","small","medium","large-v3","large-v3-turbo"})
        foreach(var lang in new[]{"",".en"})
        foreach(bool compact in new[]{true,false})
        {
            if (lang!="" && model.StartsWith("large")) continue;
            var q=compact ? model.StartsWith("large") || model=="medium" ? "-q5_0":"-q5_1" : "";
            var file=$"ggml-{model}{lang}{q}.bin";
            Assert.InRange(WhisperModelIntegrity.Size(file),30_000_000L,3_200_000_000L);
            Assert.Equal(32, Convert.FromHexString(WhisperModelIntegrity.ExpectedSha256(file)!).Length);
        }
    }
    [Fact]
    public void SplitOnlyInQuietGap()
    {
        var audio=Enumerable.Repeat(.1f,16000*20).ToArray();
        Assert.Equal(0,SpeechSignal.Boundary(audio));
        Array.Clear(audio,16000*14,8000);
        Assert.InRange(SpeechSignal.Boundary(audio),16000*14+3000,16000*14+3400);
    }
    [Fact]
    public void QuietSpeechGainsWithoutCuttingEdges()
    {
        float[] voice=Enumerable.Repeat(.022f,32000).ToArray();
        SpeechSignal.Prepare(voice,false);
        Assert.Equal(.022f,voice[0]);
        SpeechSignal.Prepare(voice,true);
        Assert.True(voice[0]>.022f && voice[^1]>.022f);
        Assert.Equal(32000,voice.Length);
    }
    [Fact]
    public void ClippingAndSilence()
    {
        var silent=new float[16000];
        SpeechSignal.Prepare(silent,true);
        Assert.All(silent,x=>Assert.Equal(0f,x));
        Array.Fill(silent,1f);
        Assert.Contains("Clipping",SpeechSignal.Prepare(silent,true));
    }
    [Theory]
    [InlineData("Please send it", "Please, send it!", 0)]
    [InlineData("turn left","turn right",.5)]
    [InlineData("turn left","",1)]
    [InlineData("turn left","please turn left",.5)]
    public void WordErrors(string expected,string actual,double error) =>
        Assert.Equal(error,SpeechSignal.ErrorRate(expected,actual));
    [Fact]
    public void KeepShortRepetitionAndRemoveLongSeam()
    {
        Assert.Equal("very very good",SpeechSignal.Join("very","very good"));
        Assert.Equal("please send me the report today",SpeechSignal.Join("please send me the report","send me the report today"));
        Assert.False(SpeechSignal.Loop("one two one two"));
        Assert.True(SpeechSignal.Loop("one two one two one two one two"));
    }
}
