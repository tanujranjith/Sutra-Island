using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Windows.Services;

public sealed partial class WindowsLauncher
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageFactory
    {
        [PreserveSig] int GetImage(System.Drawing.Size size, uint flags, out IntPtr bitmap);
    }

    [DllImport("shell32",CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IImageFactory item);
    [DllImport("gdi32")]
    private static extern bool DeleteObject(IntPtr handle);

    internal static Task<BitmapSource?[]> IconsAsync(string[] ids) => RunStaAsync(() => ids.Select(Icon).ToArray());

    private static BitmapSource? Icon(string id)
    {
        IImageFactory? item = null;
        IntPtr handle = IntPtr.Zero;
        try
        {
            var iid = typeof(IImageFactory).GUID;
            var path = id == "@file-explorer" ? "shell:MyComputerFolder" : AppsFolder + "\\" + id;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item) < 0 ||
                item.GetImage(new(48,48), 4, out handle) < 0 || handle == IntPtr.Zero) return null;
            var image = Imaging.CreateBitmapSourceFromHBitmap(handle, IntPtr.Zero, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception) { return null; }
        finally
        {
            if (handle != IntPtr.Zero) DeleteObject(handle);
            Release(item);
        }
    }
}
