using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PcControl;

// Guide mode: a glowing box around the thing the user should press, with a short tip and an arrow.
// The overlay never takes focus or clicks, so the user does the step themselves.
// One overlay at a time; a new highlight replaces the old one.
public static class GuideOverlay
{
    private static readonly object guard = new();
    private static OverlayForm? current;

    public static void Show(Rectangle target, string tip, int seconds)
    {
        Clear();
        var ready = new ManualResetEventSlim(false);
        StartThread(target, tip, seconds, ready);
        ready.Wait(TimeSpan.FromSeconds(2));
    }

    public static void ShowUntilDone(Rectangle target, string tip, int seconds)
    {
        using var ready = new ManualResetEventSlim(false);
        StartThread(target, tip, seconds, ready).Join();
    }

    private static Thread StartThread(Rectangle target, string tip, int seconds, ManualResetEventSlim ready)
    {
        var thread = new Thread(() =>
        {
            var form = new OverlayForm(target, tip);
            lock (guard) current = form;
            var closeAt = DateTime.UtcNow.AddSeconds(Math.Max(1, seconds));
            using var timer = new System.Windows.Forms.Timer { Interval = 40 };
            timer.Tick += (_, _) =>
            {
                if (DateTime.UtcNow > closeAt || IsClicked(target)) form.Close();
            };
            timer.Start();
            form.Shown += (_, _) => ready.Set();
            Application.Run(form);
            lock (guard) if (current == form) current = null;
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return thread;
    }

    // The box lets clicks through, so it watches the button itself.
    private static bool IsClicked(Rectangle target) =>
        Control.MouseButtons == MouseButtons.Left && target.Contains(Cursor.Position);

    public static void Clear()
    {
        OverlayForm? form;
        lock (guard) form = current;
        if (form == null || form.IsDisposed) return;
        try
        {
            form.Invoke(form.Close);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private sealed class OverlayForm : Form
    {
        private static readonly Color SeeThrough = Color.Magenta;
        private static readonly Color Accent = Color.FromArgb(47, 143, 232);
        private static readonly Color TipBackground = Color.FromArgb(19, 35, 63);
        private const int RingPadding = 6, Border = 4, TipGap = 22;

        private readonly Rectangle target;
        private readonly string tip;

        public OverlayForm(Rectangle screenTarget, string tip)
        {
            this.tip = tip;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = SeeThrough;
            TransparencyKey = SeeThrough;
            Bounds = SystemInformation.VirtualScreen;
            target = new Rectangle(screenTarget.X - Bounds.X, screenTarget.Y - Bounds.Y, screenTarget.Width, screenTarget.Height);
            DoubleBuffered = true;
        }

        // Click-through, never activated, not in Alt+Tab.
        protected override CreateParams CreateParams
        {
            get
            {
                const int transparent = 0x20, toolWindow = 0x80, noActivate = 0x8000000, topmost = 0x8;
                var parameters = base.CreateParams;
                parameters.ExStyle |= transparent | toolWindow | noActivate | topmost;
                return parameters;
            }
        }

        protected override bool ShowWithoutActivation => true;

        protected override void OnPaint(PaintEventArgs paint)
        {
            var graphics = paint.Graphics;
            graphics.SmoothingMode = SmoothingMode.None;
            var ring = Rectangle.Inflate(target, RingPadding, RingPadding);
            using (var glow = new Pen(Color.FromArgb(160, 208, 250), Border + 4)) graphics.DrawRectangle(glow, Rectangle.Inflate(ring, 3, 3));
            using (var pen = new Pen(Accent, Border)) graphics.DrawRectangle(pen, ring);
            if (string.IsNullOrWhiteSpace(tip)) return;

            using var font = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
            var textSize = Size.Ceiling(graphics.MeasureString(tip, font, 420));
            var tipSize = new Size(textSize.Width + 24, textSize.Height + 16);
            var below = ring.Bottom + TipGap + tipSize.Height < ClientSize.Height;
            var tipX = Math.Clamp(ring.X, 8, Math.Max(8, ClientSize.Width - tipSize.Width - 8));
            var tipY = below ? ring.Bottom + TipGap : ring.Top - TipGap - tipSize.Height;
            var tipBox = new Rectangle(new Point(tipX, tipY), tipSize);

            var arrowX = Math.Clamp(ring.X + ring.Width / 2, tipBox.Left + 14, tipBox.Right - 14);
            var arrowTip = new Point(arrowX, below ? ring.Bottom + 4 : ring.Top - 4);
            var arrowBase = below ? tipBox.Top : tipBox.Bottom;
            using (var arrowBrush = new SolidBrush(Accent))
                graphics.FillPolygon(arrowBrush, new[] { arrowTip, new Point(arrowX - 10, arrowBase), new Point(arrowX + 10, arrowBase) });
            using (var background = new SolidBrush(TipBackground)) graphics.FillRectangle(background, tipBox);
            using (var edge = new Pen(Accent, 2)) graphics.DrawRectangle(edge, tipBox);
            using var textBrush = new SolidBrush(Color.White);
            graphics.DrawString(tip, font, textBrush, new RectangleF(tipBox.X + 12, tipBox.Y + 8, textSize.Width, textSize.Height));
        }
    }
}
