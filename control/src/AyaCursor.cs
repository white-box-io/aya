using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PcControl;

// Aya's own pointer: a blue arrow with her name that glides to whatever she works on.
// It is only a picture. It never takes clicks or focus, and the user's pointer stays theirs.
public static class AyaCursor
{
    private const int GlideMilliseconds = 180;
    private const int RippleMilliseconds = 260;
    private const int HideAfterMilliseconds = 2500;

    private static readonly object guard = new();
    private static CursorForm? form;

    public static void GlideTo(int x, int y)
    {
        var cursor = Current();
        if (cursor == null) return;
        cursor.BeginInvoke(() => cursor.StartGlide(new Point(x, y)));
        Thread.Sleep(GlideMilliseconds + 20);
    }

    public static void GlideToBox(int[] box)
    {
        if (box[2] > 0 && box[3] > 0) GlideTo(box[0] + box[2] / 2, box[1] + box[3] / 2);
    }

    public static void Press()
    {
        var cursor = Current();
        cursor?.BeginInvoke(cursor.StartRipple);
    }

    private static CursorForm? Current()
    {
        lock (guard)
        {
            if (form != null) return form;
            using var ready = new ManualResetEventSlim(false);
            var thread = new Thread(() =>
            {
                var created = new CursorForm();
                _ = created.Handle;
                form = created;
                ready.Set();
                Application.Run();
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait(TimeSpan.FromSeconds(2));
            return form;
        }
    }

    private sealed class CursorForm : Form
    {
        private const int PictureWidth = 96, PictureHeight = 72, TipX = 24, TipY = 24;
        private static readonly Color Accent = Color.FromArgb(47, 143, 232);

        private readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
        private readonly float scale = GetDpiForSystem() / 96f;
        private PointF position;
        private Point glideFrom, glideTo;
        private long glideStarted, rippleStarted = -RippleMilliseconds, lastUse;

        public CursorForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            // She starts at the top of the main screen, where Aya herself sits.
            var screen = Screen.PrimaryScreen!.Bounds;
            position = new PointF(screen.X + screen.Width / 2f, screen.Y + 40);
            timer.Tick += (_, _) => NextFrame();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int topmost = 0x8, transparent = 0x20, toolWindow = 0x80, layered = 0x80000, noActivate = 0x8000000;
                var parameters = base.CreateParams;
                parameters.ExStyle |= topmost | transparent | toolWindow | layered | noActivate;
                return parameters;
            }
        }

        public void StartGlide(Point target)
        {
            glideFrom = Point.Round(position);
            glideTo = target;
            glideStarted = Environment.TickCount64;
            Wake();
        }

        public void StartRipple()
        {
            rippleStarted = Environment.TickCount64;
            Wake();
        }

        private void Wake()
        {
            lastUse = Environment.TickCount64;
            Draw();
            ShowWindow(Handle, ShowWithoutActivating);
            SetWindowPos(Handle, Topmost, 0, 0, 0, 0, KeepSizePositionAndFocus);
            timer.Start();
        }

        private void NextFrame()
        {
            var now = Environment.TickCount64;
            if (now - lastUse > HideAfterMilliseconds)
            {
                timer.Stop();
                ShowWindow(Handle, HideWindow);
                return;
            }
            var isMoving = now - glideStarted <= GlideMilliseconds + 60;
            var isRippling = now - rippleStarted <= RippleMilliseconds + 60;
            if (!isMoving && !isRippling) return;
            var progress = Math.Clamp((now - glideStarted) / (float)GlideMilliseconds, 0, 1);
            var eased = 1 - MathF.Pow(1 - progress, 3);
            position = new PointF(glideFrom.X + (glideTo.X - glideFrom.X) * eased, glideFrom.Y + (glideTo.Y - glideFrom.Y) * eased);
            Draw();
        }

        private void Draw()
        {
            using var picture = new Bitmap((int)(PictureWidth * scale), (int)(PictureHeight * scale), PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(picture))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.ScaleTransform(scale, scale);
                DrawRipple(graphics);
                DrawArrow(graphics);
                DrawName(graphics);
            }
            var corner = new Point((int)MathF.Round(position.X - TipX * scale), (int)MathF.Round(position.Y - TipY * scale));
            PutOnScreen(picture, corner);
        }

        private void DrawRipple(Graphics graphics)
        {
            var progress = (Environment.TickCount64 - rippleStarted) / (float)RippleMilliseconds;
            if (progress is < 0 or > 1) return;
            var radius = 5 + 16 * progress;
            using var pen = new Pen(Color.FromArgb((int)(200 * (1 - progress)), Accent), 2.5f);
            graphics.DrawEllipse(pen, TipX - radius, TipY - radius, radius * 2, radius * 2);
        }

        private static void DrawArrow(Graphics graphics)
        {
            PointF[] arrow = [new(TipX, TipY), new(TipX + 5.5f, TipY + 18), new(TipX + 9, TipY + 10.5f), new(TipX + 16.5f, TipY + 7.5f)];
            using var fill = new SolidBrush(Accent);
            using var edge = new Pen(Color.White, 2.2f) { LineJoin = LineJoin.Round };
            graphics.DrawPolygon(edge, arrow);
            graphics.FillPolygon(fill, arrow);
        }

        private static void DrawName(Graphics graphics)
        {
            var tag = new RectangleF(TipX + 14, TipY + 18, 36, 20);
            using var shape = new GraphicsPath();
            shape.AddArc(tag.X, tag.Y, tag.Height, tag.Height, 90, 180);
            shape.AddArc(tag.Right - tag.Height, tag.Y, tag.Height, tag.Height, 270, 180);
            shape.CloseFigure();
            using var fill = new SolidBrush(Accent);
            using var font = new Font("Segoe UI Semibold", 12, GraphicsUnit.Pixel);
            using var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            graphics.FillPath(fill, shape);
            graphics.DrawString("Aya", font, Brushes.White, tag, centred);
        }

        private void PutOnScreen(Bitmap picture, Point corner)
        {
            var screen = GetDC(IntPtr.Zero);
            var memory = CreateCompatibleDC(screen);
            var bitmap = picture.GetHbitmap(Color.FromArgb(0));
            var previous = SelectObject(memory, bitmap);
            var size = picture.Size;
            var origin = Point.Empty;
            var blend = new Blend { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref corner, ref size, memory, ref origin, 0, ref blend, UseAlpha);
            SelectObject(memory, previous);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }

        private const int HideWindow = 0, ShowWithoutActivating = 4, UseAlpha = 2;
        private const uint KeepSizePositionAndFocus = 0x13;
        private static readonly IntPtr Topmost = new(-1);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Blend { public byte Operation, Flags, Alpha, Format; }

        [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr context);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr context);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr context);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr context, IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("user32.dll")]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Point corner, ref Size size, IntPtr source,
            ref Point origin, int colorKey, ref Blend blend, int flags);
    }
}
