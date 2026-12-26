using System.Numerics;

namespace DynamicIsland.Windows.Infrastructure;

/// <summary>Builds a small, opaque backdrop from premultiplied BGRA cover samples.</summary>
internal static class AlbumBlur
{
    public const int Size = 32;
    private const int Radius = 8;
    private static readonly float[] Kernel = BuildKernel();

    private static float[] BuildKernel()
    {
        const float sigma = 3.6f;
        var weights = Enumerable.Range(-Radius, Radius * 2 + 1)
            .Select(i => MathF.Exp(-i * i / (2 * sigma * sigma))).ToArray();
        var sum = weights.Sum();
        return weights.Select(w => w / sum).ToArray();
    }

    public static void Apply(Span<byte> pixels)
    {
        if (pixels.Length != Size * Size * 4) throw new ArgumentException("Invalid cover size.", nameof(pixels));
        Span<Vector3> colors = stackalloc Vector3[Size * Size];
        Span<Vector3> scratch = stackalloc Vector3[Size * Size];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = new Vector3(pixels[i*4+2], pixels[i*4+1], pixels[i*4]) / 255f;

        // Transpose after each pass so the second pass blurs the other axis.
        BlurRows(colors, scratch);
        BlurRows(scratch, colors);

        // Use one exposure for the whole image. Bound relative luminance so
        // even white sleeves and saturated greens leave room for light text.
        var weights = new Vector3(.2126f, .7152f, .0722f);
        float peak = 0;
        for (int i = 0; i < colors.Length; i++)
        {
            var gray = new Vector3(Vector3.Dot(colors[i], weights));
            var rgb = Vector3.Clamp(Vector3.Lerp(gray, colors[i], 1.35f), Vector3.Zero, Vector3.One);
            colors[i] = rgb;
            peak = MathF.Max(peak, Vector3.Dot(rgb * rgb, weights));
        }
        var scale = 255f * MathF.Min(.85f, MathF.Sqrt(.105f / MathF.Max(peak, .001f)));
        for (int i = 0; i < colors.Length; i++)
        {
            var rgb = colors[i] * scale;
            pixels[i*4] = (byte)rgb.Z;
            pixels[i*4+1] = (byte)rgb.Y;
            pixels[i*4+2] = (byte)rgb.X;
            pixels[i*4+3] = 255;
        }
    }

    private static void BlurRows(ReadOnlySpan<Vector3> source, Span<Vector3> target)
    {
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            var sum = Vector3.Zero;
            for (int k = -Radius; k <= Radius; k++)
                sum += source[y * Size + Math.Clamp(x + k, 0, Size - 1)] * Kernel[k + Radius];
            target[x * Size + y] = sum;
        }
    }
}
