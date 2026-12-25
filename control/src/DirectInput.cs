using System.Runtime.InteropServices;
using System.Text;

namespace PcControl;

// Clicks and typing sent straight to the page of a Chromium app (Chrome, Edge, VS Code, Slack and so on),
// also while another window is in front. The user's pointer, keyboard and window are not used.
// Other apps ignore or misread such messages, so for them every method answers false.
public class DirectInput
{
    private const string PageClass = "Chrome_RenderWidgetHostHWND";
    private IntPtr focusedPage;

    // The window Aya last looked at. Its pixels are meant even when something covers them.
    public IntPtr Window { get; private set; }

    public void LookAt(IntPtr window)
    {
        if (window != Window) focusedPage = IntPtr.Zero;
        Window = window;
    }

    // After real keys or a real click the focus may be anywhere, such as the address bar.
    public void ForgetFocus() => focusedPage = IntPtr.Zero;

    public bool HasFocusedPage => focusedPage != IntPtr.Zero && IsWindowVisible(focusedPage);

    public bool Click(int x, int y, string button, int count)
    {
        var page = PageAt(x, y);
        if (page == IntPtr.Zero) return false;
        var (down, up, second, held) = button.ToLowerInvariant() switch
        {
            "left" => (0x0201u, 0x0202u, 0x0203u, 0x01),
            "right" => (0x0204u, 0x0205u, 0x0206u, 0x02),
            "middle" => (0x0207u, 0x0208u, 0x0209u, 0x10),
            _ => throw new ArgumentException($"Unknown mouse button '{button}'. Use left, right or middle.")
        };
        var place = PlaceInside(page, x, y);
        if (!PostMessage(page, MouseMove, 0, place)) return false;
        for (var press = 0; press < count; press++)
        {
            PostMessage(page, press == 0 ? down : second, held, place);
            PostMessage(page, up, 0, place);
        }
        focusedPage = page;
        return true;
    }

    public bool Scroll(int x, int y, int notches, bool horizontal)
    {
        var page = PageAt(x, y);
        var place = Pack(x, y);
        return page != IntPtr.Zero && PostMessage(page, horizontal ? HorizontalWheel : Wheel, (nint)((notches * 120) << 16), place);
    }

    public bool Type(string text)
    {
        if (!HasFocusedPage) return false;
        foreach (var letter in text.Replace("\r\n", "\n"))
        {
            if (letter == '\n') PressKey(0x0D);
            else PostMessage(focusedPage, Character, letter, 1);
        }
        return true;
    }

    // Keys that mean something inside a page. Others, such as volume or F5, belong to Windows or the app.
    private static bool IsPageKey(int key) => key is 0x08 or 0x09 or 0x0D or 0x1B or 0x2E or (>= 0x20 and <= 0x28);

    public bool PressKey(int virtualKey)
    {
        if (!HasFocusedPage || !IsPageKey(virtualKey)) return false;
        var scanCode = (nint)MapVirtualKey((uint)virtualKey, 0) << 16;
        var extended = virtualKey is >= 0x21 and <= 0x2E ? 1 << 24 : 0;
        PostMessage(focusedPage, KeyDown, virtualKey, 1 | scanCode | extended);
        if (virtualKey is 0x0D or 0x08 or 0x09 or 0x1B or 0x20) PostMessage(focusedPage, Character, virtualKey, 1 | scanCode);
        PostMessage(focusedPage, KeyUp, virtualKey, unchecked((nint)0xC0000001) | scanCode | extended);
        return true;
    }

    // True when another program's window lies over this pixel of the window Aya works in.
    public bool IsCovered(int x, int y)
    {
        if (Window == IntPtr.Zero || !Contains(Window, x, y)) return false;
        return !IsSameProgram(WindowFromPoint(new Pixel { X = x, Y = y }), Window);
    }

    public bool IsMiddleCovered() =>
        GetWindowRect(Window, out var box) && IsCovered((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);

    public static bool IsBrowserLike(IntPtr window) => ClassOf(window).StartsWith("Chrome_WidgetWin");

    private IntPtr PageAt(int x, int y)
    {
        var onTop = GetAncestor(WindowFromPoint(new Pixel { X = x, Y = y }), Root);
        var isMeant = Window != IntPtr.Zero && Contains(Window, x, y) && !IsSameProgram(onTop, Window);
        var owner = isMeant ? Window : onTop;
        var best = IntPtr.Zero;
        var smallest = long.MaxValue;
        EnumChildWindows(owner, (child, _) =>
        {
            if (!IsWindowVisible(child) || ClassOf(child) != PageClass || !Contains(child, x, y)) return true;
            GetWindowRect(child, out var box);
            var area = (long)(box.Right - box.Left) * (box.Bottom - box.Top);
            if (area < smallest) (best, smallest) = (child, area);
            return true;
        }, IntPtr.Zero);
        return best;
    }

    private static bool Contains(IntPtr window, int x, int y) =>
        GetWindowRect(window, out var box) && x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom;

    private static bool IsSameProgram(IntPtr first, IntPtr second)
    {
        GetWindowThreadProcessId(first, out var firstProgram);
        GetWindowThreadProcessId(second, out var secondProgram);
        return firstProgram == secondProgram;
    }

    private static nint PlaceInside(IntPtr window, int x, int y)
    {
        var pixel = new Pixel { X = x, Y = y };
        ScreenToClient(window, ref pixel);
        return Pack(pixel.X, pixel.Y);
    }

    private static nint Pack(int x, int y) => (y << 16) | (x & 0xFFFF);

    private static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(100);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    private const uint MouseMove = 0x0200, Wheel = 0x020A, HorizontalWheel = 0x020E, KeyDown = 0x0100, KeyUp = 0x0101, Character = 0x0102;
    private const uint Root = 2;

    [StructLayout(LayoutKind.Sequential)] private struct Pixel { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Edges { public int Left, Top, Right, Bottom; }
    private delegate bool WindowVisitor(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, nint first, nint second);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Pixel pixel);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint which);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, WindowVisitor visitor, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Edges box);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref Pixel pixel);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint program);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint kind);
}
