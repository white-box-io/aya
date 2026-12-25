using System.Diagnostics;
using System.Text.Json;
using FlaUI.Core;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace PcControl;

public class PcApi
{
    private readonly ScreenMap screenMap = new();
    private const int TypingPiece = 16;
    private readonly NotchLink notchLink;
    private readonly SharedDesktop desktop;
    private readonly DirectInput directInput = new();
    private static readonly JsonSerializerOptions jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public PcApi(NotchLink notchLink)
    {
        this.notchLink = notchLink;
        desktop = new SharedDesktop(notchLink);
    }

    public string Windows() => JsonSerializer.Serialize(screenMap.WindowTitles(), jsonOptions);

    public string Map(string windowTitle, int maxEntries)
    {
        notchLink.Step($"Reading {windowTitle}");
        var (_, handle) = OpenWindow(windowTitle);
        var entries = ReadPage(handle, () => screenMap.MapWindow(windowTitle, maxEntries),
            _ => screenMap.PageText(windowTitle, 100) == "");
        return JsonSerializer.Serialize(entries, jsonOptions);
    }

    // A browser does not build a page that was never visible, so it is brought up once when the page is missing.
    private T ReadPage<T>(IntPtr window, Func<T> read, Func<T, bool> isMissing)
    {
        var result = read();
        if (!DirectInput.IsBrowserLike(window) || !directInput.IsMiddleCovered() || !isMissing(result)) return result;
        desktop.Uncover(window);
        for (var attempt = 0; attempt < 8 && isMissing(result); attempt++)
        {
            notchLink.Wait(150);
            result = read();
        }
        return result;
    }

    public string Files(string folder, int most)
    {
        notchLink.Step($"Looking in {folder}");
        return JsonSerializer.Serialize(FileTools.List(folder, most), jsonOptions);
    }

    public string MoveFiles(string[] paths, string folder)
    {
        notchLink.Step($"Moving {paths.Length} to {folder}");
        return JsonSerializer.Serialize(FileTools.Move(paths, folder), jsonOptions);
    }

    public string CopyFiles(string[] paths, string folder)
    {
        notchLink.Step($"Copying {paths.Length} to {folder}");
        return JsonSerializer.Serialize(FileTools.Copy(paths, folder), jsonOptions);
    }

    public void OpenFolder(string folder) => Launch(FileTools.FolderPath(folder));

    // The title and handle of a window that is not minimized any more. Later clicks are meant for it.
    private (string title, IntPtr handle) OpenWindow(string windowTitle)
    {
        var (title, handle) = screenMap.FindWindowHandle(windowTitle);
        SharedDesktop.Unminimize(handle);
        directInput.LookAt(handle);
        return (title, handle);
    }

    public string Search(string windowTitle, string text, string role)
    {
        notchLink.Step($"Looking for {text}");
        var (_, handle) = OpenWindow(windowTitle);
        var entries = ReadPage(handle, () => screenMap.Search(windowTitle, text, role), found => found.Count == 0);
        return JsonSerializer.Serialize(entries, jsonOptions);
    }

    public string PageText(string windowTitle, int maxLetters)
    {
        var (title, handle) = OpenWindow(windowTitle);
        notchLink.Step($"Reading {title}");
        var text = ReadPage(handle, () => screenMap.PageText(windowTitle, maxLetters), found => found == "");
        return text != "" ? text : throw new InvalidOperationException($"'{title}' has no page or document text. Use pc.map or pc.read.");
    }

    public void ScrollTo(int id)
    {
        notchLink.Step($"Scroll to {screenMap.GetName(id)}");
        if (!screenMap.TryScrollTo(id)) throw new InvalidOperationException($"Element {id} cannot be scrolled to. Use pc.scroll.");
        Thread.Sleep(200);
    }

    public string BoxOf(int id) => JsonSerializer.Serialize(screenMap.BoxOf(id), jsonOptions);

    // The title of the page in front once it has loaded, or whatever is there after ten seconds.
    // While a browser loads a page, its title is the address itself.
    public string WaitForPage(string address)
    {
        const int longestWait = 10000, pause = 150, fewestLetters = 40;
        var host = new Uri(address.Contains("://") ? address : $"https://{address}").Host.Replace("www.", "");
        notchLink.Step($"Waiting for {host}");
        notchLink.Wait(500);
        var title = "";
        for (var waited = 0; waited < longestWait; waited += pause)
        {
            notchLink.Wait(pause);
            title = SharedDesktop.FrontTitle();
            var isLoading = title == "" || (host != "" && title.StartsWith(host)) || (host != "" && title.StartsWith("www." + host)) || title.StartsWith("New Tab") || title.StartsWith("Untitled");
            if (!isLoading && screenMap.PageText(title, fewestLetters).Length >= fewestLetters) break;
        }
        return title;
    }

    // Clicks a link and waits for the page behind it. A page that loads in place changes only its title.
    public string OpenLink(string windowTitle, int id)
    {
        const int longestWait = 6000, pause = 100;
        var (before, handle) = OpenWindow(windowTitle);
        Invoke(id);
        for (var waited = 0; waited < longestWait; waited += pause)
        {
            notchLink.Wait(pause);
            var title = SharedDesktop.TitleOf(handle);
            if (title != "" && title != before) return title;
        }
        throw new InvalidOperationException($"The link was clicked, but '{before}' did not change its title. Look at the page before trying again.");
    }

    public void OpenPage(string address)
    {
        var url = address.Contains("://") ? address : $"https://{address}";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var page) || page.Scheme is not ("http" or "https"))
            throw new ArgumentException($"'{address}' is not a web address.");
        notchLink.Step($"Open {page.Host}");
        Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true });
        desktop.ForgetWorkWindow();
        directInput.LookAt(IntPtr.Zero);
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
        var (title, handle) = OpenWindow(windowTitle);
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
        var (title, handle) = screenMap.FindWindowHandle(windowTitle);
        desktop.BringToFront(handle, title);
        directInput.LookAt(handle);
        directInput.ForgetFocus();
    }

    public void Invoke(int id)
    {
        notchLink.Step($"Click {screenMap.GetName(id)}");
        var box = screenMap.BoxOf(id);
        AyaCursor.GlideToBox(box);
        AyaCursor.Press();
        var isInvoked = false;
        desktop.WithoutInput(() => isInvoked = screenMap.TryInvoke(id));
        directInput.ForgetFocus();
        if (isInvoked) return;
        if (box[2] <= 0 || box[3] <= 0) throw new InvalidOperationException($"Element {id} is not on the screen. Call pc.scrollTo({id}) first.");
        ClickPixel(box[0] + box[2] / 2, box[1] + box[3] / 2, "left", 1);
    }

    public void SetValue(int id, string text)
    {
        notchLink.Step($"Fill {screenMap.GetName(id)}");
        AyaCursor.GlideToBox(screenMap.BoxOf(id));
        if (!screenMap.TrySetValue(id, text)) throw new InvalidOperationException($"Element {id} cannot take a value.");
    }

    public void TypeText(string text)
    {
        notchLink.Step("Typing");
        if (directInput.Type(text))
        {
            Thread.Sleep(80);
            return;
        }
        // In pieces, so the user can step in halfway and the rest still lands in the right window.
        foreach (var piece in text.EnumerateRunes().Chunk(TypingPiece))
            desktop.UseKeyboard(() => Keyboard.Type(string.Concat(piece)));
    }

    public void Key(string keyName)
    {
        notchLink.Step($"Key {keyName}");
        var key = Enum.Parse<VirtualKeyShort>(keyName, ignoreCase: true);
        if (directInput.PressKey((int)key)) Thread.Sleep(80);
        else desktop.UseKeyboard(() => Keyboard.Type(key));
    }

    // "Ctrl+Shift+P", "Alt+F4", "Win+R", "Ctrl+L".
    public void Keys(string combo)
    {
        notchLink.Step($"Keys {combo}");
        var keys = combo.Split('+', StringSplitOptions.TrimEntries).Select(ToVirtualKey).ToArray();
        // Shortcuts need the real keyboard, and so the window in front.
        if (directInput.HasFocusedPage) desktop.Uncover(directInput.Window);
        desktop.UseKeyboard(() => Keyboard.TypeSimultaneously(keys));
        directInput.ForgetFocus();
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
        AyaCursor.GlideTo(x, y);
        AyaCursor.Press();
        ClickPixel(x, y, button, count);
    }

    // Straight to the page when the app allows it; otherwise the shared mouse takes a short turn.
    private void ClickPixel(int x, int y, string button, int count)
    {
        var isSent = false;
        desktop.WithoutInput(() => isSent = directInput.Click(x, y, button, count));
        if (isSent) return;
        if (directInput.IsCovered(x, y)) desktop.Uncover(directInput.Window);
        desktop.UseMouse(() => MouseInput.Click(x, y, button, count));
        directInput.ForgetFocus();
    }

    public void Drag(int fromX, int fromY, int toX, int toY)
    {
        notchLink.Step("Drag");
        AyaCursor.GlideTo(fromX, fromY);
        if (directInput.IsCovered(fromX, fromY)) desktop.Uncover(directInput.Window);
        desktop.UseMouse(() => MouseInput.Drag(fromX, fromY, toX, toY, "left"));
        AyaCursor.GlideTo(toX, toY);
        directInput.ForgetFocus();
    }

    public void Scroll(int x, int y, int notches, bool horizontal)
    {
        notchLink.Step("Scroll");
        AyaCursor.GlideTo(x, y);
        if (directInput.Scroll(x, y, notches, horizontal))
        {
            Thread.Sleep(200);
            return;
        }
        if (directInput.IsCovered(x, y)) desktop.Uncover(directInput.Window);
        desktop.UseMouse(() => MouseInput.Scroll(x, y, notches, horizontal));
    }

    public void MoveMouse(int x, int y) => desktop.UseMouse(() => MouseInput.MoveTo(x, y), putPointerBack: false);

    public void EndRun() => desktop.GiveWindowBack();

    public string At(int x, int y) => JsonSerializer.Serialize(screenMap.ElementAt(x, y), jsonOptions);

    public string ReadText(string windowTitle)
    {
        var (title, handle) = OpenWindow(windowTitle);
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
        desktop.ForgetWorkWindow();
        directInput.LookAt(IntPtr.Zero);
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
