using System;

namespace WindowHider
{
    /// <summary>Brings a window to the foreground even when Windows' foreground lock is active.</summary>
    public static class WindowActivation
    {
        public static void ForceForeground(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;
            if (NativeMethods.SetForegroundWindow(hWnd)) return;

            IntPtr foreground = NativeMethods.GetForegroundWindow();
            uint pid;
            uint foregroundThread = foreground == IntPtr.Zero ? 0 : NativeMethods.GetWindowThreadProcessId(foreground, out pid);
            uint currentThread = NativeMethods.GetCurrentThreadId();
            uint targetThread = NativeMethods.GetWindowThreadProcessId(hWnd, out pid);

            bool attachedForeground = false;
            bool attachedTarget = false;
            try
            {
                if (foregroundThread != 0 && foregroundThread != currentThread)
                    attachedForeground = NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);
                if (targetThread != 0 && targetThread != currentThread && targetThread != foregroundThread)
                    attachedTarget = NativeMethods.AttachThreadInput(currentThread, targetThread, true);
                NativeMethods.BringWindowToTop(hWnd);
                NativeMethods.SetForegroundWindow(hWnd);
            }
            finally
            {
                if (attachedTarget) NativeMethods.AttachThreadInput(currentThread, targetThread, false);
                if (attachedForeground) NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
            }
        }
    }
}
