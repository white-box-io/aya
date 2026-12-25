using Jint;

namespace PcControl;

public class ScriptRunner
{
    public const string ApiDoc = """
        Script API (JavaScript). The script body runs as a function: use return to give back a result.
        pc.windows()                              -> array of window titles
        All boxes are [x, y, width, height] in physical screen pixels; all x, y are screen pixels.
        pc.map(windowTitle, maxEntries = 200)     -> [{id, role, name, value, enabled, box}] visible elements; ids reset on every map/diff call
        pc.diff(windowTitle)                      -> {added, removed, changed}, compared with the last diff call
        pc.waitForChange(windowTitle, ms = 5000)  -> the first non-empty diff (woken by UI events, not polling), throws on timeout
        pc.find(entries, role, namePart)          -> first matching entry (role exact, name contains, case-insensitive)
        pc.waitFor(check, ms = 5000)              -> repeats check() until truthy, throws on timeout
        pc.focus(windowTitle)
        pc.invoke(id)                             -> click or invoke the element
        pc.setValue(id, text)                     -> fill a text field
        pc.type(text)                             -> keyboard text into the focused element
        pc.key("Enter")                           -> one key (VirtualKeyShort names: ENTER, TAB, ESCAPE, ...)
        pc.keys("Ctrl+Shift+P")                   -> key combo held together (Ctrl, Shift, Alt, Win + a letter, digit or key name)
        pc.read(windowTitle)                      -> [{text, box, words: [{text, box}]}] text drawn as pixels, read by on-device
                                                  Windows OCR. Use when map misses things: canvas, games, video, images, remote desktop.
        pc.findText(lines, textPart)              -> the word (exact) or line (contains) from pc.read, with its box
        pc.at(x, y)                               -> {id, role, name, value, enabled, box}: the element under that pixel
        pc.click(x, y, {button: "left", count: 1})  -> real mouse click; button left | right | middle, count 2 = double-click
        pc.clickBox(box, options)                 -> click the center of a box from map, read or at
        pc.drag(fromX, fromY, toX, toY)
        pc.scroll(x, y, notches, horizontal = false) -> positive = up/right, negative = down/left
        pc.moveMouse(x, y)                        -> hover
        pc.highlight(box, tip, seconds = 30)      -> guide mode: glowing box + arrow + short tip on screen, click-through.
                                                  Use when the user asks to be shown or guided; let them click. One at a time.
                                                  Returns at once; the box closes when the user clicks it.
        pc.clearHighlight()
        pc.launch(pathOrExe)
        pc.screenshot(windowTitle, {maxSide: 1600, format: "png"}) -> {path, width, height, bytes, method}: a picture of one
                                                  window (others on top are left out), saved to a temp file kept 10 minutes.
                                                  Only when the text map is not enough (layout, colors, images).
        pc.screenshotScreen({maxSide, format})    -> same, for the whole desktop. Shows everything on screen: prefer one window.
        pc.sleep(ms)
        pc.confirm(message, seconds = 60)         -> true only if the user approves in Aya. Use before send, delete, pay.
        Batch many steps in one script. Loops and conditions are allowed. Time limit 60 s.
        The user can stop a run at any time (Esc twice, Stop, or moving the mouse); the script then ends with "Stopped from Aya".
        Tips: map once, pick ids with pc.find, act, then use waitForChange or one more map to check the result.
        Order of choice: pc.invoke / pc.setValue by id, then keys, then pc.clickBox on a map box, then pc.read + pc.clickBox.
        Browsers (Chrome, Edge, Firefox) and VS Code expose their page and editor through map: links, buttons, inputs, tabs.
        Browser: pc.keys("Ctrl+L") then pc.type(url) and pc.key("ENTER") to open a page. VS Code: pc.keys("Ctrl+Shift+P") for any command.
        """;

    private const string Prelude = """
        const pc = {
          windows: () => JSON.parse(_pc.windows()),
          map: (windowTitle, maxEntries = 200) => JSON.parse(_pc.map(windowTitle, maxEntries)),
          diff: (windowTitle, maxEntries = 200) => JSON.parse(_pc.diff(windowTitle, maxEntries)),
          focus: (windowTitle) => _pc.focus(windowTitle),
          invoke: (id) => _pc.invoke(id),
          setValue: (id, text) => _pc.setValue(id, text),
          type: (text) => _pc.typeText(text),
          key: (keyName) => _pc.key(keyName),
          keys: (combo) => _pc.keys(combo),
          click: (x, y, options = {}) => _pc.click(x, y, options.button ?? 'left', options.count ?? 1),
          clickBox: (box, options = {}) =>
            _pc.click(box[0] + Math.floor(box[2] / 2), box[1] + Math.floor(box[3] / 2), options.button ?? 'left', options.count ?? 1),
          drag: (fromX, fromY, toX, toY) => _pc.drag(fromX, fromY, toX, toY),
          scroll: (x, y, notches, horizontal = false) => _pc.scroll(x, y, notches, horizontal),
          moveMouse: (x, y) => _pc.moveMouse(x, y),
          highlight: (box, tip = '', seconds = 30) => _pc.highlight(box[0], box[1], box[2], box[3], tip, seconds),
          clearHighlight: () => _pc.clearHighlight(),
          at: (x, y) => JSON.parse(_pc.at(x, y)),
          read: (windowTitle) => JSON.parse(_pc.readText(windowTitle)),
          findText: (lines, textPart) => {
            const wanted = textPart.toLowerCase();
            for (const line of lines) {
              const word = line.words.find(w => w.text.toLowerCase() === wanted);
              if (word) return word;
              if (line.text.toLowerCase().includes(wanted)) return line;
            }
            return undefined;
          },
          launch: (path) => _pc.launch(path),
          screenshot: (windowTitle, options = {}) =>
            JSON.parse(_pc.screenshot(windowTitle, options.maxSide ?? 1600, options.format ?? 'png')),
          screenshotScreen: (options = {}) =>
            JSON.parse(_pc.screenshotScreen(options.maxSide ?? 1600, options.format ?? 'png')),
          sleep: (milliseconds) => _pc.sleep(milliseconds),
          confirm: (message, seconds = 60) => _pc.confirm(message, seconds),
          find: (entries, role, namePart) =>
            entries.find(e => e.role === role && e.name.toLowerCase().includes(namePart.toLowerCase())),
          waitFor: (check, timeoutMilliseconds = 5000) => {
            const deadline = Date.now() + timeoutMilliseconds;
            while (Date.now() < deadline) {
              const result = check();
              if (result) return result;
              _pc.pause(100);
            }
            throw new Error('waitFor timed out');
          },
          waitForChange: (windowTitle, timeoutMilliseconds = 5000, maxEntries = 200) =>
            JSON.parse(_pc.waitForChange(windowTitle, timeoutMilliseconds, maxEntries)),
        };
        """;

    private readonly PcApi pcApi;
    private readonly NotchLink notchLink;

    public ScriptRunner(NotchLink notchLink)
    {
        this.notchLink = notchLink;
        pcApi = new PcApi(notchLink);
    }

    public PcApi Api => pcApi;

    // One script at a time: there is one mouse and one keyboard.
    public string Run(string script, string askedBy = "This script")
    {
        lock (pcApi)
        {
            if (AyaSettings.AsksBeforeEveryRun) AskFirst(askedBy);
            return RunNow(script);
        }
    }

    private void AskFirst(string askedBy)
    {
        const int secondsToAnswer = 60;
        notchLink.ForgetOldStop();
        var question = askedBy == "Aya" ? "May I do this on your PC?" : $"Let {askedBy} control your PC?";
        if (!notchLink.Confirm(question, secondsToAnswer)) throw new InvalidOperationException("The user did not allow it.");
    }

    private string RunNow(string script)
    {
        notchLink.StartRun();
        try
        {
            var result = Execute(script);
            notchLink.FinishRun(true, "Done");
            return result;
        }
        catch (Exception error)
        {
            notchLink.FinishRun(false, error.Message);
            throw;
        }
    }

    private string Execute(string script)
    {
        var engine = new Engine(options => options
            .TimeoutInterval(TimeSpan.FromSeconds(60))
            .CancellationToken(notchLink.StopToken)
            .LimitRecursion(200));
        engine.SetValue("_pc", pcApi);
        engine.Execute(Prelude);
        var result = engine.Evaluate($"JSON.stringify((() => {{ {script}\n }})())");
        return result.IsUndefined() ? "" : result.ToString();
    }
}
