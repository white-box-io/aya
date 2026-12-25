using FlaUI.Core;
using FlaUI.Core.Definitions;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using Interop.UIAutomationClient;

namespace PcControl;

// Box = [x, y, width, height] in physical screen pixels.
public record MapEntry(int Id, string Role, string Name, string Value, bool Enabled, int[] Box);

public record MapDiff(List<MapEntry> Added, List<MapEntry> Removed, List<MapEntry> Changed);

public class ScreenMap
{
    private readonly UIA3Automation automation = new();
    private readonly Dictionary<int, AutomationElement> elementsById = new();
    private readonly Dictionary<int, string> namesById = new();
    private Dictionary<string, MapEntry> previousSnapshot = new();
    private int nextId = 1;

    public ScreenMap()
    {
        desktop = new Lazy<AutomationElement>(() => automation.GetDesktop());
    }

    public List<string> WindowTitles()
    {
        return ReadTopLevelWindows().Select(window => window.title).Where(title => !string.IsNullOrWhiteSpace(title)).ToList();
    }

    // One walk of the top-level windows; the element is kept with its title so lookup needs no second walk.
    // (A cached walk of the desktop root is refused by UIA, so titles are read live.)
    private List<(string title, AutomationElement element)> ReadTopLevelWindows()
    {
        return desktop.Value.FindAllChildren()
            .Select(window => (SafeName(window), window))
            .ToList();
    }

    private readonly Lazy<AutomationElement> desktop;

    private static string SafeName(AutomationElement window)
    {
        try
        {
            return NativeElement(window).CurrentName ?? "";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return "";
        }
    }

    private const int MapAttempts = 4;

    public List<MapEntry> MapWindow(string titlePart, int maxEntries)
    {
        var window = FindWindow(titlePart);
        for (var attempt = 0; attempt < MapAttempts; attempt++)
        {
            var entries = TryMapOnce(window, maxEntries);
            if (entries != null) return entries;
        }
        throw new InvalidOperationException($"'{titlePart}' kept changing while mapping. Try again.");
    }

    // One cached walk fetches names, roles, state and values for the whole window in a single
    // cross-process call. The cached elements are full references, so patterns are read live from
    // them later. Returns null only when the walk itself fails because the tree changed under it.
    private List<MapEntry>? TryMapOnce(AutomationElement window, int maxEntries)
    {
        elementsById.Clear();
        nextId = 1;
        var entries = new List<MapEntry>();
        AutomationElement[] cachedElements;
        try
        {
            using (CreateCacheRequest().Activate())
                cachedElements = window.FindAllDescendants();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        foreach (var element in cachedElements)
        {
            if (entries.Count >= maxEntries) break;
            var entry = TryReadEntry(element);
            if (entry == null || !IsUseful(entry)) continue;
            elementsById[entry.Id] = element;
            namesById[entry.Id] = entry.Name;
            entries.Add(entry);
        }
        return entries;
    }

    // Browsers build their tree while it is read; an element that vanished or cannot answer is skipped,
    // not a reason to fail the whole map.
    private MapEntry? TryReadEntry(AutomationElement element)
    {
        try
        {
            return IsOffscreen(element) ? null : ToEntry(element);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    public MapDiff DiffWindow(string titlePart, int maxEntries)
    {
        var currentSnapshot = ToSnapshot(MapWindow(titlePart, maxEntries));
        var added = currentSnapshot.Where(pair => !previousSnapshot.ContainsKey(pair.Key)).Select(pair => pair.Value).ToList();
        var removed = previousSnapshot.Where(pair => !currentSnapshot.ContainsKey(pair.Key)).Select(pair => pair.Value).ToList();
        var changed = currentSnapshot
            .Where(pair => previousSnapshot.TryGetValue(pair.Key, out var before) && before.Value != pair.Value.Value)
            .Select(pair => pair.Value)
            .ToList();
        previousSnapshot = currentSnapshot;
        return new MapDiff(added, removed, changed);
    }

    // Waits on UI Automation events instead of polling: any structure, name or value change in the
    // window wakes the wait, then a diff tells what changed. A slow poll stays as a safety net.
    public MapDiff WaitForChange(string titlePart, int timeoutMilliseconds, int maxEntries, CancellationToken stopToken)
    {
        var window = FindWindow(titlePart);
        using var changed = new ManualResetEventSlim(false);
        using var structureHandler = window.RegisterStructureChangedEvent(
            FlaUI.Core.Definitions.TreeScope.Subtree, (_, _, _) => changed.Set());
        using var propertyHandler = window.RegisterPropertyChangedEvent(
            FlaUI.Core.Definitions.TreeScope.Subtree, (_, _, _) => changed.Set(),
            automation.PropertyLibrary.Element.Name, automation.PropertyLibrary.Value.Value);
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (true)
        {
            changed.Reset();
            var difference = DiffWindow(titlePart, maxEntries);
            if (difference.Added.Count + difference.Removed.Count + difference.Changed.Count > 0) return difference;
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) throw new TimeoutException($"'{titlePart}' did not change.");
            var wait = remaining < SafetyPollInterval ? remaining : SafetyPollInterval;
            changed.Wait(wait, stopToken);
        }
    }

    private static readonly TimeSpan SafetyPollInterval = TimeSpan.FromMilliseconds(800);

    public AutomationElement GetElement(int id)
    {
        if (!elementsById.TryGetValue(id, out var element))
            throw new InvalidOperationException($"No element with id {id}. Call map again.");
        return element;
    }

    private const int InvokePatternId = 10000;
    private const int ValuePatternId = 10002;
    private const int ExpandCollapsePatternId = 10005;
    private const int SelectionItemPatternId = 10010;
    private const int TextPatternId = 10014;
    private const int TogglePatternId = 10015;
    private const int ScrollItemPatternId = 10017;

    // Patterns are read from the native element: FlaUI's pattern lookup depends on cached availability flags.
    public bool TryInvoke(int id)
    {
        var element = GetElement(id);
        if (GetPattern<IUIAutomationInvokePattern>(element, InvokePatternId) is { } button) button.Invoke();
        else if (GetPattern<IUIAutomationTogglePattern>(element, TogglePatternId) is { } checkBox) checkBox.Toggle();
        else if (GetPattern<IUIAutomationSelectionItemPattern>(element, SelectionItemPatternId) is { } choice) choice.Select();
        else if (GetPattern<IUIAutomationExpandCollapsePattern>(element, ExpandCollapsePatternId) is { } menu) OpenOrClose(menu);
        else return false;
        return true;
    }

    private static void OpenOrClose(IUIAutomationExpandCollapsePattern menu)
    {
        if (menu.CurrentExpandCollapseState == Interop.UIAutomationClient.ExpandCollapseState.ExpandCollapseState_Expanded) menu.Collapse();
        else menu.Expand();
    }

    public bool TryScrollTo(int id)
    {
        var pattern = GetPattern<IUIAutomationScrollItemPattern>(GetElement(id), ScrollItemPatternId);
        pattern?.ScrollIntoView();
        return pattern != null;
    }

    public int[] BoxOf(int id)
    {
        try
        {
            return ToBox(NativeElement(GetElement(id)).CurrentBoundingRectangle);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            throw new InvalidOperationException($"Element {id} is gone. Call map again.");
        }
    }

    // Everything that matches, also what must be scrolled to. Earlier ids stay valid.
    public List<MapEntry> Search(string titlePart, string text, string role)
    {
        const int mostMatches = 40;
        var window = FindWindow(titlePart);
        AutomationElement[] elements;
        using (CreateCacheRequest().Activate()) elements = window.FindAllDescendants();
        var matches = new List<MapEntry>();
        foreach (var element in elements)
        {
            if (matches.Count >= mostMatches) break;
            var native = NativeElement(element);
            if (!(native.CachedName ?? "").Contains(text, StringComparison.OrdinalIgnoreCase)) continue;
            var entry = ToEntry(element);
            if (role != "" && !entry.Role.Equals(role, StringComparison.OrdinalIgnoreCase)) continue;
            elementsById[entry.Id] = element;
            namesById[entry.Id] = entry.Name;
            matches.Add(entry);
        }
        return matches;
    }

    // The whole text of the page or document, also the part below the screen.
    public string PageText(string titlePart, int maxLetters)
    {
        var documents = FindWindow(titlePart).FindAllDescendants(condition => condition.ByControlType(ControlType.Document));
        var texts = documents
            .Where(document => NativeElement(document).CurrentIsOffscreen == 0)
            .Select(document => GetPattern<IUIAutomationTextPattern>(document, TextPatternId)?.DocumentRange.GetText(maxLetters) ?? "");
        return texts.MaxBy(text => text.Length) ?? "";
    }

    public bool TrySetValue(int id, string text)
    {
        var pattern = GetPattern<IUIAutomationValuePattern>(GetElement(id), ValuePatternId);
        pattern?.SetValue(text);
        return pattern != null;
    }

    private static string ReadValue(AutomationElement element)
    {
        return GetPattern<IUIAutomationValuePattern>(element, ValuePatternId)?.CurrentValue ?? "";
    }

    private static T? GetPattern<T>(AutomationElement element, int patternId) where T : class
    {
        try
        {
            return NativeElement(element).GetCurrentPattern(patternId) as T;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    public string GetName(int id) => namesById.GetValueOrDefault(id, "");

    private static Dictionary<string, MapEntry> ToSnapshot(List<MapEntry> entries)
    {
        var snapshot = new Dictionary<string, MapEntry>();
        foreach (var entry in entries)
            snapshot.TryAdd($"{entry.Role}|{entry.Name}", entry);
        return snapshot;
    }

    private AutomationElement FindWindow(string titlePart) => FindTitledWindow(titlePart).element;

    private (string title, AutomationElement element) FindTitledWindow(string titlePart)
    {
        var match = ReadTopLevelWindows().FirstOrDefault(window => window.title.Contains(titlePart, StringComparison.OrdinalIgnoreCase));
        if (match.element == null) throw new InvalidOperationException($"No window with title containing '{titlePart}'.");
        return match;
    }

    public (string title, IntPtr handle) FindWindowHandle(string titlePart)
    {
        var (title, element) = FindTitledWindow(titlePart);
        var handle = NativeElement(element).CurrentNativeWindowHandle;
        if (handle == IntPtr.Zero) throw new InvalidOperationException($"'{title}' has no window handle to capture.");
        return (title, handle);
    }

    // One cross-process call fetches every property we need for the whole subtree.
    private CacheRequest CreateCacheRequest()
    {
        var cacheRequest = new CacheRequest
        {
            TreeScope = FlaUI.Core.Definitions.TreeScope.Element,
            AutomationElementMode = FlaUI.Core.Definitions.AutomationElementMode.Full
        };
        cacheRequest.Add(automation.PropertyLibrary.Element.Name);
        cacheRequest.Add(automation.PropertyLibrary.Element.ControlType);
        cacheRequest.Add(automation.PropertyLibrary.Element.IsOffscreen);
        cacheRequest.Add(automation.PropertyLibrary.Element.IsEnabled);
        cacheRequest.Add(automation.PropertyLibrary.Value.Value);
        cacheRequest.Add(automation.PropertyLibrary.Element.BoundingRectangle);
        return cacheRequest;
    }

    private static readonly string[] RoleNames =
    {
        "Button", "Calendar", "CheckBox", "ComboBox", "Edit", "Hyperlink", "Image", "ListItem", "List", "Menu",
        "MenuBar", "MenuItem", "ProgressBar", "RadioButton", "ScrollBar", "Slider", "Spinner", "StatusBar", "Tab",
        "TabItem", "Text", "ToolBar", "ToolTip", "Tree", "TreeItem", "Custom", "Group", "Thumb", "DataGrid",
        "DataItem", "Document", "SplitButton", "Window", "Pane", "Header", "HeaderItem", "Table", "TitleBar", "Separator"
    };

    private const int FirstControlTypeId = 50000;

    private static IUIAutomationElement NativeElement(AutomationElement element)
    {
        return ((UIA3FrameworkAutomationElement)element.FrameworkAutomationElement).NativeElement;
    }

    private static bool IsOffscreen(AutomationElement element) => NativeElement(element).CachedIsOffscreen != 0;

    private MapEntry ToEntry(AutomationElement element)
    {
        var native = NativeElement(element);
        var roleIndex = native.CachedControlType - FirstControlTypeId;
        var role = roleIndex >= 0 && roleIndex < RoleNames.Length ? RoleNames[roleIndex] : "Unknown";
        return new MapEntry(nextId++, role, native.CachedName ?? "", CachedValue(native), native.CachedIsEnabled != 0,
            ToBox(native.CachedBoundingRectangle));
    }

    private static int[] ToBox(tagRECT rect) => new[] { rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top };

    // What sits under one screen pixel. It gets an id like a map entry, so invoke and setValue work on it.
    public MapEntry ElementAt(int x, int y)
    {
        var element = automation.FromPoint(new System.Drawing.Point(x, y));
        var native = NativeElement(element);
        var roleIndex = native.CurrentControlType - FirstControlTypeId;
        var role = roleIndex >= 0 && roleIndex < RoleNames.Length ? RoleNames[roleIndex] : "Unknown";
        var entry = new MapEntry(nextId++, role, native.CurrentName ?? "", ReadValue(element), native.CurrentIsEnabled != 0,
            ToBox(native.CurrentBoundingRectangle));
        elementsById[entry.Id] = element;
        namesById[entry.Id] = entry.Name;
        return entry;
    }

    private const int ValueValuePropertyId = 30045;

    private static string CachedValue(IUIAutomationElement native)
    {
        try
        {
            return native.GetCachedPropertyValue(ValueValuePropertyId) as string ?? "";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return "";
        }
    }

    private static bool IsUseful(MapEntry entry)
    {
        var hasText = entry.Name != "" || entry.Value != "";
        var isStructureOnly = entry.Role is "Pane" or "Group" or "Custom";
        return hasText || !isStructureOnly;
    }
}
