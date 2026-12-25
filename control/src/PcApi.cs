using System.Diagnostics;
using System.Text.Json;
using FlaUI.Core;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace PcControl;

public class PcApi
{
    private readonly ScreenMap screenMap = new();
    private readonly NotchLink notchLink;
    private static readonly JsonSerializerOptions jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public PcApi(NotchLink notchLink)
    {
        this.notchLink = notchLink;
    }

    public string Windows() => JsonSerializer.Serialize(screenMap.WindowTitles(), jsonOptions);

    public string Map(string windowTitle, int maxEntries)
    {
        notchLink.Step($"Reading {windowTitle}");
        return JsonSerializer.Serialize(screenMap.MapWindow(windowTitle, maxEntries), jsonOptions);
    }

    public string Diff(string windowTitle, int maxEntries)
    {
        return JsonSerializer.Serialize(screenMap.DiffWindow(windowTitle, maxEntries), jsonOptions);
    }

    public string WaitForChange(string windowTitle, int timeoutMilliseconds, int maxEntries)
    {
        notchLink.Step($"Watching {windowTitle}");
        var difference = screenMap.WaitForChange(windowTitle, timeoutMilliseconds, maxEntries, notchLink.StopToken);
        return JsonSerializer.Serialize(difference, jsonOptions);
    }

    public string Screenshot(string windowTitle, int maxSide, string format)
    {
        var (title, handle) = screenMap.FindWindowHandle(windowTitle);
        notchLink.Step($"Picture of {title}");
        return JsonSerializer.Serialize(ScreenShot.CaptureWindow(handle, title, null, new ShotOptions(maxSide, format)), jsonOptions);
    }

    public string ScreenshotScreen(int maxSide, string format)
    {
        notchLink.Step("Picture of the screen");
        return JsonSerializer.Serialize(ScreenShot.CaptureScreen(null, new ShotOptions(maxSide, format)), jsonOptions);
    }

    // Used by the command line `shot` command, which has no Aya run around it.
    public ShotResult ShotForCommandLine(string? windowTitle, string? outputPath, ShotOptions options)
    {
        if (windowTitle == null) return ScreenShot.CaptureScreen(outputPath, options);
        var (title, handle) = screenMap.FindWindowHandle(windowTitle);
        return ScreenShot.CaptureWindow(handle, title, outputPath, options);
    }

    public void Focus(string windowTitle)
    {
        notchLink.Step($"Focus {windowTitle}");
        screenMap.FocusWindow(windowTitle);
    }

    public void Invoke(int id)
    {
        var element = screenMap.GetElement(id);
        notchLink.Step($"Click {screenMap.GetName(id)}");
        if (!screenMap.TryInvoke(id)) element.Click();
    }

    public void SetValue(int id, string text)
    {
        notchLink.Step($"Fill {screenMap.GetName(id)}");
        if (!screenMap.TrySetValue(id, text)) throw new InvalidOperationException($"Element {id} cannot take a value.");
    }

    public void TypeText(string text)
    {
        notchLink.Step("Typing");
        Keyboard.Type(text);
    }

    public void Key(string keyName)
    {
        notchLink.Step($"Key {keyName}");
        Keyboard.Type(Enum.Parse<VirtualKeyShort>(keyName, ignoreCase: true));
    }

    // "Ctrl+Shift+P", "Alt+F4", "Win+R", "Ctrl+L".
    public void Keys(string combo)
    {
        notchLink.Step($"Keys {combo}");
        Keyboard.TypeSimultaneously(combo.Split('+', StringSplitOptions.TrimEntries).Select(ToVirtualKey).ToArray());
    }

    private static VirtualKeyShort ToVirtualKey(string keyName) => keyName.ToLowerInvariant() switch
    {
        "ctrl" or "control" => VirtualKeyShort.CONTROL,
        "shift" => VirtualKeyShort.SHIFT,
        "alt" => VirtualKeyShort.ALT,
        "win" or "windows" => VirtualKeyShort.LWIN,
        "esc" => VirtualKeyShort.ESCAPE,
        "del" => VirtualKeyShort.DELETE,
        var single when single.Length == 1 && char.IsLetterOrDigit(single[0]) => Enum.Parse<VirtualKeyShort>($"KEY_{single.ToUpperInvariant()}"),
        _ => Enum.Parse<VirtualKeyShort>(keyName, ignoreCase: true)
    };

    public void Click(int x, int y, string button, int count)
    {
        notchLink.Step($"Click at {x}, {y}");
        MouseInput.Click(x, y, button, count);
    }

    public void Drag(int fromX, int fromY, int toX, int toY)
    {
        notchLink.Step("Drag");
        MouseInput.Drag(fromX, fromY, toX, toY, "left");
    }

    public void Scroll(int x, int y, int notches, bool horizontal)
    {
        notchLink.Step("Scroll");
        MouseInput.Scroll(x, y, notches, horizontal);
    }

    public void MoveMouse(int x, int y) => MouseInput.MoveTo(x, y);

    public string At(int x, int y) => JsonSerializer.Serialize(screenMap.ElementAt(x, y), jsonOptions);

    public string ReadText(string windowTitle)
    {
        var (title, handle) = screenMap.FindWindowHandle(windowTitle);
        notchLink.Step($"Reading text in {title}");
        return JsonSerializer.Serialize(TextReader.ReadWindow(handle, title), jsonOptions);
    }

    public void Highlight(int x, int y, int width, int height, string tip, int seconds)
    {
        notchLink.Step(string.IsNullOrWhiteSpace(tip) ? "Showing you" : tip);
        if (notchLink.Guide([x, y, width, height], tip ?? "", seconds)) return;
        GuideOverlay.Show(new System.Drawing.Rectangle(x, y, width, height), tip ?? "", seconds);
    }

    public void ClearHighlight()
    {
        notchLink.Note("guided", "");
        GuideOverlay.Clear();
    }

    public void Launch(string path)
    {
        notchLink.Step($"Launch {path}");
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    public bool Confirm(string message, int timeoutSeconds) => notchLink.Confirm(message, timeoutSeconds);

    public void Sleep(int milliseconds)
    {
        notchLink.Step("Waiting");
        notchLink.Wait(milliseconds);
    }

    // Short waits used inside pc.waitFor loops: no step message, but still ends at once on stop.
    public void Pause(int milliseconds) => notchLink.Wait(milliseconds);
}
