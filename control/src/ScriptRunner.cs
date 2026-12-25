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
        pc.focus(windowTitle)                     -> bring a window to the front, also when minimized; throws if it cannot
        pc.invoke(id)                             -> press, tick, select or open the element
        pc.search(windowTitle, text, role = "")   -> entries whose name contains text, also below the visible part of the page
        pc.scrollTo(id)                           -> bring that element into view; returns its new box
        pc.pageText(windowTitle, maxLetters = 20000) -> the whole text of a web page or document, also the part off screen
        Browser:
        pc.openPage(url)                          -> opens the address in a new tab of the user's browser, waits until it has
                                                  loaded and returns the window title to use for the next calls
        pc.goTo(windowTitle, url)                 -> the same in the current tab
        pc.openLink(windowTitle, id)              -> clicks a link and returns the title of the page it opened. That is proof it
                                                  worked (a YouTube video then plays by itself), so no further check is needed
        pc.tabs(windowTitle)                      -> the open tabs as entries; pc.invoke(id) switches to one
        pc.browser(action, windowTitle)           -> back | forward | reload | newTab | closeTab | reopenTab | nextTab |
                                                  find | history | downloads | fullScreen | zoomIn | zoomOut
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
        pc.launch(pathOrExe)                      -> also Windows settings pages: "ms-settings:display", "ms-settings:bluetooth",
                                                  "ms-settings:network-wifi", "ms-settings:sound", "ms-settings:windowsupdate"
        Files, without clicking through Explorer. A folder is a full path or Downloads, Desktop, Documents, Pictures, Music, Videos:
        pc.files(folder, most = 50)               -> [{path, name, bytes, changed, isFolder}], newest first
        pc.moveFiles(paths, folder)               -> the new paths; never overwrites. pc.copyFiles is the same but keeps the originals
        pc.openFolder(folder)
        Keys that work anywhere: pc.key("VOLUME_UP"), VOLUME_DOWN, VOLUME_MUTE, MEDIA_PLAY_PAUSE, MEDIA_NEXT_TRACK;
        pc.keys("Win+D") shows the desktop, "Win+L" locks, "Alt+F4" closes the window in front.
        pc.screenshot(windowTitle, {maxSide: 1600, format: "png"}) -> {path, width, height, bytes, method}: a picture of one
                                                  window (others on top are left out), saved to a temp file kept 10 minutes.
                                                  Only when the text map is not enough (layout, colors, images).
        pc.screenshotScreen({maxSide, format})    -> same, for the whole desktop. Shows everything on screen: prefer one window.
        pc.sleep(ms)
        pc.confirm(message, seconds = 60)         -> true only if the user approves in Aya. Use before send, delete, pay.
        Batch many steps in one script. Loops and conditions are allowed. Time limit 60 s.
        The user can stop a run at any time (Esc twice or Stop); the script then ends with "Stopped from Aya".
        The user keeps working while you do, and you have your own cursor. pc.invoke and pc.setValue never disturb them.
        In browsers, VS Code and other Chromium apps, pc.click, pc.scroll and then pc.type and pc.key also work in the
        background: click the text field first, then type. Everything else borrows the real mouse or keyboard and waits for a
        pause of the user. Outside a clicked page, call pc.focus(title) before pc.type, pc.key or pc.keys.
        A minimized window opens by itself when you read it. To search a site, open its result address directly, for example
        pc.openPage("https://www.youtube.com/results?search_query=" + encodeURIComponent(words)).
        A window's title changes with its page, so use a lasting part such as "Google Chrome", or look it up in pc.windows().
        Only pc and plain JavaScript exist here: no setTimeout, browser, document or window. Calls are not async.
        Be quick: do the whole task in one script, and wait with pc.waitFor or pc.waitForChange, not with a long pc.sleep.
        Example, "find lo-fi music on YouTube and play it":
          const page = pc.openPage("https://www.youtube.com/results?search_query=" + encodeURIComponent("lo-fi music"));
          const video = pc.waitFor(() => pc.search(page, "lo-fi", "Hyperlink").find(link => link.box[2] > 100), 8000);
          return pc.openLink(page, video.id);
        Example, "find me some lo-fi music on YouTube" (only find): the same openPage, then return pc.pageText(page, 3000);
        Example, "move my last four downloaded images to Pictures":
          const images = pc.files("Downloads").filter(file => /\.(png|jpe?g|webp|gif)$/i.test(file.name)).slice(0, 4);
          return pc.moveFiles(images.map(file => file.path), "Pictures");
        Tips: map once, pick ids with pc.find, act, then use waitForChange or one more map to check the result.
        Order of choice: pc.invoke / pc.setValue by id, then keys, then pc.clickBox on a map box, then pc.read + pc.clickBox.
        Browsers (Chrome, Edge, Firefox) and VS Code expose their page and editor through map: links, buttons, inputs, tabs.
        VS Code: pc.keys("Ctrl+Shift+P") for any command.
        """;

    private const string Prelude = """
        const pc = {
          windows: () => JSON.parse(_pc.windows()),
          map: (windowTitle, maxEntries = 200) => JSON.parse(_pc.map(windowTitle, maxEntries)),
          diff: (windowTitle, maxEntries = 200) => JSON.parse(_pc.diff(windowTitle, maxEntries)),
          focus: (windowTitle) => _pc.focus(windowTitle),
          invoke: (id) => _pc.invoke(id),
          search: (windowTitle, text, role = '') => JSON.parse(_pc.search(windowTitle, text, role)),
          scrollTo: (id) => { _pc.scrollTo(id); return JSON.parse(_pc.boxOf(id)); },
          pageText: (windowTitle, maxLetters = 20000) => _pc.pageText(windowTitle, maxLetters),
          openLink: (windowTitle, id) => _pc.openLink(windowTitle, id),
          openPage: (url) => { _pc.openPage(url); return _pc.waitForPage(url); },
          goTo: (windowTitle, url) => {
            _pc.focus(windowTitle);
            _pc.keys('Ctrl+L');
            _pc.typeText(url);
            _pc.key('ENTER');
            return _pc.waitForPage(url);
          },
          tabs: (windowTitle) => JSON.parse(_pc.search(windowTitle, '', 'TabItem')),
          browser: (action, windowTitle) => {
            const shortcuts = {
              back: 'Alt+LEFT', forward: 'Alt+RIGHT', reload: 'F5', newTab: 'Ctrl+T', closeTab: 'Ctrl+W', reopenTab: 'Ctrl+Shift+T',
              nextTab: 'Ctrl+TAB', find: 'Ctrl+F', history: 'Ctrl+H', downloads: 'Ctrl+J', fullScreen: 'F11',
              zoomIn: 'Ctrl+OEM_PLUS', zoomOut: 'Ctrl+OEM_MINUS',
            };
            if (!shortcuts[action]) throw new Error(`Unknown action ${action}. Use ${Object.keys(shortcuts).join(', ')}.`);
            _pc.focus(windowTitle);
            _pc.keys(shortcuts[action]);
          },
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
          files: (folder, most = 50) => JSON.parse(_pc.files(folder, most)),
          moveFiles: (paths, folder) => JSON.parse(_pc.moveFiles(paths, folder)),
          copyFiles: (paths, folder) => JSON.parse(_pc.copyFiles(paths, folder)),
          openFolder: (folder) => _pc.openFolder(folder),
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
            pcApi.EndRun();
            notchLink.FinishRun(true, "Done");
            return result;
        }
        catch (Exception error)
        {
            pcApi.EndRun();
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
        // Nothing in pc needs await, but models like to write it.
        var result = script.Contains("await ")
            ? engine.Evaluate($"(async () => JSON.stringify(await (async () => {{ {script}\n }})()))()").UnwrapIfPromise()
            : engine.Evaluate($"JSON.stringify((() => {{ {script}\n }})())");
        return result.IsUndefined() ? "" : result.ToString();
    }
}
