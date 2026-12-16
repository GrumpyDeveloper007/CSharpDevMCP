using FlaUI.Core.AutomationElements;
using System.Runtime.InteropServices;

namespace ApplicationController.FlaUI.Helper
{
    internal static class WindowInteropHelper
    {

        [DllImport("user32.dll", EntryPoint = "GetWindow")]
        public static extern IntPtr GetWindow(IntPtr windowHandle, uint command);

        [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", EntryPoint = "IsWindowEnabled")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowEnabled(IntPtr windowHandle);

        [DllImport("user32.dll", EntryPoint = "IsWindowVisible")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr windowHandle);

        public static IntPtr GetNativeWindowHandle(Window window)
        {
            return new IntPtr(window.Properties.NativeWindowHandle.ValueOrDefault);
        }
    }
}
