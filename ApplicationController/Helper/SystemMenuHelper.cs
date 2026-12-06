using FlaUI.Core.AutomationElements;
using System.Runtime.InteropServices;
using System.Text;

namespace ApplicationController.Helper;

public sealed record SystemMenuItem(string Name, uint Command, bool IsEnabled);

public static class SystemMenuHelper
{
    private const uint WmNcRightButtonUp = 0x00A5;
    private const uint WmSysCommand = 0x0112;
    private const int HtSystemMenu = 3;
    private const uint MfByPosition = 0x0400;
    private const uint MfDisabled = 0x0002;
    private const uint MfGrayed = 0x0001;

    public static string RightClickWindowIcon(Window window, string handle)
    {
        var nativeHandle = GetNativeWindowHandle(window);
        if (nativeHandle == IntPtr.Zero)
        {
            throw new Exception($"Window has no native handle: {handle}");
        }

        if (!GetWindowRect(nativeHandle, out var bounds))
        {
            throw new Exception($"Could not get window bounds: {Marshal.GetLastWin32Error()}");
        }

        window.Focus();
        var x = bounds.Left + 12;
        var y = bounds.Top + 12;
        var coordinates = new IntPtr(unchecked((int)(((uint)(ushort)y << 16) | (ushort)x)));
        if (!PostMessage(nativeHandle, WmNcRightButtonUp, new IntPtr(HtSystemMenu), coordinates))
        {
            throw new Exception($"Could not right-click the window icon: {Marshal.GetLastWin32Error()}");
        }

        return $"Right-clicked the system menu icon for {window.Title}";
    }

    public static List<SystemMenuItem> GetSystemMenuItems(Window window)
    {
        var nativeHandle = GetNativeWindowHandle(window);
        if (nativeHandle == IntPtr.Zero)
        {
            return [];
        }

        var systemMenu = GetSystemMenu(nativeHandle, false);
        if (systemMenu == IntPtr.Zero)
        {
            return [];
        }

        var items = new List<SystemMenuItem>();
        var itemCount = GetMenuItemCount(systemMenu);
        for (var position = 0; position < itemCount; position++)
        {
            var command = GetMenuItemId(systemMenu, (uint)position);
            if (command == uint.MaxValue)
            {
                continue;
            }

            var name = new StringBuilder(512);
            if (GetMenuString(systemMenu, (uint)position, name, name.Capacity, MfByPosition) == 0)
            {
                continue;
            }

            var state = GetMenuState(systemMenu, (uint)position, MfByPosition);
            var isEnabled = state != uint.MaxValue && (state & (MfDisabled | MfGrayed)) == 0;
            items.Add(new SystemMenuItem(name.ToString(), command, isEnabled));
        }

        return items;
    }

    public static string ExecuteSystemMenuCommand(Window window, string handle, uint command)
    {
        var nativeHandle = GetNativeWindowHandle(window);
        if (nativeHandle == IntPtr.Zero)
        {
            throw new Exception($"Window has no native handle: {handle}");
        }

        window.Focus();
        if (!PostMessage(nativeHandle, WmSysCommand, new IntPtr(unchecked((int)command)), IntPtr.Zero))
        {
            throw new Exception($"Could not execute system menu command 0x{command:X}: {Marshal.GetLastWin32Error()}");
        }

        return $"Executed system menu command 0x{command:X} for {window.Title}";
    }

    private static IntPtr GetNativeWindowHandle(Window window)
    {
        return new IntPtr(window.Properties.NativeWindowHandle.ValueOrDefault);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetSystemMenu(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool bRevert);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetMenuItemCount(IntPtr hMenu);

    [DllImport("user32.dll", EntryPoint = "GetMenuItemID", SetLastError = true)]
    private static extern uint GetMenuItemId(IntPtr hMenu, uint uPos);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetMenuString(IntPtr hMenu, uint uIDItem, StringBuilder lpString, int cchMax, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetMenuState(IntPtr hMenu, uint uId, uint uFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
