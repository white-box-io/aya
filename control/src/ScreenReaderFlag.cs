using System.Runtime.InteropServices;

namespace PcControl;

// Chrome, Edge, VS Code and other Chromium/Electron apps only build their full UI Automation tree
// (links, inputs, editor lines) when Windows says a screen reader is running. The host turns that flag
// on while it serves and puts it back on exit. If it was already on, it is left alone.
public static class ScreenReaderFlag
{
    private static bool turnedOnByUs;

    public static void TurnOnWhileRunning()
    {
        var isOn = false;
        SystemParametersInfo(GetScreenReader, 0, ref isOn, 0);
        if (isOn) return;
        var unused = false;
        SystemParametersInfo(SetScreenReader, 1, ref unused, SendChange);
        turnedOnByUs = true;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => TurnOff();
        Console.CancelKeyPress += (_, _) => TurnOff();
    }

    public static void TurnOff()
    {
        if (!turnedOnByUs) return;
        var unused = false;
        SystemParametersInfo(SetScreenReader, 0, ref unused, SendChange);
        turnedOnByUs = false;
    }

    private const uint GetScreenReader = 0x0046, SetScreenReader = 0x0047, SendChange = 0x0002;

    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint parameter, ref bool value, uint flags);
}
