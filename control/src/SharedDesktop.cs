using System.Runtime.InteropServices;

namespace PcControl;

// The user and Aya share one mouse and one keyboard. Aya waits for a pause, takes her turn, and leaves
// things as they were: the pointer goes back, and so does the user's window if she had to cover it.
public class SharedDesktop
{
    private const int MousePauseMilliseconds = 600;
    private const int KeyboardPauseMilliseconds = 1000;
    private const int LongestWaitMilliseconds = 20000;
    private const int LongestWaitForPointer = 1500;
    private const int SettleMilliseconds = 120;
    // Input sent by Aya also counts as "last input" in Windows, a moment after she sent it.
    private const int OwnInputDelayMilliseconds = 50;

    private readonly NotchLink notchLink;
    private uint lastOwnInput;
    private IntPtr workWindow;
    private IntPtr userWindow;
    private IntPtr frontBeforePress;
    private uint inputBeforePress;
    private HashSet<IntPtr> windowsBeforeAction = [];

    public SharedDesktop(NotchLink notchLink)
    {
        this.notchLink = notchLink;
    }

    public void UseMouse(Action action, bool putPointerBack = true)
    {
        WaitForPause(MousePauseMilliseconds);
        GetCursorPos(out var pointer);
        Act(action);
        Settle();
        if (!putPointerBack || UserActedSinceAya()) return;
        MouseInput.MoveTo(pointer.X, pointer.Y);
        lastOwnInput = Now();
    }

    // For clicks that go straight to the app and need neither mouse nor keyboard.
    public void WithoutInput(Action action)
    {
        windowsBeforeAction = VisibleWindows();
        var front = GetForegroundWindow();
        var inputBefore = LastInput();
        action();
        Settle();
        (frontBeforePress, inputBeforePress) = (front, inputBefore);
        NoticeTakenFront();
    }

    // Some apps come to the front when pressed from outside, a moment later. The user gets their window back at the end.
    private void NoticeTakenFront()
    {
        var front = GetForegroundWindow();
        var isTaken = frontBeforePress != IntPtr.Zero && front != frontBeforePress && windowsBeforeAction.Contains(front);
        if (!isTaken || userWindow != IntPtr.Zero || LastInput() != inputBeforePress) return;
        (userWindow, workWindow) = (frontBeforePress, front);
    }

    public void UseKeyboard(Action action)
    {
        var userActed = UserActedSinceAya();
        WaitForPause(userActed ? KeyboardPauseMilliseconds : 0);
        ReturnToWorkWindow(userActed);
        Act(action);
        workWindow = GetForegroundWindow();
    }

    public void BringToFront(IntPtr window, string title)
    {
        WaitForPause(KeyboardPauseMilliseconds);
        windowsBeforeAction = VisibleWindows();
        if (!Activate(window)) throw new InvalidOperationException($"'{title}' could not be brought to the front. Nothing was typed or clicked.");
        workWindow = window;
        (userWindow, frontBeforePress) = (IntPtr.Zero, IntPtr.Zero);
        lastOwnInput = Now();
    }

    // For a real click on a window that something covers. The user's window comes back at the end of the run.
    public void Uncover(IntPtr window)
    {
        WaitForPause(MousePauseMilliseconds);
        var front = GetForegroundWindow();
        if (!Activate(window)) throw new InvalidOperationException("Another window covers this one and Aya could not bring it to the front. Nothing was clicked.");
        workWindow = window;
        if (front != window) userWindow = front;
        lastOwnInput = Now();
    }

    // A minimized window has nothing to read. It reopens without taking the keyboard from the user.
    public static void Unminimize(IntPtr window)
    {
        if (!IsIconic(window)) return;
        ShowWindow(window, ShowWithoutActivating);
        Thread.Sleep(ReopenMilliseconds);
    }

    // A started program picks its own window, so the next action takes whatever is in front.
    public void ForgetWorkWindow() => (workWindow, frontBeforePress) = (IntPtr.Zero, IntPtr.Zero);

    // Only when Aya had to take the front back from the user.
    public void GiveWindowBack()
    {
        if (frontBeforePress != IntPtr.Zero)
        {
            Thread.Sleep(SettleMilliseconds);
            NoticeTakenFront();
            frontBeforePress = IntPtr.Zero;
        }
        var isStillCovered = userWindow != IntPtr.Zero && GetForegroundWindow() == workWindow;
        if (isStillCovered) Activate(userWindow);
        userWindow = IntPtr.Zero;
    }

    public static string FrontTitle() => TitleOf(GetForegroundWindow());

    public static string TitleOf(IntPtr window)
    {
        var title = new System.Text.StringBuilder(400);
        GetWindowText(window, title, title.Capacity);
        return title.ToString();
    }

    private void Act(Action action)
    {
        windowsBeforeAction = VisibleWindows();
        try
        {
            action();
        }
        finally
        {
            lastOwnInput = Now();
        }
    }

    private void Settle()
    {
        Thread.Sleep(SettleMilliseconds);
        workWindow = GetForegroundWindow();
    }

    private void WaitForPause(int pauseMilliseconds)
    {
        var started = Now();
        var isTold = false;
        var lastInput = LastInput();
        var lastKeyPress = lastInput;
        GetCursorPos(out var pointer);
        while (IsUserBusy(pauseMilliseconds))
        {
            var waited = Now() - started;
            // Only typing or a held button really clashes. A pointer that keeps moving holds her up for a moment at most.
            if (waited > LongestWaitForPointer && !IsHoldingSomething() && Now() - lastKeyPress > pauseMilliseconds) return;
            if (waited > LongestWaitMilliseconds)
                throw new InvalidOperationException("The user is using the mouse or keyboard, so nothing was done. Use pc.invoke and pc.setValue, which need neither, or try again.");
            if (!isTold && waited > 400)
            {
                notchLink.Step("Waiting for you");
                isTold = true;
            }
            notchLink.Wait(50);
            GetCursorPos(out var newPointer);
            var hasPointerMoved = newPointer.X != pointer.X || newPointer.Y != pointer.Y;
            if (LastInput() != lastInput && !hasPointerMoved) lastKeyPress = LastInput();
            (lastInput, pointer) = (LastInput(), newPointer);
        }
    }

    private bool IsUserBusy(int pauseMilliseconds) =>
        IsHoldingSomething() || (UserActedSinceAya() && Now() - LastInput() < pauseMilliseconds);

    private bool UserActedSinceAya() => (int)(LastInput() - lastOwnInput) > OwnInputDelayMilliseconds;

    // A held mouse button is a drag; a held Ctrl, Shift, Alt or Win would change what Aya types.
    private static bool IsHoldingSomething() => HeldKeys.Any(key => (GetAsyncKeyState(key) & 0x8000) != 0);

    private void ReturnToWorkWindow(bool userActed)
    {
        var front = GetForegroundWindow();
        if (workWindow == IntPtr.Zero || front == workWindow || !userActed || !IsWindow(workWindow)) return;
        // A window that opened since her last action, or a dialog of her window, is part of her work.
        var isOwnDialog = GetAncestor(front, RootOwner) == workWindow;
        if (isOwnDialog || !windowsBeforeAction.Contains(front)) return;
        if (!Activate(workWindow)) throw new InvalidOperationException("The user switched to another window and Aya could not go back to hers. Nothing was typed.");
        userWindow = front;
    }

    private static bool Activate(IntPtr window)
    {
        if (IsIconic(window)) ShowWindow(window, Restore);
        if (IsInFront(window, 50)) return true;
        SetForegroundWindow(window);
        if (IsInFront(window, 250)) return true;
        // Windows refuses this to a program in the background, unless it shares input with the one in front.
        var frontThread = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
        var ownThread = GetCurrentThreadId();
        AttachThreadInput(ownThread, frontThread, true);
        BringWindowToTop(window);
        SetForegroundWindow(window);
        AttachThreadInput(ownThread, frontThread, false);
        return IsInFront(window, 700);
    }

    private static bool IsInFront(IntPtr window, int milliseconds)
    {
        var started = Now();
        while (GetForegroundWindow() != window || IsIconic(window))
        {
            if (Now() - started > milliseconds) return false;
            Thread.Sleep(15);
        }
        return true;
    }

    private static HashSet<IntPtr> VisibleWindows()
    {
        var windows = new HashSet<IntPtr>();
        EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window)) windows.Add(window);
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    private static uint Now() => GetTickCount();

    private static uint LastInput()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        GetLastInputInfo(ref info);
        return info.Time;
    }

    // Left, right and middle mouse button, Shift, Ctrl, Alt, both Windows keys.
    private static readonly int[] HeldKeys = [0x01, 0x02, 0x04, 0x10, 0x11, 0x12, 0x5B, 0x5C];
    private const uint RootOwner = 3;
    private const int Restore = 9, ShowWithoutActivating = 4;
    private const int ReopenMilliseconds = 600;

    [StructLayout(LayoutKind.Sequential)]
    private struct Pointer { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size, Time; }

    private delegate bool WindowVisitor(IntPtr window, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder title, int size);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pointer pointer);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint which);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visitor, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern uint GetTickCount();
}
