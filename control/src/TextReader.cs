using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace PcControl;

// Box = [x, y, width, height] in physical screen pixels, ready for pc.click.
public record TextLine(string Text, int[] Box, List<TextWord> Words);

public record TextWord(string Text, int[] Box);

// Reads the text that is drawn as pixels (games, canvas apps, video, remote desktops, images) with the
// built-in Windows OCR. Runs on the device, nothing leaves the PC, and the picture is never saved.
public static class TextReader
{
    private static readonly Lazy<OcrEngine> engine = new(() =>
        OcrEngine.TryCreateFromUserProfileLanguages()
        ?? throw new InvalidOperationException("Windows OCR has no language installed. Add one in Settings > Language."));

    public static List<TextLine> ReadWindow(IntPtr windowHandle, string title)
    {
        var (bitmap, screenBounds) = ScreenShot.GrabWindowPixels(windowHandle, title);
        using (bitmap)
        {
            var result = engine.Value.RecognizeAsync(ToSoftwareBitmap(bitmap)).AsTask().GetAwaiter().GetResult();
            return result.Lines.Select(line => ToTextLine(line, screenBounds.Location)).ToList();
        }
    }

    private static TextLine ToTextLine(OcrLine line, Point origin)
    {
        var words = line.Words.Select(word => new TextWord(word.Text, ToScreenBox(word.BoundingRect, origin))).ToList();
        var left = words.Min(word => word.Box[0]);
        var top = words.Min(word => word.Box[1]);
        var right = words.Max(word => word.Box[0] + word.Box[2]);
        var bottom = words.Max(word => word.Box[1] + word.Box[3]);
        return new TextLine(line.Text, new[] { left, top, right - left, bottom - top }, words);
    }

    private static int[] ToScreenBox(Windows.Foundation.Rect rect, Point origin) => new[]
    {
        origin.X + (int)rect.X, origin.Y + (int)rect.Y, (int)Math.Ceiling(rect.Width), (int)Math.Ceiling(rect.Height)
    };

    private static SoftwareBitmap ToSoftwareBitmap(Bitmap bitmap)
    {
        var area = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * data.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            var tightRows = data.Stride == bitmap.Width * 4 ? bytes : RemoveRowPadding(bytes, data.Stride, bitmap.Width, bitmap.Height);
            return SoftwareBitmap.CreateCopyFromBuffer(tightRows.AsBuffer(), BitmapPixelFormat.Bgra8, bitmap.Width, bitmap.Height);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static byte[] RemoveRowPadding(byte[] bytes, int stride, int width, int height)
    {
        var rowBytes = width * 4;
        var tight = new byte[rowBytes * height];
        for (var row = 0; row < height; row++) Buffer.BlockCopy(bytes, row * stride, tight, row * rowBytes, rowBytes);
        return tight;
    }
}
