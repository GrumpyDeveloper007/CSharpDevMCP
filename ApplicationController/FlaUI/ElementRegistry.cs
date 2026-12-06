using ApplicationController.Helper;
using FlaUI.Core.AutomationElements;

namespace ApplicationController.FlaUI;

/// <summary>
/// Maps element refs (like "w1e5") to AutomationElements
/// Refs are scoped to windows and regenerated on each snapshot
/// </summary>
public class ElementRegistry
{
    private readonly Dictionary<string, AutomationElement> _elements = [];
    private readonly Dictionary<string, int> _windowCounters = [];
    private readonly Dictionary<string, string> _systemMenuWindows = [];
    private readonly Dictionary<string, (string WindowHandle, uint Command, bool IsEnabled)> _systemMenuCommands = [];
    private readonly Dictionary<string, List<SystemMenuItem>> _cachedSystemMenuItems = [];

    /// <summary>
    /// Clear all elements for a window (called before new snapshot)
    /// </summary>
    public void ClearWindow(string windowHandle)
    {
        var prefix = windowHandle + "e";
        var keysToRemove = _elements.Keys.Where(k => k.StartsWith(prefix)).ToList();
        foreach (var key in keysToRemove)
        {
            _elements.Remove(key);
        }
        var systemMenuPrefix = $"{windowHandle}systemMenu";
        _systemMenuWindows.Remove(systemMenuPrefix);
        foreach (var key in _systemMenuCommands.Keys.Where(k => k.StartsWith(systemMenuPrefix)).ToList())
        {
            _systemMenuCommands.Remove(key);
        }
        _windowCounters[windowHandle] = 0;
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
        return refId;
    }

    /// <summary>
    /// Get an element by its ref
    /// </summary>
    public AutomationElement? GetElement(string refId)
    {
        return _elements.TryGetValue(refId, out var element) ? element : null;
    }


    /// <summary>
    /// 
    /// </summary>
    public int GetElementCount()
    {
        return _elements.Count + _systemMenuWindows.Count + _systemMenuCommands.Count;
    }
}
