using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Interop;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Windows.Views;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;

namespace DynamicIsland.Windows.Services;

/// <summary>Local pixel capture only: no OCR, provider calls, persistence, or upload.</summary>
internal sealed class ScreenshotTool(IslandWindow island, ScreenContextService screen, Func<bool> reduced, Action<BitmapSource>? copied = null) : IDisposable
{
    private ScreenshotPreview? _preview;
    private CaptureOverlay? _overlay;
    private CaptureToolbarWindow? _toolbar;
    private bool _busy, _disposed;
    private readonly List<Window> _pins = [];

    /// <summary>
    /// Opens the full-desktop capture overlay immediately. Region selection is armed
    /// by default; nothing is copied or saved until the user chooses a region/window
    /// or confirms full-screen capture.
    /// </summary>
    public void Open()
    {
        if (_disposed || _busy || _overlay is not null) return;
        _ = OpenOverlayAsync();
    }

    private async Task OpenOverlayAsync()
    {
        _busy = true;
        var wasVisible = island.IsVisible;
        var previousForeground = NativeMethods.GetForegroundWindow();
        var restoreFocus = false;
        var fallbackFocus = nint.Zero;
        // Capture the anchor before hiding the Island; the toolbar grows from the
        // same neck point used by notifications and the command palette.
        var anchor = island.PaletteAnchorBounds;
        var workArea = island.PaletteWorkArea;
        var previousPreview = _preview;
        CaptureToolbarWindow? toolbar = null;
        try
        {
            previousPreview?.SuspendForCapture();
            screen.RememberForeground(new System.Windows.Interop.WindowInteropHelper(island).Handle);
            fallbackFocus = screen.LastForegroundTarget;
            // Hide our own surfaces before acquiring pixels. The overlay is created from
            // this frozen snapshot, so neither the Island nor the toolbar can appear in it.
            island.SetCaptureHidden(true);
            island.Hide();
            foreach (var pin in _pins) pin.Hide();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            await Task.Delay(60);

            var bounds = Forms.SystemInformation.VirtualScreen;
            if (bounds.Width <= 0 || bounds.Height <= 0 || (long)bounds.Width * bounds.Height > 100_000_000)
                throw new InvalidOperationException("This desktop is too large to capture. Try a smaller region after changing display scaling.");

            BitmapSource? bitmap = null;
            var mode = CaptureOverlay.RegionMode;
            using (var background = await Task.Run(() => ScreenContextService.CaptureBitmap(new NativeMethods.Rect
                   {
                       Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom
                   })))
            {
                if (_disposed) return;

                var windows = CaptureWindowEnumerator.Enumerate(bounds);
                using var overlay = new CaptureOverlay(bounds, background, windows);
                _overlay = overlay;
                CaptureRequest? selection;
                try
                {
                    toolbar = new CaptureToolbarWindow();
                    _toolbar = toolbar;
                    toolbar.ModeRequested += overlay.SetMode;
                    toolbar.ConfirmRequested += overlay.Confirm;
                    toolbar.CancelRequested += overlay.Cancel;
                    overlay.ModeChanged += toolbar.SetMode;
                    overlay.FocusToolbarRequested += toolbar.FocusToolbar;

                    var selectionTask = overlay.SelectAsync();
                    // The owner relationship keeps the WPF toolbar above the topmost
                    // WinForms capture surface even after the overlay is clicked.
                    new System.Windows.Interop.WindowInteropHelper(toolbar).Owner = overlay.Handle;
                    toolbar.PresentFromIsland(anchor, workArea, reduced());
                    selection = await selectionTask;
                }
                finally
                {
                    _overlay = null;
                    if (toolbar is not null)
                    {
                        if (!_disposed && !overlay.IsDisposed && toolbar.IsVisible)
                            await toolbar.DismissAsync();
                        if (toolbar.IsLoaded) toolbar.Close();
                        if (ReferenceEquals(_toolbar, toolbar)) _toolbar = null;
                        toolbar=null;
                    }
                    if (!overlay.IsDisposed) overlay.Hide();
                }
                if (_disposed) return;
                if (selection is not { } request)
                {
                    // Escape, right-click, or closing the overlay: save and copy nothing.
                    restoreFocus = previousPreview is null;
                    return;
                }

                var crop = Drawing.Rectangle.Intersect(request.Region,
                    new Drawing.Rectangle(0, 0, background.Width, background.Height));
                if (crop.Width <= 1 || crop.Height <= 1)
                    throw new InvalidOperationException("That area is too small to capture. Drag a larger region.");

                mode = request.Mode;
                bitmap = await Task.Run(() => CopyPixels(background, crop));
                if (_disposed) return;
            }

            if (bitmap is null || _disposed) return;
            previousPreview?.Close();
            var preview = Preview();
            preview.SetImage(bitmap);
            preview.SetMode(mode);
            var copied = await preview.CopyAsync();
            if (_disposed || !ReferenceEquals(preview,_preview)) return;
            preview.BeginSurfaceRestore();
            preview.PresentInline(island,workArea);
            if (copied) preview.ShowCopiedToast();
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                var preview = Preview();
                preview.SetStatus(ex is InvalidOperationException && ex is not ObjectDisposedException && !ex.Message.Contains("HwndSource")
                    ? ex.Message
                    : "Capture failed. Try again or choose a smaller region.");
                if (preview != previousPreview) preview.PresentInline(island,workArea);
            }
        }
        finally
        {
            _overlay = null;
            if (toolbar is not null)
            {
                try { toolbar.Close(); } catch { /* already closed with its owner */ }
                if (ReferenceEquals(_toolbar, toolbar)) _toolbar = null;
            }
            if (!_disposed)
            {
                island.SetCaptureHidden(false);
                if (previousPreview != null && previousPreview == _preview)
                    previousPreview.ResumeAfterCapture();
                var preview = _preview;
                if (preview is { OnScreen: true }) preview.BeginSurfaceRestore();
                if (wasVisible) island.Show();
                foreach (var pin in _pins) pin.Show();
                if (preview is { OnScreen: true }) preview.EndSurfaceRestore();
                if (restoreFocus) RestoreForeground(previousForeground, fallbackFocus);
            }
            else island.SetCaptureHidden(false);
            _busy = false;
        }
    }

    private static void RestoreForeground(nint previous, nint fallback)
    {
        var target = NativeMethods.IsWindow(previous) && NativeMethods.IsWindowVisible(previous)
            ? previous
            : fallback;
        if (target != nint.Zero && NativeMethods.IsWindow(target))
            NativeMethods.SetForegroundWindow(target);
    }

    private ScreenshotPreview Preview()
    {
        if (_preview is null)
        {
            _preview = new ScreenshotPreview(Pin, copied: copied);
            _preview.Closed += (_, _) => _preview = null;
        }
        return _preview;
    }

    internal static BitmapSource Decode(byte[] png)
    {
        using var stream = new MemoryStream(png);
        var image = new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();return image;
    }
    internal static BitmapSource CopyPixels(Drawing.Bitmap bitmap, Drawing.Rectangle? region = null)
    {
        var rect = region ?? new Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, Drawing.Imaging.ImageLockMode.ReadOnly, Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var rowBytes = checked(rect.Width * 4);
            BitmapSource image;
            if (data.Stride > 0)
            {
                // BitmapSource.Create copies the buffer into an OnLoad WIC bitmap.
                // No GDI handle, pointer, or full-desktop source survives this call.
                var size = checked((rect.Height - 1) * data.Stride + rowBytes);
                image = BitmapSource.Create(rect.Width, rect.Height, 96, 96, PixelFormats.Bgra32, null, data.Scan0, size, data.Stride);
            }
            else
            {
                // GDI can expose bottom-up rows. Normalize only that uncommon case.
                var pixels = new byte[checked(rowBytes * rect.Height)];
                for (var row = 0; row < rect.Height; row++)
                    System.Runtime.InteropServices.Marshal.Copy(nint.Add(data.Scan0, checked(row * data.Stride)), pixels, row * rowBytes, rowBytes);
                image = BitmapSource.Create(rect.Width, rect.Height, 96, 96, PixelFormats.Bgra32, null, pixels, rowBytes);
            }
            image.Freeze();
            return image;
        }
        finally { bitmap.UnlockBits(data); }
    }
    private void Pin(BitmapSource bitmap)
    {
        // Pinned images retain full-resolution pixels. Bound their lifetime and count.
        var bytes=(long)bitmap.PixelWidth*bitmap.PixelHeight*4;
        const long budget=128L*1024*1024;
        if(bytes>budget){_preview?.SetStatus("This image is too large to pin. Save it or capture a smaller region.");return;}
        while(_pins.Count>0 && (_pins.Count>=3 || _pins.Sum(p=>(long)(p.Tag??0L))+bytes>budget))_pins[0].Close();
        var image=new Image { Source=bitmap, Stretch=Stretch.Uniform };
        var pin=new Window { Title="Pinned screenshot",Tag=bytes,Content=image,Width=Math.Min(600,bitmap.PixelWidth),Height=Math.Min(450,bitmap.PixelHeight),MinWidth=100,MinHeight=80,Topmost=true,ShowInTaskbar=false,Background=Brushes.Black };
        pin.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)pin.Close();};
        pin.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)pin.Close();else pin.DragMove();};
        pin.Closed+=(_,_)=>{image.Source=null;_pins.Remove(pin);};_pins.Add(pin);pin.Show();
    }
    public void Dispose()
    {
        _disposed = true;
        _overlay?.Cancel();
        _toolbar?.Close();
        _preview?.Close();
        foreach (var pin in _pins.ToArray()) pin.Close();
    }
}

internal sealed class ScreenshotPreview : Window
{
    private readonly NotificationMorphHost _morph=new() { Margin=new Thickness(14) };
    private readonly Border _card;
    private readonly InkCanvas _ink=new() { EditingMode=InkCanvasEditingMode.None };
    private readonly TextBlock _status=new() { Foreground=Brushes.LightGray,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8) };
    private readonly TextBlock _title=new() { Text="Screenshot",Foreground=Brushes.LightGray,FontSize=13,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8) };
    private BitmapSource? _image;
    private readonly List<Button> _imageButtons=[];
    private Button? _drawButton;
    private bool _copying;
    private bool _suppressDismiss;
    private readonly Action<BitmapSource> _copy;
    private readonly Action<BitmapSource>? _copied;
    private readonly Viewbox _imageView;
    private readonly System.Windows.Controls.Primitives.UniformGrid _actions;
    private readonly System.Windows.Threading.DispatcherTimer _autoClose = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly System.Windows.Threading.DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(2600) };
    internal Border CopyNotice { get; } = new()
    {
        Visibility=Visibility.Collapsed, HorizontalAlignment=System.Windows.HorizontalAlignment.Center,
        VerticalAlignment=VerticalAlignment.Center, IsHitTestVisible=false, Margin=new Thickness(42,0,42,0),
        Child=new Viewbox { StretchDirection=StretchDirection.DownOnly, Child=new TextBlock
        {
            Text="✓  Screenshot copied to clipboard", Foreground=new SolidColorBrush(Color.FromRgb(202,184,255)),
            FontSize=14, FontWeight=FontWeights.SemiBold
        }}
    };
    private readonly ScrollViewer _viewport = new()
    {
        HorizontalScrollBarVisibility=ScrollBarVisibility.Auto, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalContentAlignment=System.Windows.HorizontalAlignment.Center, VerticalContentAlignment=VerticalAlignment.Center,
        Margin=new Thickness(4,12,4,4), Visibility=Visibility.Collapsed
    };
    private readonly Canvas _selection = new() { Background=Brushes.Transparent, Visibility=Visibility.Collapsed };
    private readonly Border _outline = new() { BorderBrush=Brushes.MediumPurple, BorderThickness=new Thickness(2), Visibility=Visibility.Collapsed };
    private readonly Stack<(int Strokes, Int32Rect Area, BitmapSource Patch)> _blurs = new();
    private readonly StackPanel _zoomBar = new() { Orientation=System.Windows.Controls.Orientation.Horizontal, Visibility=Visibility.Collapsed };
    private readonly Button _expand;
    private Button? _blurButton;
    private Rect _area, _compact;
    private bool _expanded, _editing;
    private double _zoom=1;
    private System.Windows.Point _start;

    private void BeginEditing()
    {
        ++_receipt;
        _editing=true;
        _autoClose.Stop();
        CloseCopiedToast();
    }

    private IslandWindow? _owner;
    internal bool OnScreen => _owner!=null || IsVisible;

    internal void PresentInline(IslandWindow owner, Rect area)
    {
        _area=area;
        _owner=owner;
        System.Windows.Data.Binding Face() => new("DataContext.IslandFaceBrush") { Source = owner };
        System.Windows.Data.Binding Secondary() => new("DataContext.SecondaryTextBrush") { Source = owner };
        System.Windows.Data.Binding Primary() => new("DataContext.PrimaryTextBrush") { Source = owner };
        System.Windows.Data.BindingOperations.SetBinding(_morph, NotificationMorphHost.RevealFillProperty, Face());
        System.Windows.Data.BindingOperations.SetBinding(_card, Border.BackgroundProperty, Face());
        System.Windows.Data.BindingOperations.SetBinding(_status, TextBlock.ForegroundProperty, Secondary());
        System.Windows.Data.BindingOperations.SetBinding(_title, TextBlock.ForegroundProperty, Secondary());
        foreach (var button in _imageButtons)
            if (button.Content is System.Windows.Shapes.Path glyph)
                System.Windows.Data.BindingOperations.SetBinding(glyph, System.Windows.Shapes.Shape.StrokeProperty, Primary());
        Content=null;
        _morph.Margin = new Thickness(0);
        _morph.RevealProgress=1;
        _morph.Focusable=true;
        Width=Math.Min(580,area.Width-16);
        SetZoom(1);
        _morph.IsVisibleChanged += (_, _) =>
        {
            if (!_morph.IsVisible) _autoClose.Stop();
            else if (!_editing && !_morph.IsMouseOver) _autoClose.Start();
        };
        owner.ShowMarkup(_morph);
        Closed+=(_,_)=>{
            if(owner.MarkupHost.Child==_morph) owner.ShowMarkup(null);
            _owner=null;
        };
        if(!_editing && _morph.IsVisible) _autoClose.Start();
    }

    internal void ToggleEditor()
    {
        BeginEditing();
        if(!_expanded) _compact=new Rect(_owner==null?Left:0,_owner==null?Top:0,Width,ActualHeight);
        _expanded=!_expanded;
        var bounds=_expanded ? Rect.Inflate(_area,-8,-8) : _compact;
        if (_owner==null) { Left=bounds.Left; Top=bounds.Top; }
        MinWidth=MaxWidth=Width=bounds.Width;
        UpdateLayout();
        _expand.Content=_expanded ? "Compact" : "Expand";
        _expand.ToolTip=_expanded ? "Return to preview" : "Open larger editor";
        System.Windows.Automation.AutomationProperties.SetName(_expand,(string)_expand.Content);
        _zoomBar.Visibility=_expanded ? Visibility.Visible : Visibility.Collapsed;
        SetZoom(1);
        _owner?.ShowMarkup(_morph,_expanded);
    }

    internal void SetZoom(double zoom)
    {
        if(_image is null)return;
        var centerX=(_viewport.HorizontalOffset+_viewport.ViewportWidth/2)/Math.Max(1,_viewport.ExtentWidth);
        var centerY=(_viewport.VerticalOffset+_viewport.ViewportHeight/2)/Math.Max(1,_viewport.ExtentHeight);
        var width=Math.Max(100,Width-70);
        var height=_expanded ? Math.Max(100,_area.Height-240) : 280;
        _viewport.Height=_expanded ? height : double.NaN;
        _zoom=Math.Clamp(zoom,1,8);
        // Keep small captures sharp in the preview. Expand still offers fit and zoom.
        var fit = Math.Min(width / _ink.Width, height / _ink.Height);
        var scale = _expanded ? fit * _zoom : Math.Min(1, fit);
        _imageView.Width=_ink.Width*scale;
        _imageView.Height=_ink.Height*scale;
        _viewport.UpdateLayout();
        _viewport.ScrollToHorizontalOffset(centerX*_viewport.ExtentWidth-_viewport.ViewportWidth/2);
        _viewport.ScrollToVerticalOffset(centerY*_viewport.ExtentHeight-_viewport.ViewportHeight/2);
    }

    internal void SuspendForCapture()
    {
        _suppressDismiss=true;
        _autoClose.Stop();
        CloseCopiedToast();
        if(_owner==null) Hide();
    }

    internal void ResumeAfterCapture()
    {
        if(_owner==null) Show();
        if(!_editing&&!_morph.IsMouseOver)_autoClose.Start();
    }

    private string _mark = "";
    private readonly System.Windows.Controls.TextBox _caption = new()
    {
        Width=200, FontSize=16, Padding=new Thickness(5), Foreground=Brushes.White, Background=Brushes.Black,
        MaxLength=180, Visibility=Visibility.Collapsed
    };
    private readonly System.Windows.Shapes.Line _arrowLine = new() { Visibility=Visibility.Collapsed, Stroke=Brushes.OrangeRed, StrokeThickness=5, IsHitTestVisible=false };
    private void MarkTool(string mark)
    {
        BeginEditing();
        CommitCaption();
        _mark=mark;
        _ink.EditingMode=InkCanvasEditingMode.None;
        _selection.Visibility=Visibility.Visible;
        _drawButton!.Tag=_blurButton!.Tag=null;
        SetStatus(mark=="Text" ? "Click to place text. Press Enter to apply." : "Drag to point an arrow.");
    }

    private void CommitCaption()
    {
        if (_caption.Visibility!=Visibility.Visible) return;
        _caption.Visibility=Visibility.Collapsed;
        var text=_caption.Text.Trim();
        _caption.Clear();
        if (text.Length==0 || _image==null) return;
        var label = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture,
            System.Windows.FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),_caption.FontSize,Brushes.White,1)
            { MaxTextWidth=Math.Max(30,_ink.Width-Canvas.GetLeft(_caption)-10) };
        int w=(int)Math.Ceiling(label.Width)+10, h=(int)Math.Ceiling(label.Height)+8;
        if ((long)w*h>16000000) { SetStatus("Try a shorter label."); return; }
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            dc.DrawRoundedRectangle(Brushes.Black,null,new Rect(0,0,w,h),6,6);
            dc.DrawText(label,new System.Windows.Point(5,4));
        }
        var patch=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        patch.Render(visual); patch.Freeze();
        _blurs.Push((_ink.Strokes.Count,new Int32Rect((int)Canvas.GetLeft(_caption),(int)Canvas.GetTop(_caption),w,h),patch));
        UpdateBackground();
    }

    internal void AddArrow(System.Windows.Point start,System.Windows.Point end)
    {
        var vector=end-start;
        if (vector.Length<5) return;
        var length=Math.Min(28,vector.Length*.35);
        vector.Normalize();
        var tail=end-vector*length;
        var side=new System.Windows.Vector(-vector.Y,vector.X)*(length*.5);
        var points=new StylusPointCollection();
        foreach(var pt in new[]{ start,end,tail+side,end,tail-side }) points.Add(new StylusPoint(pt.X,pt.Y));
        var pen=_ink.DefaultDrawingAttributes.Clone();
        pen.FitToCurve=false;
        _ink.Strokes.Add(new Stroke(points,pen));
    }

    internal void SelectTool(bool blur)
    {
        BeginEditing();
        CommitCaption();
        if (_mark.Length>0) _selection.Visibility=Visibility.Collapsed;
        _mark="";
        var draw=!blur && _ink.EditingMode!=InkCanvasEditingMode.Ink;
        blur=blur && !_selection.IsVisible;
        _ink.EditingMode=draw ? InkCanvasEditingMode.Ink : InkCanvasEditingMode.None;
        _selection.Visibility=blur ? Visibility.Visible : Visibility.Collapsed;
        _drawButton!.Tag=draw ? "active" : null;
        _blurButton!.Tag=blur ? "active" : null;
        SetStatus(blur ? "Drag over text to blur it. Copy again to use the edited image." :
            draw ? "Draw on the screenshot. Copy again to use your edits." : "Tools off. Copy, save or pin your edits.");
    }

    private Rect SelectionBounds(System.Windows.Input.MouseEventArgs e)
    {
        var rect=new Rect(_start,e.GetPosition(_selection));
        rect.Intersect(new Rect(0,0,_ink.Width,_ink.Height));
        return rect;
    }

    internal void Blur(Rect rect)
    {
        if(_image is null || rect.Width<1 || rect.Height<1)return;
        var x=(int)rect.Left;
        var y=(int)rect.Top;
        var region=new Int32Rect(x,y,(int)Math.Ceiling(rect.Right)-x,(int)Math.Ceiling(rect.Bottom)-y);
        // Average blocks of source pixels, then interpolate them back to the selected size.
        var crop=new CroppedBitmap(_image,region);
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        var patch=new RenderTargetBitmap(Math.Max(1,region.Width/20),Math.Max(1,region.Height/20),96,96,PixelFormats.Pbgra32);
        using(var dc=visual.RenderOpen())dc.DrawImage(crop,new Rect(0,0,patch.PixelWidth,patch.PixelHeight));
        patch.Render(visual);
        patch.Freeze();
        _blurs.Push((_ink.Strokes.Count,region,patch));
        UpdateBackground();
    }

    private void UpdateBackground()
    {
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open())
        {
            dc.DrawImage(_image,new Rect(0,0,_ink.Width,_ink.Height));
            foreach(var (_,r,patch) in _blurs.Reverse())
                dc.DrawImage(patch,new Rect(r.X,r.Y,r.Width,r.Height));
        }
        drawing.Freeze();
        _ink.Background=new DrawingBrush(drawing);
    }

    internal void Undo()
    {
        if(_blurs.TryPeek(out var last) && last.Strokes==_ink.Strokes.Count)
        {
            _blurs.Pop();
            UpdateBackground();
        }
        else if(_ink.Strokes.Count>0)_ink.Strokes.RemoveAt(_ink.Strokes.Count-1);
    }
    public ScreenshotPreview(Action<BitmapSource> pin,Action<BitmapSource>? copy=null,Action<BitmapSource>? copied=null)
    {
        _copy=copy??CopyLocal;
        _copied=copied;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source=new Uri("/DynamicIsland.Windows;component/Views/ScreenshotResources.xaml",UriKind.Relative) });
        Title="Screenshot · Sutra Island";Width=580;SizeToContent=SizeToContent.Height;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;
        var content=new StackPanel { Margin=new Thickness(16) };
        var header=new DockPanel();var close=Button("Close",()=>Close());close.Content=new System.Windows.Shapes.Path
        {
            Data=Geometry.Parse("M1,1 L11,11 M11,1 L1,11"), Stroke=Brushes.White,
            StrokeThickness=1.4, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round
        };
        close.Width=36;close.MinHeight=36;close.Padding=new Thickness(8);close.Background=Brushes.Transparent;close.BorderBrush=Brushes.Transparent;close.ToolTip="Close screenshot · Esc";DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
        _expand=Button("Expand",ToggleEditor);
        _expand.Visibility=Visibility.Collapsed;
        DockPanel.SetDock(_expand,Dock.Right);
        header.Children.Add(_expand);
        _zoomBar.Children.Add(Button("−",()=>SetZoom(_zoom/1.5)));
        _zoomBar.Children.Add(Button("Fit",()=>SetZoom(1)));
        _zoomBar.Children.Add(Button("+",()=>SetZoom(_zoom*1.5)));
        DockPanel.SetDock(_zoomBar,Dock.Right);
        header.Children.Add(_zoomBar);
        header.Children.Add(_title);
        var heading=new Grid { Height=38 };
        heading.Children.Add(header);
        heading.Children.Add(CopyNotice);
        content.Children.Add(heading);
        var layers=new Grid();
        layers.Children.Add(_ink);
        layers.Children.Add(_selection);
        _selection.Children.Add(_outline);
        _selection.Children.Add(_arrowLine);
        _selection.Children.Add(_caption);
        _caption.LostKeyboardFocus+=(_,_)=>CommitCaption();
        _selection.Cursor=System.Windows.Input.Cursors.Cross;
        _selection.MouseLeftButtonDown+=(_,e)=>{
            if(_caption.IsMouseOver)return;
            CommitCaption();
            _start=e.GetPosition(_selection);
            if (_mark=="Text")
            {
                _caption.FontSize=Math.Clamp(_ink.Width/50,18,52);
                _caption.Width=Math.Min(_ink.Width,12*_caption.FontSize);
                Canvas.SetLeft(_caption,Math.Min(_start.X,_ink.Width-_caption.Width));
                Canvas.SetTop(_caption,Math.Max(0,Math.Min(_start.Y,_ink.Height-_caption.FontSize*1.8)));
                _caption.Visibility=Visibility.Visible;
                _caption.Focus();
                e.Handled=true;
                return;
            }
            _selection.CaptureMouse();
            e.Handled=true;
        };
        _selection.MouseMove+=(_,e)=>{
            if(!_selection.IsMouseCaptured)return;
            var r=SelectionBounds(e);
            if(_mark=="Arrow")
            {
                var point=e.GetPosition(_selection);
                _arrowLine.X1=_start.X;_arrowLine.Y1=_start.Y;
                _arrowLine.X2=point.X;_arrowLine.Y2=point.Y;
                _arrowLine.Visibility=Visibility.Visible;
                return;
            }
            Canvas.SetLeft(_outline,r.Left);
            Canvas.SetTop(_outline,r.Top);
            _outline.Width=r.Width;
            _outline.Height=r.Height;
            _outline.Visibility=Visibility.Visible;
        };
        _selection.LostMouseCapture+=(_,_)=>_arrowLine.Visibility=_outline.Visibility=Visibility.Collapsed;
        _selection.MouseLeftButtonUp+=(_,e)=>{
            if(!_selection.IsMouseCaptured)return;
            var r=SelectionBounds(e);
            _selection.ReleaseMouseCapture();
            if (_mark=="Arrow") AddArrow(_start,e.GetPosition(_selection)); else Blur(r);
        };
        _imageView=new Viewbox { Child=layers };
        _viewport.Content=_imageView;
        content.Children.Add(_viewport);
        _ink.DefaultDrawingAttributes=new DrawingAttributes { Color=Colors.OrangeRed,Width=5,Height=5,FitToCurve=true };
        var actions=new System.Windows.Controls.Primitives.UniformGrid
        {
            Visibility=Visibility.Collapsed, Rows=1, Columns=8, Margin=new Thickness(0,8,0,0),
            MaxWidth=680, HorizontalAlignment=System.Windows.HorizontalAlignment.Stretch
        };
        _actions=actions;
        void Action(string title,Action action)
        {
            var button=Button(title,action);
            button.IsEnabled=false;
            button.Padding=new Thickness(2,4,2,4);
            button.BorderThickness=new Thickness(0);
            button.Margin=new Thickness(2);
            if(title=="Copy") button.Tag="primary";
            if(title=="Blur") _blurButton=button;
            if(title=="Draw") _drawButton=button;
            var path = title switch
            {
                "Save PNG" => "M10,1 V14 M4,8 L10,14 16,8 M2,14 V19 H18 V14",
                "Draw" => "M2,18 L3,13 15,1 19,5 7,17 Z M12,4 L16,8",
                "Arrow" => "M2,18 L18,2 M7,2 H18 V13",
                "Text" => "M2,6 V2 H18 V6 M10,2 V18 M6,18 H14",
                "Blur" => "M10,1 Q3,9 3,12 A7,7 0 0 0 17,12 Q17,9 10,1 M6,12 Q6,15 9,16",
                "Undo" => "M7,1 L1,7 7,13 M2,7 H13 A6,6 0 0 1 13,19 H8",
                _ => "M11,1 L19,9 M12,2 L6,8 H2 L12,18 V14 L18,8 M7,13 L1,19"
            };
            button.MinHeight = 38;
            button.ToolTip = title;
            button.Content = title == "Copy" ? "Copy" :
                new System.Windows.Shapes.Path { Data=Geometry.Parse(path), Stroke=Brushes.White,
                    StrokeThickness=1.7, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,
                    StrokeLineJoin=PenLineJoin.Round, Width=21, Height=21, Stretch=Stretch.Uniform };

            _imageButtons.Add(button);
            actions.Children.Add(button);
        }
        Action("Draw",()=>SelectTool(false));
        Action("Arrow",()=>MarkTool("Arrow")); Action("Text",()=>MarkTool("Text"));
        Action("Blur",()=>SelectTool(true));
        Action("Undo",Undo);Action("Pin",()=>{_suppressDismiss=true;try{pin(RenderImage());}catch(Exception){SetStatus("Could not pin this image. Try a smaller region.");}finally{Dispatcher.BeginInvoke(()=>_suppressDismiss=false,System.Windows.Threading.DispatcherPriority.Background);}});Action("Save PNG",Save);Action("Copy",()=>{_ = CopyAsync();});content.Children.Add(actions);
        content.Children.Add(_status);SetStatus("No capture yet.");
        _card=new Border { Background=Brushes.Black,CornerRadius=new CornerRadius(20),Child=content };
        _morph.Children.Add(new ScrollViewer { Content=_card,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });Content=_morph;
        _morph.PreviewKeyDown+=(_,e)=>
        {
            if (_caption.IsKeyboardFocusWithin)
            {
                if (e.Key==Key.Escape) _caption.Clear();
                if (e.Key is Key.Escape or Key.Enter) { CommitCaption(); e.Handled=true; }
                return;
            }
            if(e.Key==Key.Escape){e.Handled=true;Close();return;}
            if(_image is null || Keyboard.Modifiers!=ModifierKeys.Control)return;
            switch(e.Key)
            {
                case Key.Z: Undo(); break;
                case Key.C: _=CopyAsync(); break;
                case Key.S: Save(); break;
                default: return;
            }
            e.Handled=true;
        };
        _morph.MouseEnter+=(_,_)=>_autoClose.Stop();
        _morph.MouseLeave+=(_,_)=>{if(OnScreen&&!_editing&&!_suppressDismiss)_autoClose.Start();};
        _autoClose.Tick+=(_,_)=>OnPreviewTimeout();
        _toastTimer.Tick+=(_,_)=>CloseCopiedToast();
        Deactivated+=(_,_)=>{if(!_suppressDismiss&&!_editing)Close();};
        Closed+=(_,_)=>{_autoClose.Stop();CloseCopiedToast();_morph.BeginAnimation(NotificationMorphHost.RevealProgressProperty,null);_ink.Strokes.Clear();_ink.Background=null;_image=null;};
    }
    internal bool PreviewTimeoutArmed => _autoClose.IsEnabled;

    internal void OnPreviewTimeout()
    {
        _autoClose.Stop();
        if(_morph.IsVisible && !_editing && !_suppressDismiss && !_morph.IsMouseOver)Close();
    }

    private Button Button(string text,Action click)
    {
        var content=new StackPanel {Orientation=System.Windows.Controls.Orientation.Horizontal};
        var glyph=text switch {"Copy"=>"\uE8C8","Save PNG"=>"\uE74E","Draw"=>"\uE70F","Undo"=>"\uE7A7","Pin"=>"\uE718",_=>""};
        if(glyph.Length>0)content.Children.Add(new TextBlock {Text=glyph,FontFamily=new FontFamily("Segoe Fluent Icons"),FontSize=13,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)});
        content.Children.Add(new TextBlock {Text=text,VerticalAlignment=VerticalAlignment.Center});
        var button=new Button { Content=content,Style=(Style)FindResource("ScreenshotButton"),ToolTip=text };
        System.Windows.Automation.AutomationProperties.SetName(button,text);
        button.Click+=(_,_)=>click();return button;
    }
    public void SetMode(string mode)
    {
        _title.Text = mode switch
        {
            CaptureOverlay.WindowMode => "Screenshot · Window",
            CaptureOverlay.ScreenMode => "Screenshot · Full screen",
            _ => "Screenshot · Region"
        };
    }
    internal static System.Windows.DataObject ClipboardData(BitmapSource image)
    {
        var data = new System.Windows.DataObject();
        data.SetImage(image);
        // Browsers and chat editors commonly request PNG, while Windows apps use DIB/Bitmap.
        // Publish actual image bytes in both formats rather than relying on WPF auto-conversion.
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
        var pngBytes = new MemoryStream(); png.Save(pngBytes); pngBytes.Position = 0;
        data.SetData("PNG", pngBytes, false);
        var opaque = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
        var bmp = new BmpBitmapEncoder(); bmp.Frames.Add(BitmapFrame.Create(opaque));
        using var bitmapBytes = new MemoryStream(); bmp.Save(bitmapBytes);
        data.SetData(System.Windows.DataFormats.Dib, new MemoryStream(bitmapBytes.ToArray()[14..]), false);
        // Keep captures available in local Win+V history while excluding cloud clipboard upload.
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(1)));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
        return data;
    }
    private static void CopyLocal(BitmapSource image)=>System.Windows.Clipboard.SetDataObject(ClipboardData(image),true);
    public void SetStatus(string text)=>_status.Text=text;
    public void SetImage(BitmapSource image)
    {
        SetStatus($"{image.PixelWidth} × {image.PixelHeight} · Local preview");
        _image=image;_ink.Strokes.Clear();_ink.EditingMode=InkCanvasEditingMode.None;_ink.Width=image.PixelWidth;_ink.Height=image.PixelHeight;_ink.Background=new ImageBrush(image) { Stretch=Stretch.Fill };
        _blurs.Clear();
        _selection.Visibility=Visibility.Collapsed;
        _mark=""; _caption.Clear(); _caption.Visibility=Visibility.Collapsed;
        _viewport.Visibility=_expand.Visibility=Visibility.Visible;
        SetZoom(1);_actions.Visibility=Visibility.Visible;
        foreach(var button in _imageButtons)button.IsEnabled=true;
        if(_drawButton is not null)_drawButton.Tag=null;
        _owner?.ShowMarkup(_morph,_expanded);
    }
    internal bool PreviewFits => _viewport.ScrollableWidth < 1 && _viewport.ScrollableHeight < 1 &&
        _imageButtons.All(b => b.IsVisible && b.ActualWidth >= 38 && b.ActualHeight >= 36);
    internal InkCanvas AnnotationCanvas => _ink;
    internal double RevealProgress => _morph.RevealProgress;
    internal void BeginSurfaceRestore() => _suppressDismiss = true;
    internal void EndSurfaceRestore()
    {
        if(!OnScreen)return;
        if (_owner!=null) { _owner.Activate(); _morph.Focus(); }
        else Activate();
        Dispatcher.BeginInvoke(() => _suppressDismiss = false, System.Windows.Threading.DispatcherPriority.Background);
    }
    internal BitmapSource RenderImage()
    {
        CommitCaption();
        if(_image is null)throw new InvalidOperationException("Capture an image first.");
        if(_ink.Strokes.Count==0 && _blurs.Count==0)return _image;
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen()){dc.DrawRectangle(_ink.Background,null,new Rect(0,0,_image.PixelWidth,_image.PixelHeight));_ink.Strokes.Draw(dc);}
        var image=new RenderTargetBitmap(_image.PixelWidth,_image.PixelHeight,96,96,PixelFormats.Pbgra32);image.Render(visual);image.Freeze();return image;
    }
    private int _receipt;
    private async void ReturnAfterReceipt()
    {
        if(_owner==null || !_editing)return;
        var revision=++_receipt;
        await Task.Delay(950);
        if(_owner!=null && _receipt==revision && !_suppressDismiss && !_morph.IsMouseCaptureWithin) Close();
    }

    public async Task<bool> CopyAsync()
    {
        if(_image is null||_copying)return false;_copying=true;
        try { var image=RenderImage();for(var attempt=0;attempt<5;attempt++){try{_copy(image);_copied?.Invoke(image);SetStatus($"Copied · {image.PixelWidth} × {image.PixelHeight} · local only");ReturnAfterReceipt();return true;}catch(System.Runtime.InteropServices.COMException){await Task.Delay(50);}}SetStatus("Clipboard is busy. Your image is still here; choose Copy to retry.");return false; }
        catch(Exception){SetStatus("Could not copy this image. Your preview is still available; try again or save it locally.");return false;}
        finally {_copying=false;}
    }
    internal void ShowCopiedToast()
    {
        if(!OnScreen)return;
        _title.Visibility=Visibility.Hidden;
        CopyNotice.Visibility=Visibility.Visible;
        _toastTimer.Stop();_toastTimer.Start();
    }
    private void CloseCopiedToast()
    {
        _toastTimer.Stop();
        CopyNotice.Visibility=Visibility.Collapsed;
        _title.Visibility=Visibility.Visible;
    }
    private async void Save()
    {
        _suppressDismiss=true;_autoClose.Stop();
        try{var dialog=new Microsoft.Win32.SaveFileDialog { Filter="PNG image|*.png",FileName="Sutra screenshot "+DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")+".png" };if(dialog.ShowDialog((Window?)_owner??this)!=true)return;var image=RenderImage();await Task.Run(()=>{var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var file=File.Create(dialog.FileName);encoder.Save(file);});SetStatus("Saved locally.");ReturnAfterReceipt();}
        catch(Exception){SetStatus("Could not save that file. Choose another location and try again.");}
        finally{_suppressDismiss=false;if(OnScreen&&!_editing&&!_morph.IsMouseOver)_autoClose.Start();}
    }
    public void Present(Rect anchor,Rect area,bool reduced)
    {
        _area=area;
        MinWidth=0;
        MaxWidth=double.PositiveInfinity;
        Width=Math.Min(580,Math.Max(280,area.Width-16));MaxHeight=Math.Max(240,area.Height-16);
        Left=Math.Clamp(anchor.Left+anchor.Width/2-Width/2,area.Left,Math.Max(area.Left,area.Right-Width));Top=area.Top;
        _morph.BeginAnimation(NotificationMorphHost.RevealProgressProperty,null);_morph.RevealProgress=reduced?1:0;
        Show();UpdateLayout();Top=Math.Clamp(anchor.Bottom-2,area.Top,Math.Max(area.Top,area.Bottom-ActualHeight));
        _autoClose.Stop();if(!_editing&&!IsMouseOver)_autoClose.Start();
        if(!reduced){var animation=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(380));animation.Completed+=(_,_)=>{_morph.BeginAnimation(NotificationMorphHost.RevealProgressProperty,null);_morph.RevealProgress=1;};_morph.BeginAnimation(NotificationMorphHost.RevealProgressProperty,animation);}
    }
}
