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

    [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern int SHParseDisplayName(string path,IntPtr context,out IntPtr pidl,uint flags,out uint attributes);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct IconInfo
    {
        public IntPtr Handle;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string TypeName;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(IntPtr id,uint attributes,out IconInfo icon,uint size,uint flags);
    [DllImport("user32")]
    private static extern bool DestroyIcon(IntPtr handle);

    private static BitmapSource? ShellIcon(string path)
    {
        var id=IntPtr.Zero;
        IconInfo icon=default;
        try
        {
            if (SHParseDisplayName(path,IntPtr.Zero,out id,0,out _) < 0 || id==IntPtr.Zero) return null;
            if (SHGetFileInfo(id,0,out icon,(uint)Marshal.SizeOf<IconInfo>(),0x108)==IntPtr.Zero || icon.Handle==IntPtr.Zero) return null;
            var source=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,System.Windows.Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            if(icon.Handle!=IntPtr.Zero) DestroyIcon(icon.Handle);
            if(id!=IntPtr.Zero) Marshal.FreeCoTaskMem(id);
        }
    }

    internal static Task<BitmapSource?[]> IconsAsync(string[] ids) => RunStaAsync(() => ids.Select(Icon).ToArray());

    private static BitmapSource? Icon(string id)
    {
        IImageFactory? item = null;
        IntPtr handle = IntPtr.Zero;
        try
        {
            var iid = typeof(IImageFactory).GUID;
            var path = id == "@file-explorer" ? "shell:MyComputerFolder" : AppsFolder + "\\" + id;
            if (ShellIcon(path) is {} original) return original;
            if (Path.IsPathFullyQualified(id) && File.Exists(id)) path=id;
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
