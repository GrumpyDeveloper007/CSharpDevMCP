using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using System.Runtime.InteropServices;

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
        var nativeHandle = GetNativeWindowHandle(window);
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

        var parentNativeHandle = GetNativeWindowHandle(parent);
        if (parentNativeHandle == IntPtr.Zero) return null;

        (string handle, string title, Window window)? topmostModal = null;
        var greatestOwnerDepth = 0;
        foreach (var (handle, title, _) in ListWindows())
        {
            var candidate = GetWindow(handle);
            if (candidate == null || handle == parentHandle) continue;

            var nativeHandle = GetNativeWindowHandle(candidate);
            var owner = GetWindow(nativeHandle, 4);
            if (owner == IntPtr.Zero || IsWindowEnabled(owner)) continue;

            var ownerDepth = 0;
            while (owner != IntPtr.Zero && ownerDepth < 32)
            {
                ownerDepth++;
                if (owner == parentNativeHandle)
                {
                    if (ownerDepth >= greatestOwnerDepth)
                    {
                        greatestOwnerDepth = ownerDepth;
                        topmostModal = (handle, title, candidate);
                    }
                    break;
                }

                owner = GetWindow(owner, 4);
            }
        }

        return topmostModal;
    }

    public List<(string handle, string title, string? processName)> ListWindows()
    {
        var desktop = _automation.GetDesktop();
        var elements = desktop.FindAllChildren(cf => cf.ByControlType(ControlType.Window));
        var windows = elements
            .Select(element => element.AsWindow())
            .Where(window => window != null && !string.IsNullOrEmpty(window.Title))
            .ToList();

        var activeNativeHandles = windows
            .Select(window => GetNativeWindowHandle(window!))
            .Where(nativeHandle => nativeHandle != IntPtr.Zero)
            .ToHashSet();

        foreach (var staleHandle in _windowHandlesByNativeHandle.Keys.Where(handle => !activeNativeHandles.Contains(handle)).ToList())
        {
            _windows.Remove(_windowHandlesByNativeHandle[staleHandle]);
            _windowHandlesByNativeHandle.Remove(staleHandle);
        }

        var result = new List<(string, string, string?)>();
        foreach (var window in windows)
        {
            if (window != null)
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

        var nativeHandle = GetNativeWindowHandle(window);
        return nativeHandle != IntPtr.Zero && nativeHandle == GetForegroundWindow();
    }

    public void CloseWindow(string handle)
    {
        var window = GetWindow(handle) ?? throw new Exception($"Window not found: {handle}");
        window.Close();
        _windows.Remove(handle);
        var nativeHandle = GetNativeWindowHandle(window);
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

    private static IntPtr GetNativeWindowHandle(Window window)
    {
        return new IntPtr(window.Properties.NativeWindowHandle.ValueOrDefault);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindow")]
    private static extern IntPtr GetWindow(IntPtr windowHandle, uint command);

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", EntryPoint = "IsWindowEnabled")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr windowHandle);

}
