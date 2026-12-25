using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PcControl;

public record ShotOptions(int MaxSide = 1600, string Format = "png", int JpegQuality = 80, int MaxBytes = 1_000_000);

public record ShotResult(
    string Path, string Target, string Method, string Format,
    int Width, int Height, int OriginalWidth, int OriginalHeight, long Bytes, long Milliseconds);

// Pictures of one window (PrintWindow, so windows on top of it are not in the picture) or of the whole
// desktop. Kept for the rare moments when the UI tree is not enough, like checking a layout by eye.
public static class ScreenShot
{
    public static string DefaultFolder => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aya-shots");

    private static readonly TimeSpan KeepShotsFor = TimeSpan.FromMinutes(10);

    public static ShotResult CaptureWindow(IntPtr windowHandle, string title, string? outputPath, ShotOptions options)
    {
        var timer = Stopwatch.StartNew();
        if (IsIconic(windowHandle)) throw new InvalidOperationException($"'{title}' is minimized. Call pc.focus with its title first: that opens it.");
        var (bitmap, method) = WithPhysicalPixels(() => GrabWindow(windowHandle));
        using (bitmap) return Save(bitmap, title, method, outputPath, options, timer);
    }

    // The window's pixels in memory, with where they sit on screen, for OCR. Nothing is saved.
    public static (Bitmap bitmap, Rectangle screenBounds) GrabWindowPixels(IntPtr windowHandle, string title)
    {
        if (IsIconic(windowHandle)) throw new InvalidOperationException($"'{title}' is minimized. Call pc.focus with its title first: that opens it.");
        return WithPhysicalPixels(() => (GrabWindow(windowHandle).bitmap, VisibleBounds(windowHandle)));
    }

    public static ShotResult CaptureScreen(string? outputPath, ShotOptions options)
    {
        var timer = Stopwatch.StartNew();
        var bitmap = WithPhysicalPixels(() =>
        {
            var bounds = new Rectangle(
                GetSystemMetrics(VirtualScreenLeft), GetSystemMetrics(VirtualScreenTop),
                GetSystemMetrics(VirtualScreenWidth), GetSystemMetrics(VirtualScreenHeight));
            return CopyScreenArea(bounds);
        });
        using (bitmap) return Save(bitmap, "screen", "screen", outputPath, options, timer);
    }

    private static (Bitmap bitmap, string method) GrabWindow(IntPtr windowHandle)
    {
        var visible = VisibleBounds(windowHandle);
        if (!GetWindowRect(windowHandle, out var outer)) throw new InvalidOperationException("Could not read the window position.");
        var outerBounds = Rectangle.FromLTRB(outer.Left, outer.Top, outer.Right, outer.Bottom);
        if (visible.Width <= 0 || visible.Height <= 0) throw new InvalidOperationException("The window has no size.");

        using var full = new Bitmap(outerBounds.Width, outerBounds.Height, PixelFormat.Format32bppArgb);
        bool printed;
        using (var graphics = Graphics.FromImage(full))
        {
            var deviceContext = graphics.GetHdc();
            printed = PrintWindow(windowHandle, deviceContext, PrintWindowRenderFullContent);
            graphics.ReleaseHdc(deviceContext);
        }

        // The outer rectangle includes invisible resize borders; keep only what the user sees.
        var crop = new Rectangle(visible.X - outerBounds.X, visible.Y - outerBounds.Y, visible.Width, visible.Height);
        crop.Intersect(new Rectangle(0, 0, full.Width, full.Height));
        var cropped = full.Clone(crop, PixelFormat.Format32bppArgb);
        if (printed && !LooksBlank(cropped)) return (cropped, "window");

        // Some GPU-drawn windows print as black. Fall back to the screen pixels, which can include
        // anything covering the window, so the result says which method was used.
        cropped.Dispose();
        return (CopyScreenArea(visible), "screen-area");
    }

    private static Bitmap CopyScreenArea(Rectangle bounds)
    {
        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
        return bitmap;
    }

    private static Rectangle VisibleBounds(IntPtr windowHandle)
    {
        if (DwmGetWindowAttribute(windowHandle, ExtendedFrameBounds, out var frame, Marshal.SizeOf<NativeRect>()) == 0)
            return Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);
        GetWindowRect(windowHandle, out var outer);
        return Rectangle.FromLTRB(outer.Left, outer.Top, outer.Right, outer.Bottom);
    }

    // Samples a grid of pixels; a picture that is one flat color everywhere is treated as a failed print.
    private static bool LooksBlank(Bitmap bitmap)
    {
        var first = bitmap.GetPixel(0, 0).ToArgb();
        for (var row = 1; row <= 12; row++)
        for (var column = 1; column <= 12; column++)
        {
            var x = bitmap.Width * column / 13;
            var y = bitmap.Height * row / 13;
            if (bitmap.GetPixel(x, y).ToArgb() != first) return false;
        }
        return true;
    }

    private static ShotResult Save(Bitmap source, string target, string method, string? outputPath, ShotOptions options, Stopwatch timer)
    {
        using var scaled = ScaleDown(source, options.MaxSide);
        var format = options.Format.Equals("jpeg", StringComparison.OrdinalIgnoreCase) || options.Format.Equals("jpg", StringComparison.OrdinalIgnoreCase)
            ? "jpeg" : "png";
        var bytes = Encode(scaled, format, options.JpegQuality);
        if (format == "png" && bytes.Length > options.MaxBytes)
        {
            format = "jpeg";
            bytes = Encode(scaled, format, options.JpegQuality);
        }

        var path = outputPath ?? NewShotPath(format);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        File.WriteAllBytes(path, bytes);
        return new ShotResult(path, target, method, format, scaled.Width, scaled.Height, source.Width, source.Height,
            bytes.Length, timer.ElapsedMilliseconds);
    }

    private static Bitmap ScaleDown(Bitmap source, int maxSide)
    {
        var longest = Math.Max(source.Width, source.Height);
        if (maxSide <= 0 || longest <= maxSide) return new Bitmap(source);
        var ratio = (double)maxSide / longest;
        var width = Math.Max(1, (int)Math.Round(source.Width * ratio));
        var height = Math.Max(1, (int)Math.Round(source.Height * ratio));
        var scaled = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(scaled);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, 0, 0, width, height);
        return scaled;
    }

    private static byte[] Encode(Bitmap bitmap, string format, int jpegQuality)
    {
        using var stream = new MemoryStream();
        if (format == "png")
        {
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
        var jpegEncoder = ImageCodecInfo.GetImageEncoders().First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(Encoder.Quality, (long)Math.Clamp(jpegQuality, 30, 95));
        using var opaque = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(opaque)) graphics.DrawImage(bitmap, 0, 0, bitmap.Width, bitmap.Height);
        opaque.Save(stream, jpegEncoder, parameters);
        return stream.ToArray();
    }

    // Shots go to a temp folder and anything older than ten minutes is removed on the next capture.
    private static string NewShotPath(string format)
    {
        Directory.CreateDirectory(DefaultFolder);
        foreach (var oldFile in Directory.GetFiles(DefaultFolder))
        {
            try
            {
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(oldFile) > KeepShotsFor) File.Delete(oldFile);
            }
            catch (IOException)
            {
            }
        }
        var extension = format == "jpeg" ? "jpg" : "png";
        return System.IO.Path.Combine(DefaultFolder, $"shot-{DateTime.Now:HHmmss-fff}.{extension}");
    }

    // The whole host works in physical pixels, so UIA boxes, OCR boxes and mouse clicks agree on scaled displays.
    public static void UsePhysicalPixels() => SetProcessDpiAwarenessContext(PerMonitorAwareV2);

    // Window and screen sizes in real pixels on scaled displays, for this thread only, so the rest of
    // the host (UIA clicks) keeps its current DPI behavior.
    private static T WithPhysicalPixels<T>(Func<T> capture)
    {
        var previous = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        try
        {
            return capture();
        }
        finally
        {
            if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    private const uint PrintWindowRenderFullContent = 2;
    private const int ExtendedFrameBounds = 9;
    private const int VirtualScreenLeft = 76, VirtualScreenTop = 77, VirtualScreenWidth = 78, VirtualScreenHeight = 79;
    private static readonly IntPtr PerMonitorAwareV2 = new(-4);

    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr windowHandle, IntPtr deviceContext, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr windowHandle, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr windowHandle);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr windowHandle, int attribute, out NativeRect value, int size);
}
