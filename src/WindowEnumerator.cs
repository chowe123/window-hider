using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowHider
{
    public class WindowInfo
    {
        public IntPtr Handle { get; set; }
        public string Title { get; set; }
        public string ClassName { get; set; }
        public uint ProcessId { get; set; }
        public string ProcessName { get; set; }

        public override string ToString()
        {
            return Title + " \u2014 " + ProcessName;
        }
    }

    /// <summary>
    /// Enumerates visible, titled, top-level application windows (the kind that
    /// normally own a taskbar button). Shell surfaces such as the desktop and
    /// taskbar itself are never returned.
    /// </summary>
    public static class WindowEnumerator
    {
        private static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "Windows.UI.Core.CoreWindow", "MultitaskingViewFrame", "ForegroundStaging"
        };

        public static uint CurrentProcessId
        {
            get { return (uint)Process.GetCurrentProcess().Id; }
        }

        /// <summary>
        /// Returns open windows, excluding windows owned by excludedProcessId (pass 0 for none).
        /// </summary>
        public static List<WindowInfo> GetOpenWindows(uint excludedProcessId)
        {
            List<WindowInfo> result = new List<WindowInfo>();
            Dictionary<uint, string> processNames = new Dictionary<uint, string>();

            NativeMethods.EnumWindowsProc callback = delegate(IntPtr hWnd, IntPtr lParam)
            {
                WindowInfo info = Describe(hWnd, processNames);
                if (info != null && info.ProcessId != excludedProcessId) result.Add(info);
                return true;
            };
            NativeMethods.EnumWindows(callback, IntPtr.Zero);
            GC.KeepAlive(callback);

            result.Sort(delegate(WindowInfo a, WindowInfo b)
            {
                int byProcess = StringComparer.OrdinalIgnoreCase.Compare(a.ProcessName, b.ProcessName);
                if (byProcess != 0) return byProcess;
                return StringComparer.OrdinalIgnoreCase.Compare(a.Title, b.Title);
            });
            return result;
        }

        private static WindowInfo Describe(IntPtr hWnd, Dictionary<uint, string> processNames)
        {
            if (!NativeMethods.IsWindowVisible(hWnd)) return null;
            if (IsCloaked(hWnd)) return null;

            long exStyle = NativeMethods.GetWindowLongPtr(hWnd, NativeMethods.GWL_EXSTYLE);
            bool isTool = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
            bool isApp = (exStyle & NativeMethods.WS_EX_APPWINDOW) != 0;
            if (isTool && !isApp) return null;

            string title = ReadTitle(hWnd);
            if (title.Length == 0) return null;

            string className = ReadClassName(hWnd);
            if (ShellClasses.Contains(className)) return null;

            uint processId;
            NativeMethods.GetWindowThreadProcessId(hWnd, out processId);
            if (processId == 0) return null;

            string processName = GetProcessName(processId, processNames);
            if (processName == null) return null;

            // Store-app frames are owned by ApplicationFrameHost.exe. Resolve the real
            // hosted app process so an app rule (for example "SystemSettings.exe")
            // targets only that app instead of every open store-app window.
            ResolveHostedAppProcess(hWnd, className, ref processId, ref processName, processNames);

            WindowInfo info = new WindowInfo();
            info.Handle = hWnd;
            info.Title = title;
            info.ClassName = className;
            info.ProcessId = processId;
            info.ProcessName = processName;
            return info;
        }

        private static string GetProcessName(uint processId, Dictionary<uint, string> cache)
        {
            string processName;
            if (!cache.TryGetValue(processId, out processName))
            {
                processName = ReadProcessName(processId);
                cache[processId] = processName;
            }
            return processName;
        }

        private static void ResolveHostedAppProcess(IntPtr hWnd, string className, ref uint processId,
                                                    ref string processName, Dictionary<uint, string> cache)
        {
            if (!string.Equals(className, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase)) return;
            if (!string.Equals(processName, "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return;

            uint hostedProcessId = 0;
            uint frameProcessId = processId;
            NativeMethods.EnumWindowsProc callback = delegate(IntPtr child, IntPtr lParam)
            {
                string childClass = ReadClassName(child);
                if (string.Equals(childClass, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase))
                {
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(child, out pid);
                    if (pid != 0 && pid != frameProcessId)
                    {
                        hostedProcessId = pid;
                        return false;
                    }
                }
                return true;
            };
            NativeMethods.EnumChildWindows(hWnd, callback, IntPtr.Zero);
            GC.KeepAlive(callback);

            if (hostedProcessId == 0) return;
            string hostedName = GetProcessName(hostedProcessId, cache);
            if (hostedName != null && !string.Equals(hostedName, "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                processId = hostedProcessId;
                processName = hostedName;
            }
        }

        private static string ReadTitle(IntPtr hWnd)
        {
            int length = NativeMethods.GetWindowTextLength(hWnd);
            if (length <= 0) return "";
            StringBuilder buffer = new StringBuilder(length + 2);
            NativeMethods.GetWindowText(hWnd, buffer, buffer.Capacity);
            return buffer.ToString().Trim();
        }

        private static string ReadClassName(IntPtr hWnd)
        {
            StringBuilder buffer = new StringBuilder(256);
            NativeMethods.GetClassName(hWnd, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        private static string ReadProcessName(uint processId)
        {
            try
            {
                using (Process process = Process.GetProcessById((int)processId))
                {
                    string name = process.ProcessName;
                    if (string.IsNullOrEmpty(name)) return null;
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
                    return name;
                }
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }

        private static bool IsCloaked(IntPtr hWnd)
        {
            try
            {
                int cloaked;
                int hr = NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int));
                return hr == 0 && cloaked != 0;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }
    }
}
