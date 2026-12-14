using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SystemTracker.Infrastructure;

public static class WindowShot
{
    public static void Attach(Window window) =>
        window.PreviewKeyDown += (_, e) => { if (e.Key == Key.F12) { Save(window); e.Handled = true; } };

    private static void Save(Window window)
    {
        try
        {
            if (window.Content is not FrameworkElement root) return;
            var dpi = VisualTreeHelper.GetDpi(window);
            int w = (int)(root.ActualWidth * dpi.DpiScaleX), h = (int)(root.ActualHeight * dpi.DpiScaleY);
            var bmp = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen())
                dc.DrawRectangle(window.Background ?? Brushes.Black, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            bmp.Render(back);
            bmp.Render(root);
            var dir = Path.Combine(AppContext.BaseDirectory, "Снимки экрана");
            Directory.CreateDirectory(dir);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(dir, $"окно_{DateTime.Now:HHmmss_fff}.png"));
            enc.Save(fs);
        }
        catch (Exception ex) { Log.Error("Screenshot", ex); }
    }
}
