using FlaUI.Core.AutomationElements;
using System.Runtime.InteropServices;
using System.Text;

namespace ApplicationController.FlaUI.Helper
{
    internal static class WindowInteropHelper
    {
        private const uint WmNull = 0x0000;
        private const uint WmGetText = 0x000D;
        private const uint SmtoAbortIfHung = 0x0002;
        private const uint ResponsivenessTimeoutMilliseconds = 500;

        private delegate bool EnumWindowsCallback(IntPtr windowHandle, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "EnumWindows")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "IsWindow")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindow(IntPtr windowHandle);

        [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
        public static extern uint GetWindowThreadProcessId(IntPtr windowHandle, out uint processId);

        [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr windowHandle);

        [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr windowHandle, StringBuilder text, int maxCount);

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr windowHandle,
            uint message,
            IntPtr wParam,
            IntPtr lParam,
            uint flags,
            uint timeout,
            out IntPtr result);

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr windowHandle,
            uint message,
            IntPtr wParam,
            StringBuilder lParam,
            uint flags,
            uint timeout,
            out IntPtr result);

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

        public static List<IntPtr> GetTopLevelWindowHandles()
        {
            var handles = new List<IntPtr>();
            EnumWindows((windowHandle, _) =>
            {
                handles.Add(windowHandle);
                return true;
            }, IntPtr.Zero);
            return handles;
        }

        public static bool IsWindowResponsive(IntPtr windowHandle)
        {
            return windowHandle != IntPtr.Zero
                && IsWindow(windowHandle)
                && SendMessageTimeout(
                    windowHandle,
                    WmNull,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    SmtoAbortIfHung,
                    ResponsivenessTimeoutMilliseconds,
                    out _) != IntPtr.Zero;
        }

        public static string GetWindowTitle(IntPtr windowHandle, uint processId, bool isResponsive)
        {
            if ((processId != (uint)Environment.ProcessId && processId != 0) || isResponsive)
            {
                var length = GetWindowTextLength(windowHandle);
                if (length <= 0) return string.Empty;

                var text = new StringBuilder(length + 1);
                GetWindowText(windowHandle, text, text.Capacity);
                return text.ToString();
            }

            const int capacity = 1024;
            var buffer = new StringBuilder(capacity);
            var succeeded = SendMessageTimeout(
                windowHandle,
                WmGetText,
                (IntPtr)capacity,
                buffer,
                SmtoAbortIfHung,
                ResponsivenessTimeoutMilliseconds,
                out _) != IntPtr.Zero;
            return succeeded ? buffer.ToString() : string.Empty;
        }

        public static IntPtr GetNativeWindowHandle(Window window)
        {
            return new IntPtr(window.Properties.NativeWindowHandle.ValueOrDefault);
        }
    }
}
