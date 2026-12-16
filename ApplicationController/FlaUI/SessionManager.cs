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
    private int _windowCounter = 0;

    public SessionManager()
    {
        _automation = new UIA3Automation();
    }

    public string RegisterWindow(Window window)
    {
        var nativeHandle = WindowInteropHelper.GetNativeWindowHandle(window);
        if (nativeHandle != IntPtr.Zero && _windowHandlesByNativeHandle.TryGetValue(nativeHandle, out var existingHandle))
        {
            _windows[existingHandle] = window;
            return existingHandle;
        }

        var handle = $"w{++_windowCounter}";
        _windows[handle] = window;
        if (nativeHandle != IntPtr.Zero)
        {
            _windowHandlesByNativeHandle[nativeHandle] = handle;
        }

        return handle;
    }

    public Window? GetWindow(string handle)
    {
        return _windows.TryGetValue(handle, out var window) ? window : null;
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
        var parent = GetWindow(parentHandle);
        if (parent == null) return [];

        var processId = parent.Properties.ProcessId.ValueOrDefault;
        if (processId <= 0) return [];

        return GetTopLevelWindows()
            .Where(window => window.Properties.ProcessId.ValueOrDefault == processId)
            .Select(window => (handle: RegisterWindow(window), title: window.Title, window))
            .ToList();
    }

    public List<(string handle, string title, string? processName)> ListWindows()
    {
        var windows = GetTopLevelWindows();

        var activeNativeHandles = windows
            .Select(WindowInteropHelper.GetNativeWindowHandle)
            .Where(nativeHandle => nativeHandle != IntPtr.Zero)
            .ToHashSet();

        foreach (var staleHandle in _windowHandlesByNativeHandle.Keys.Where(handle => !activeNativeHandles.Contains(handle)).ToList())
        {
            _windows.Remove(_windowHandlesByNativeHandle[staleHandle]);
            _windowHandlesByNativeHandle.Remove(staleHandle);
        }

        var result = new List<(string, string, string?)>();
        foreach (var window in windows.Where(window => !string.IsNullOrEmpty(window.Title)))
        {
            var handle = RegisterWindow(window);
            string? processName = null;
            try
            {
                processName = window.Properties.ProcessId.TryGetValue(out var pid)
                    ? System.Diagnostics.Process.GetProcessById(pid).ProcessName
                    : null;
            }
            catch { }

            result.Add((handle, window.Title, processName));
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
        window.Close();
        _windows.Remove(handle);
        var nativeHandle = WindowInteropHelper.GetNativeWindowHandle(window);
        if (nativeHandle != IntPtr.Zero)
        {
            _windowHandlesByNativeHandle.Remove(nativeHandle);
        }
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
        _automation.Dispose();
    }

    private List<Window> GetTopLevelWindows()
    {
        return _automation.GetDesktop()
            .FindAllChildren(cf => cf.ByControlType(ControlType.Window))
            .Select(element => element.AsWindow())
            .Where(window => window != null)
            .Cast<Window>()
            .ToList();
    }
}
