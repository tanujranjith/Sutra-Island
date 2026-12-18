using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Interop;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace DynamicIsland.Windows.Services.Q;

public sealed class ScreenContextService(LoggingService log) : IQScreenContextService
{
    public nint LastForegroundTarget { get; private set; }

    public void RememberForeground(nint excludedWindow)
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground != nint.Zero && foreground != excludedWindow && NativeMethods.IsWindow(foreground))
        {
            NativeMethods.GetWindowThreadProcessId(foreground, out var pid);
            if (pid == Environment.ProcessId) return;
            LastForegroundTarget = foreground;
        }
    }

    public async Task<QScreenContext?> CaptureAsync(nint targetWindow, QCaptureMode mode, CancellationToken cancellationToken)
    {
        if (mode == QCaptureMode.AllDisplays || targetWindow == nint.Zero || !NativeMethods.IsWindow(targetWindow))
        {
            RememberForeground(nint.Zero);
            if (LastForegroundTarget != nint.Zero && NativeMethods.IsWindow(LastForegroundTarget))
                targetWindow = LastForegroundTarget;
        }
        if (targetWindow == nint.Zero || !NativeMethods.IsWindow(targetWindow)) return null;
        if (!NativeMethods.GetWindowRect(targetWindow, out var rect) || rect.Width <= 0 || rect.Height <= 0) return null;
        try
        {
            var regions = new List<NativeMethods.Rect>();
            if (mode == QCaptureMode.AllDisplays)
            {
                var active = System.Windows.Forms.Screen.FromHandle(targetWindow);
                regions.Add(Bounds(active));
                foreach (var screen in System.Windows.Forms.Screen.AllScreens)
                    if (screen.DeviceName != active.DeviceName) regions.Add(Bounds(screen));
            }
            else if (mode == QCaptureMode.ActiveMonitor)
            {
                var point = new System.Drawing.Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
                regions.Add(Bounds(System.Windows.Forms.Screen.FromPoint(point)));
            }
            else regions.Add(rect);

            NativeMethods.GetWindowThreadProcessId(targetWindow, out var pid);
            var process = "Unknown window";
            try { process = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { }
            var titleBuffer = new System.Text.StringBuilder(256);
            NativeMethods.GetWindowText(targetWindow, titleBuffer, titleBuffer.Capacity);
            var title = titleBuffer.Length == 0 ? process : titleBuffer.ToString();
            // Start each pixel copy in the same batch, before waiting on OCR.
            // WhenAll preserves input order even if a smaller monitor finishes first.
            var capturedAt = DateTimeOffset.Now;
            var frames = await Task.WhenAll(regions.Select(region => Task.Run(async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var png = CapturePixels(region) ?? throw new InvalidOperationException("Screen capture returned no pixels.");
                string text;
                try { text = await RecognizeAsync(png, cancellationToken).ConfigureAwait(false); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    log.Error("Q OCR was unavailable; continuing with the captured image", ex);
                    text = string.Empty;
                }
                return new QExternalDisplay(region.Width, region.Height, text, png);
            }, cancellationToken))).ConfigureAwait(false);
            var first = frames[0];
            return new QScreenContext(title, process, first.Width, first.Height, first.OcrText, first.PngBytes, capturedAt)
            {
                ExternalDisplays = frames[1..]
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            log.Error("Q screen capture failed", ex);
            return null;
        }
    }

    private static NativeMethods.Rect Bounds(System.Windows.Forms.Screen screen)
    {
        var bounds = screen.Bounds;
        return new NativeMethods.Rect { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom };
    }

    internal static byte[]? CapturePixels(NativeMethods.Rect rect)
    {
        using var bitmap = CaptureBitmap(rect);
        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        return output.ToArray();
    }

    // The caller owns the pixels. Local screenshots can use them directly without
    // encoding a full desktop PNG only to decode it again for selection/preview.
    internal static Bitmap CaptureBitmap(NativeMethods.Rect rect)
    {
        var bitmap = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, bitmap.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    private static async Task<string> RecognizeAsync(byte[] png, CancellationToken cancellationToken)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null) return string.Empty;
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(png.AsBuffer()).AsTask(cancellationToken).ConfigureAwait(false);
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken).ConfigureAwait(false);
        using var bitmap = await decoder.GetSoftwareBitmapAsync().AsTask(cancellationToken).ConfigureAwait(false);
        var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken).ConfigureAwait(false);
        return string.Join(Environment.NewLine, result.Lines.Select(line => line.Text));
    }
}
