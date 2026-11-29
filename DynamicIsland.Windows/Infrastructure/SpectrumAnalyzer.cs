namespace DynamicIsland.Windows.Infrastructure;

/// <summary>
/// Broadband loopback-audio spectrum analysis for the island visualizer.
/// </summary>
/// <remarks>
/// The visualizer needs frequency <em>bands</em>, not isolated probe tones. A single Goertzel
/// probe can miss most of the energy in a musical treble range, which is why the right-side
/// bars could collapse to their minimum height. This analyzer uses a Hann-windowed FFT and
/// integrates power across seven approximately logarithmic bands, then maps amplitudes with
/// conventional dBFS scaling.
/// </remarks>
public static class SpectrumAnalyzer
{
    public const int BandCount = 7;
    public const int WindowSize = 4096;
    private const int TransformSize = 4096;

    private const double FloorDecibels = -66;
    private const double RangeDecibels = 66;

    // Mean-square value of a Hann window. Dividing by this compensates for the energy removed
    // by windowing before estimating each band's RMS amplitude.
    private const double HannPowerGain = 0.375;

    // Analyze runs at the audio hop cadence. Build the identical coefficients once instead of
    // evaluating 4,096 cosine calls for every captured frame.
    private static readonly double[] HannWindow = CreateHannWindow();
    private static readonly ushort[] BitReversedBins = CreateBitReversedBins();
    private static readonly (double Cosine, double Sine)[] TwiddleWeights = CreateTwiddleWeights();

    private static readonly (double Low, double High)[] Bands =
    [
        (20, 120),
        (120, 300),
        (300, 700),
        (700, 1700),
        (1700, 4200),
        (4200, 9000),
        (9000, 19000),
    ];

    // Gentle perceptual weighting: music naturally carries less energy per hertz at high
    // frequencies. These gains keep treble visible without letting hiss dominate the display.
    private static readonly double[] BandGains = [0.75, 0.85, 0.95, 1.05, 1.2, 1.35, 1.55];

    public static double Analyze(ReadOnlySpan<float> samples, uint sampleRate, Span<double> levels)
    {
        if (samples.Length != WindowSize)
            throw new ArgumentException($"Spectrum analysis requires {WindowSize} samples.", nameof(samples));
        if (levels.Length < BandCount)
            throw new ArgumentException($"Spectrum analysis requires {BandCount} output levels.", nameof(levels));
        if (sampleRate == 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        Span<double> real = stackalloc double[TransformSize];
        Span<double> imaginary = stackalloc double[TransformSize];
        imaginary.Clear();

        var sumSquares = 0.0;
        for (var n = 0; n < WindowSize; n++)
        {
            sumSquares += samples[n] * samples[n];
            real[BitReversedBins[n]] = samples[n] * HannWindow[n];
        }

        ForwardTransform(real, imaginary);

        Span<double> bandPower = stackalloc double[BandCount];
        bandPower.Clear();
        var binWidth = sampleRate / (double)TransformSize;

        // DC carries no useful musical level information and can otherwise pin the bass bar.
        for (var k = 1; k <= TransformSize / 2; k++)
        {
            var band = BandIndex(k * binWidth);
            if (band < 0)
                continue;

            bandPower[band] += (real[k] * real[k]) + (imaginary[k] * imaginary[k]);
        }

        for (var band = 0; band < BandCount; band++)
        {
            // Parseval's theorem relates the one-sided FFT power to time-domain mean-square
            // through the factor of two below.
            var meanSquare = (2 * bandPower[band]) / (WindowSize * TransformSize * HannPowerGain);
            var amplitude = Math.Sqrt(Math.Max(0, meanSquare));
            levels[band] = MapAmplitudeToLevel(amplitude * BandGains[band]);
        }

        return Math.Sqrt(sumSquares / WindowSize);
    }

    public static double MapAmplitudeToLevel(double amplitude)
    {
        if (double.IsNaN(amplitude) || amplitude <= 0)
            return 0;

        var decibels = 20 * Math.Log10(amplitude);
        return Math.Clamp((decibels - FloorDecibels) / RangeDecibels, 0, 1);
    }

    // The test project links this source file, so it can verify every cached coefficient against
    // the original expression without exposing a mutable array to production callers.
    internal static ReadOnlySpan<double> HannCoefficients => HannWindow;

    private static double[] CreateHannWindow()
    {
        var coefficients = new double[WindowSize];
        for (var n = 0; n < coefficients.Length; n++)
            coefficients[n] = 0.5 - (0.5 * Math.Cos((2 * Math.PI * n) / (WindowSize - 1)));

        return coefficients;
    }

    private static int BandIndex(double frequency)
    {
        for (var band = 0; band < BandCount; band++)
        {
            if (frequency >= Bands[band].Low && frequency < Bands[band].High)
                return band;
        }

        return -1;
    }

    private static ushort[] CreateBitReversedBins()
    {
        var bins = new ushort[TransformSize];
        for (var i = 1; i < bins.Length; i++)
        {
            bins[i] = (ushort)((bins[i >> 1] >> 1) | ((i & 1) * (TransformSize / 2)));
        }
        return bins;
    }

    private static (double Cosine, double Sine)[] CreateTwiddleWeights()
    {
        var weights = new (double, double)[TransformSize - 1];
        for (var size = 2; size <= TransformSize; size <<= 1)
        {
            var angle = (-2 * Math.PI) / size;
            var sizeCosine = Math.Cos(angle);
            var sizeSine = Math.Sin(angle);
            var weightCosine = 1.0;
            var weightSine = 0.0;
            var halfSize = size / 2;
            // Reproduce the original rotation recurrence once per stage.
            for (var j = 0; j < halfSize; j++)
            {
                weights[halfSize - 1 + j] = (weightCosine, weightSine);
                var nextCosine = (weightCosine * sizeCosine) - (weightSine * sizeSine);
                weightSine = (weightCosine * sizeSine) + (weightSine * sizeCosine);
                weightCosine = nextCosine;
            }
        }
        return weights;
    }

    private static void ForwardTransform(Span<double> real, Span<double> imaginary)
    {
        for (var size = 2; size <= TransformSize; size <<= 1)
        {
            var halfSize = size / 2;
            var weights = TwiddleWeights.AsSpan(halfSize - 1, halfSize);
            for (var i = 0; i < TransformSize; i += size)
            {
                for (var j = 0; j < halfSize; j++)
                {
                    var even = i + j;
                    var odd = even + halfSize;
                    var evenReal = real[even];
                    var evenImaginary = imaginary[even];
                    var oddReal = real[odd];
                    var oddImaginary = imaginary[odd];
                    var (weightCosine, weightSine) = weights[j];

                    var weightedReal = (oddReal * weightCosine) - (oddImaginary * weightSine);
                    var weightedImaginary = (oddReal * weightSine) + (oddImaginary * weightCosine);

                    real[even] = evenReal + weightedReal;
                    imaginary[even] = evenImaginary + weightedImaginary;
                    real[odd] = evenReal - weightedReal;
                    imaginary[odd] = evenImaginary - weightedImaginary;
                }
            }
        }
    }
}
