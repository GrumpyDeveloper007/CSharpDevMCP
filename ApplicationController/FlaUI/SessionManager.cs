using ApplicationController.FlaUI.Helper;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace ApplicationController.FlaUI;

/// <summary>
/// Manages UI Automation sessions and launched applications
/// </summary>
public class SessionManager : IDisposable
{
    private readonly UIA3Automation _automation;
    private readonly Dictionary<string, Application> _applications = [];
    private readonly Dictionary<string, Window> _windows = [];
    private readonly Dictionary<IntPtr, string> _windowHandlesByNativeHandle = [];
    private readonly Dictionary<string, IntPtr> _nativeWindowHandlesByHandle = [];
    private readonly Dictionary<string, int> _processIdsByHandle = [];
    private readonly Dictionary<IntPtr, string> _windowTitlesByNativeHandle = [];
    private int _windowCounter = 0;

    public SessionManager()
    {
        _automation = new UIA3Automation();
    }

    private string RegisterWindow(IntPtr nativeHandle, int processId)
    {
        if (_windowHandlesByNativeHandle.TryGetValue(nativeHandle, out var existingHandle))
        {
            _nativeWindowHandlesByHandle[existingHandle] = nativeHandle;
            _processIdsByHandle[existingHandle] = processId;
            return existingHandle;
        }

        var handle = $"w{++_windowCounter}";
        _windowHandlesByNativeHandle[nativeHandle] = handle;
        _nativeWindowHandlesByHandle[handle] = nativeHandle;
        _processIdsByHandle[handle] = processId;
        return handle;
    }

    public Window? GetWindow(string? handle)
    {
        if (string.IsNullOrEmpty(handle)) return null;
        if (!_nativeWindowHandlesByHandle.TryGetValue(handle, out var nativeHandle)
            || !WindowInteropHelper.IsWindowResponsive(nativeHandle))
        {
            return null;
        }

        if (_windows.TryGetValue(handle, out var window)) return window;

        window = _automation.FromHandle(nativeHandle).AsWindow();
        _windows[handle] = window;
        return window;
    }

    public bool IsWindowResponsive(string handle)
    {
        return _nativeWindowHandlesByHandle.TryGetValue(handle, out var nativeHandle)
            && WindowInteropHelper.IsWindowResponsive(nativeHandle);
    }

    public (string handle, string title, Window window)? GetTopmostModalChildWindow(string parentHandle)
    {
        var parent = GetWindow(parentHandle);
        if (parent == null) return null;

        var parentNativeHandle = WindowInteropHelper.GetNativeWindowHandle(parent);
        if (parentNativeHandle == IntPtr.Zero) return null;

        (string handle, string title, Window window)? topmostModal = null;
        (string handle, string title, Window window)? foregroundModal = null;
        var foregroundHandle = WindowInteropHelper.GetForegroundWindow();
        var greatestOwnerDepth = 0;
        foreach (var (handle, title, _) in ListWindows())
        {
            var candidate = GetWindow(handle);
            if (candidate == null || handle == parentHandle) continue;

            var nativeHandle = WindowInteropHelper.GetNativeWindowHandle(candidate);
            if (nativeHandle == IntPtr.Zero) continue;

            var owner = WindowInteropHelper.GetWindow(nativeHandle, 4);
            if (owner == IntPtr.Zero || WindowInteropHelper.IsWindowEnabled(owner)) continue;

            var ownerDepth = 0;
            while (owner != IntPtr.Zero && ownerDepth < 32)
            {
                ownerDepth++;
                if (owner == parentNativeHandle)
                {
                    if (nativeHandle == foregroundHandle)
                    {
                        foregroundModal = (handle, title, candidate);
                    }

                    if (ownerDepth >= greatestOwnerDepth)
                    {
                        greatestOwnerDepth = ownerDepth;
                        topmostModal = (handle, title, candidate);
                    }
                    break;
                }

                owner = WindowInteropHelper.GetWindow(owner, 4);
            }
        }

        return foregroundModal ?? topmostModal;
    }

    public (string handle, string title, Window window)? GetTopmostPopupWindow(string parentHandle)
    {
        var parent = GetWindow(parentHandle);
        if (parent == null) return null;

        var parentNativeHandle = WindowInteropHelper.GetNativeWindowHandle(parent);
        if (parentNativeHandle == IntPtr.Zero) return null;

        var candidates = GetWindowsForProcess(parentHandle)
            .Where(candidate => candidate.handle != parentHandle)
            .Where(candidate =>
            {
                var nativeHandle = WindowInteropHelper.GetNativeWindowHandle(candidate.window);
                return nativeHandle != IntPtr.Zero && WindowInteropHelper.IsWindowVisible(nativeHandle);
            })
            .ToList();

        var foregroundHandle = WindowInteropHelper.GetForegroundWindow();
        var foregroundWindow = candidates.FirstOrDefault(candidate =>
            WindowInteropHelper.GetNativeWindowHandle(candidate.window) == foregroundHandle);
        if (foregroundWindow.window != null) return foregroundWindow;

        foreach (var candidate in candidates)
        {
            var owner = WindowInteropHelper.GetWindow(WindowInteropHelper.GetNativeWindowHandle(candidate.window), 4);
            for (var depth = 0; owner != IntPtr.Zero && depth < 32; depth++)
            {
                if (owner == parentNativeHandle) return candidate;
                owner = WindowInteropHelper.GetWindow(owner, 4);
            }
        }

        return null;
    }

    public List<(string handle, string title, Window window)> GetWindowsForProcess(string parentHandle)
    {
        if (!IsWindowResponsive(parentHandle)
            || !_processIdsByHandle.TryGetValue(parentHandle, out var processId)
            || processId <= 0)
        {
            return [];
        }

        return ListWindowDetails()
            .Where(candidate => _processIdsByHandle.TryGetValue(candidate.handle, out var candidateProcessId)
                && candidateProcessId == processId)
            .Select(candidate => (candidate.handle, candidate.title, window: GetWindow(candidate.handle)))
            .Where(candidate => candidate.window != null)
            .Select(candidate => (candidate.handle, candidate.title, candidate.window!))
            .ToList();
    }

    public List<(string handle, string title, string? processName)> ListWindows()
    {
        return ListWindowDetails()
            .Select(window => (window.handle, window.title, window.processName))
            .ToList();
    }

    public List<(string handle, string title, string? processName, bool isResponsive)> ListWindowDetails()
    {
        var nativeHandles = WindowInteropHelper.GetTopLevelWindowHandles();

        var activeNativeHandles = nativeHandles.ToHashSet();

        foreach (var staleHandle in _windowHandlesByNativeHandle.Keys.Where(handle => !activeNativeHandles.Contains(handle)).ToList())
        {
            var registeredHandle = _windowHandlesByNativeHandle[staleHandle];
            _windows.Remove(registeredHandle);
            _nativeWindowHandlesByHandle.Remove(registeredHandle);
            _processIdsByHandle.Remove(registeredHandle);
            _windowHandlesByNativeHandle.Remove(staleHandle);
            _windowTitlesByNativeHandle.Remove(staleHandle);
        }

        var result = new List<(string, string, string?, bool)>();
        foreach (var nativeHandle in nativeHandles)
        {
            var threadId = WindowInteropHelper.GetWindowThreadProcessId(nativeHandle, out var nativeProcessId);
            if (threadId == 0) continue;

            var isResponsive = WindowInteropHelper.IsWindowResponsive(nativeHandle);
            var title = !isResponsive && nativeProcessId == (uint)Environment.ProcessId
                && _windowTitlesByNativeHandle.TryGetValue(nativeHandle, out var cachedTitle)
                    ? cachedTitle
                    : WindowInteropHelper.GetWindowTitle(nativeHandle, nativeProcessId, isResponsive);
            if (string.IsNullOrEmpty(title)) continue;

            if (nativeProcessId <= int.MaxValue)
                _windowTitlesByNativeHandle[nativeHandle] = title;

            var processId = nativeProcessId <= int.MaxValue ? (int)nativeProcessId : 0;
            var handle = RegisterWindow(nativeHandle, processId);
            string? processName = null;
            try
            {
                if (processId > 0) processName = System.Diagnostics.Process.GetProcessById(processId).ProcessName;
            }
            catch { }

            result.Add((handle, title, processName, isResponsive));
        }
        return result;
    }

    public void FocusWindow(string handle)
    {
        var window = GetWindow(handle) ?? throw new Exception($"Window not found: {handle}");
        window.Focus();
    }

    public bool IsWindowActive(string handle)
    {
        var window = GetWindow(handle);
        if (window == null) return false;

        var nativeHandle = WindowInteropHelper.GetNativeWindowHandle(window);
        return nativeHandle != IntPtr.Zero && nativeHandle == WindowInteropHelper.GetForegroundWindow();
    }

    public void CloseWindow(string handle)
    {
        var window = GetWindow(handle) ?? throw new Exception($"Window not found: {handle}");
        _nativeWindowHandlesByHandle.TryGetValue(handle, out var nativeHandle);
        window.Close();
        _windows.Remove(handle);
        if (nativeHandle != IntPtr.Zero)
        {
            _windowHandlesByNativeHandle.Remove(nativeHandle);
            _windowTitlesByNativeHandle.Remove(nativeHandle);
        }
        _nativeWindowHandlesByHandle.Remove(handle);
        _processIdsByHandle.Remove(handle);
    }

    public void Dispose()
    {
        foreach (var app in _applications.Values)
        {
            try { app.Close(); } catch { }
        }
        _applications.Clear();
        _windows.Clear();
        _windowHandlesByNativeHandle.Clear();
        _nativeWindowHandlesByHandle.Clear();
        _processIdsByHandle.Clear();
        _windowTitlesByNativeHandle.Clear();
        _automation.Dispose();
    }
}
