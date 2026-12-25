using System.Runtime.InteropServices;

namespace PcControl;

// Real mouse input through SendInput, in physical screen pixels (the host is per-monitor DPI aware).
// SendInput marks every event as injected, so Aya's "move the mouse to take over" watch ignores it.
public static class MouseInput
{
    public static void MoveTo(int x, int y)
    {
        Send(AbsoluteMove(x, y));
    }

    public static void Click(int x, int y, string button, int count)
    {
        var (down, up) = ButtonFlags(button);
        MoveTo(x, y);
        for (var press = 0; press < count; press++)
        {
            Send(Button(down));
            Send(Button(up));
        }
    }

    public static void Drag(int fromX, int fromY, int toX, int toY, string button)
    {
        var (down, up) = ButtonFlags(button);
        MoveTo(fromX, fromY);
        Send(Button(down));
        const int steps = 12;
        for (var step = 1; step <= steps; step++)
        {
            MoveTo(fromX + (toX - fromX) * step / steps, fromY + (toY - fromY) * step / steps);
            Thread.Sleep(8);
        }
        Send(Button(up));
    }

    // Positive notches scroll up (or right), negative down (or left).
    public static void Scroll(int x, int y, int notches, bool horizontal)
    {
        MoveTo(x, y);
        var input = Button(horizontal ? HorizontalWheel : Wheel);
        input.Mouse.MouseData = notches * WheelDelta;
        Send(input);
    }

    private static (uint down, uint up) ButtonFlags(string button) => button.ToLowerInvariant() switch
    {
        "left" => (LeftDown, LeftUp),
        "right" => (RightDown, RightUp),
        "middle" => (MiddleDown, MiddleUp),
        _ => throw new ArgumentException($"Unknown mouse button '{button}'. Use left, right or middle.")
    };

    private static NativeInput AbsoluteMove(int x, int y)
    {
        var left = GetSystemMetrics(VirtualScreenLeft);
        var top = GetSystemMetrics(VirtualScreenTop);
        var width = Math.Max(1, GetSystemMetrics(VirtualScreenWidth) - 1);
        var height = Math.Max(1, GetSystemMetrics(VirtualScreenHeight) - 1);
        var input = Button(Move | Absolute | VirtualDesk);
        input.Mouse.X = (int)Math.Round((x - left) * 65535.0 / width);
        input.Mouse.Y = (int)Math.Round((y - top) * 65535.0 / height);
        return input;
    }

    private static NativeInput Button(uint flags) => new() { Type = MouseInputType, Mouse = new NativeMouse { Flags = flags } };

    private static void Send(NativeInput input)
    {
        if (SendInput(1, new[] { input }, Marshal.SizeOf<NativeInput>()) != 1)
            throw new InvalidOperationException("Windows blocked the mouse input (an admin window may be in front).");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMouse
    {
        public int X, Y, MouseData;
        public uint Flags, Time;
        public IntPtr ExtraInfo;
    }

    // MOUSEINPUT is the largest member of the INPUT union, so this matches its size (40 bytes on x64).
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        public uint Type;
        public NativeMouse Mouse;
    }

    private const uint MouseInputType = 0;
    private const uint Move = 0x0001, LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010;
    private const uint MiddleDown = 0x0020, MiddleUp = 0x0040, Wheel = 0x0800, HorizontalWheel = 0x1000;
    private const uint VirtualDesk = 0x4000, Absolute = 0x8000;
    private const int WheelDelta = 120;
    private const int VirtualScreenLeft = 76, VirtualScreenTop = 77, VirtualScreenWidth = 78, VirtualScreenHeight = 79;

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, NativeInput[] inputs, int size);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
