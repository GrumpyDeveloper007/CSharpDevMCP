using ApplicationController.Helper;
using FlaUI.Core.AutomationElements;

namespace ApplicationController.FlaUI;

/// <summary>
/// Maps element refs (like "w1e5") to AutomationElements
/// Refs are scoped to windows and remain unique across snapshots
/// </summary>
public class ElementRegistry
{
    private readonly Dictionary<string, AutomationElement> _elements = [];
    private readonly Dictionary<string, string> _elementWindows = [];
    private readonly Dictionary<AutomationElement, string> _elementRefs = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _windowCounters = [];
    private readonly Dictionary<string, string> _systemMenuWindows = [];
    private readonly Dictionary<string, (string WindowHandle, uint Command, bool IsEnabled)> _systemMenuCommands = [];
    private readonly Dictionary<string, List<SystemMenuItem>> _cachedSystemMenuItems = [];

    /// <summary>
    /// Clear all elements for a window before a full snapshot.
    /// </summary>
    public void ClearWindow(string windowHandle)
    {
        var prefix = windowHandle + "e";
        var keysToRemove = _elements.Keys.Where(k => k.StartsWith(prefix)).ToList();
        foreach (var key in keysToRemove)
        {
            _elementRefs.Remove(_elements[key]);
            _elements.Remove(key);
            _elementWindows.Remove(key);
        }
        var systemMenuPrefix = $"{windowHandle}systemMenu";
        _systemMenuWindows.Remove(systemMenuPrefix);
        foreach (var key in _systemMenuCommands.Keys.Where(k => k.StartsWith(systemMenuPrefix)).ToList())
        {
            _systemMenuCommands.Remove(key);
        }
    }

    public string RegisterSystemMenuIcon(string windowHandle)
    {
        var refId = $"{windowHandle}systemMenu";
        _systemMenuWindows[refId] = windowHandle;
        return refId;
    }

    public void CacheSystemMenuItems(string windowHandle, List<SystemMenuItem> items)
    {
        _cachedSystemMenuItems[windowHandle] = items;
    }

    public IReadOnlyList<SystemMenuItem> GetCachedSystemMenuItems(string windowHandle)
    {
        return _cachedSystemMenuItems.TryGetValue(windowHandle, out var items) ? items : [];
    }

    public bool TryGetSystemMenuWindowHandle(string refId, out string windowHandle)
    {
        return _systemMenuWindows.TryGetValue(refId, out windowHandle!);
    }

    public string RegisterSystemMenuCommand(string windowHandle, int position, uint command, bool isEnabled)
    {
        var refId = $"{windowHandle}systemMenuItem{position}";
        _systemMenuCommands[refId] = (windowHandle, command, isEnabled);
        return refId;
    }

    public bool TryGetSystemMenuCommand(string refId, out string windowHandle, out uint command, out bool isEnabled)
    {
        if (_systemMenuCommands.TryGetValue(refId, out var registration))
        {
            windowHandle = registration.WindowHandle;
            command = registration.Command;
            isEnabled = registration.IsEnabled;
            return true;
        }

        windowHandle = string.Empty;
        command = 0;
        isEnabled = false;
        return false;
    }

    /// <summary>
    /// Register an element and return its ref
    /// </summary>
    public string Register(string windowHandle, AutomationElement element)
    {
        if (!_windowCounters.ContainsKey(windowHandle))
        {
            _windowCounters[windowHandle] = 0;
        }

        var refId = $"{windowHandle}e{++_windowCounters[windowHandle]}";
        _elements[refId] = element;
        _elementWindows[refId] = windowHandle;
        _elementRefs[element] = refId;
        return refId;
    }

    public string RegisterOrGet(string windowHandle, AutomationElement element)
    {
        if (_elementRefs.TryGetValue(element, out var refId)
            && _elementWindows.TryGetValue(refId, out var registeredWindowHandle)
            && registeredWindowHandle == windowHandle)
        {
            return refId;
        }

        return Register(windowHandle, element);
    }

    /// <summary>
    /// Get an element by its ref
    /// </summary>
    public AutomationElement? GetElement(string refId)
    {
        return _elements.TryGetValue(refId, out var element) ? element : null;
    }

    public bool TryGetElement(string refId, out AutomationElement? element)
    {
        return _elements.TryGetValue(refId, out element);
    }

    public bool TryGetElementWindowHandle(string refId, out string windowHandle)
    {
        return _elementWindows.TryGetValue(refId, out windowHandle!);
    }


    /// <summary>
    /// 
    /// </summary>
    public int GetElementCount()
    {
        return _elements.Count + _systemMenuWindows.Count + _systemMenuCommands.Count;
    }
}
