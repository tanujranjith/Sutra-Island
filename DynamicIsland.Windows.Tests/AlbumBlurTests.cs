using DynamicIsland.Windows.Infrastructure;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class AlbumBlurTests
{
    private const int Size = AlbumBlur.Size;

    [Theory]
    [InlineData(255, 255, 255)]
    [InlineData(255, 255, 0)]
    [InlineData(255, 0, 0)]
    [InlineData(0, 255, 0)]
    [InlineData(0, 0, 255)]
    [InlineData(0, 0, 0)]
    public void FlatSleevesStayUniformWithReadableWhiteText(int red, int green, int blue)
    {
        byte[] pixel = [(byte)blue, (byte)green, (byte)red, 255];
        var data = Enumerable.Repeat(pixel, Size * Size).SelectMany(p => p).ToArray();
        AlbumBlur.Apply(data);
        static double Linear(byte channel) => Math.Pow((channel / 255d + .055) / 1.055, 2.4);
        var luminance = .2126 * Linear(data[2]) + .7152 * Linear(data[1]) + .0722 * Linear(data[0]);
        Assert.True(1.05 / (luminance + .05) >= 5);
        for (int i = 4; i < data.Length; i++) Assert.Equal(data[i % 4], data[i]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BlendsEdgesWithoutLosingColorPlacement(bool horizontal)
    {
        var data = new byte[Size * Size * 4];
        for (int i = 0; i < Size * Size; i++)
        {
            int pos = horizontal ? i % Size : i / Size;
            data[4 * i + (pos < Size / 2 ? 2 : 0)] = 255;
            data[4 * i + 3] = 255;
        }
        AlbumBlur.Apply(data);
        Assert.True(data[2] > data[0]);
        Assert.True(data[^4] > data[^2]);
        int mid = (Size * Size / 2 + Size / 2) * 4;
        Assert.True(data[mid] > 0 && data[mid + 2] > 0);
    }

    [Fact]
    public void TransparentCoverFallsBackToBlack()
    {
        var data = new byte[Size * Size * 4];
        AlbumBlur.Apply(data);
        Assert.All(data.Chunk(4), pixel => Assert.Equal(new byte[] { 0, 0, 0, 255 }, pixel));
    }
}
