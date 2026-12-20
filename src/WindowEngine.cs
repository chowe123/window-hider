using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace WindowHider
{
    public class HiddenWindowRecord
    {
        public IntPtr Handle { get; set; }
        public WindowInfo Info { get; set; }
        public WINDOWPLACEMENT Placement { get; set; }

        public bool WasMinimized { get { return Placement.showCmd == NativeMethods.SW_SHOWMINIMIZED; } }
        public bool WasMaximized { get { return Placement.showCmd == NativeMethods.SW_SHOWMAXIMIZED; } }
    }

    /// <summary>
    /// Hides matching top-level windows with ShowWindow(SW_HIDE). SW_HIDE removes
    /// the window and its taskbar button entirely (unlike minimizing, which leaves
    /// it on the taskbar). Enough state is kept to restore each window and its
    /// normal/maximized/minimized state on the next hotkey press.
    /// </summary>
    public class WindowHiderEngine
    {
        private readonly List<HiddenWindowRecord> hidden = new List<HiddenWindowRecord>();
        private IntPtr lastForeground = IntPtr.Zero;
        private readonly uint ownProcessId;

        public WindowHiderEngine() : this(WindowEnumerator.CurrentProcessId)
        {
        }

        public WindowHiderEngine(uint ownProcessId)
        {
            this.ownProcessId = ownProcessId;
        }

        public int HiddenCount
        {
            get { Prune(); return hidden.Count; }
        }

        public bool HasHiddenWindows
        {
            get { return HiddenCount > 0; }
        }

        public IList<HiddenWindowRecord> HiddenWindows
        {
            get { Prune(); return hidden.AsReadOnly(); }
        }

        /// <summary>Hides every open window matching at least one rule. Returns how many were hidden.</summary>
        public int HideMatching(IList<TargetRule> rules)
        {
            Prune();
            if (rules == null || rules.Count == 0) return 0;

            List<WindowInfo> open = WindowEnumerator.GetOpenWindows(ownProcessId);
            List<WindowInfo> matches = new List<WindowInfo>();
            foreach (WindowInfo window in open)
            {
                if (window.ProcessId == ownProcessId) continue;
                foreach (TargetRule rule in rules)
                {
                    if (rule != null && rule.Matches(window))
                    {
                        matches.Add(window);
                        break;
                    }
                }
            }
            if (matches.Count == 0) return 0;

            IntPtr foreground = NativeMethods.GetForegroundWindow();
            int count = 0;
            foreach (WindowInfo window in matches)
            {
                if (!NativeMethods.IsWindow(window.Handle) || !NativeMethods.IsWindowVisible(window.Handle))
                    continue;

                WINDOWPLACEMENT placement = new WINDOWPLACEMENT();
                placement.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                if (!NativeMethods.GetWindowPlacement(window.Handle, ref placement))
                    placement.showCmd = NativeMethods.SW_SHOWNORMAL;

                NativeMethods.ShowWindow(window.Handle, NativeMethods.SW_HIDE);
                if (!NativeMethods.IsWindowVisible(window.Handle))
                {
                    HiddenWindowRecord record = new HiddenWindowRecord();
                    record.Handle = window.Handle;
                    record.Info = window;
                    record.Placement = placement;
                    hidden.Add(record);
                    count++;
                    if (window.Handle == foreground) lastForeground = foreground;
                }
            }
            return count;
        }

        /// <summary>Shows every window currently hidden by this engine. Returns how many were restored.</summary>
        public int RestoreAll()
        {
            Prune();
            if (hidden.Count == 0)
            {
                lastForeground = IntPtr.Zero;
                return 0;
            }

            IntPtr activate = IntPtr.Zero;
            if (lastForeground != IntPtr.Zero)
            {
                foreach (HiddenWindowRecord record in hidden)
                {
                    if (record.Handle == lastForeground) { activate = record.Handle; break; }
                }
            }
            if (activate == IntPtr.Zero)
            {
                // Prefer a non-minimized window as the one that receives focus.
                for (int i = hidden.Count - 1; i >= 0; i--)
                {
                    if (!hidden[i].WasMinimized) { activate = hidden[i].Handle; break; }
                }
                if (activate == IntPtr.Zero) activate = hidden[hidden.Count - 1].Handle;
            }

            int restored = 0;
            foreach (HiddenWindowRecord record in hidden)
            {
                if (record.Handle == activate) continue;
                if (RestoreOne(record, false)) restored++;
            }
            foreach (HiddenWindowRecord record in hidden)
            {
                if (record.Handle != activate) continue;
                if (RestoreOne(record, true)) restored++;
            }

            hidden.Clear();
            lastForeground = IntPtr.Zero;
            return restored;
        }

        private static bool RestoreOne(HiddenWindowRecord record, bool activate)
        {
            IntPtr hWnd = record.Handle;
            if (!NativeMethods.IsWindow(hWnd)) return false;

            if (record.WasMinimized)
            {
                // Return minimized windows to the taskbar without popping them up.
                NativeMethods.ShowWindow(hWnd, activate ? NativeMethods.SW_SHOWMINIMIZED : NativeMethods.SW_SHOWMINNOACTIVE);
            }
            else
            {
                // Make it visible without activating, then restore normal/maximized placement.
                NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOWNA);
                WINDOWPLACEMENT placement = record.Placement;
                placement.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                placement.showCmd = record.WasMaximized ? NativeMethods.SW_SHOWMAXIMIZED : NativeMethods.SW_SHOWNORMAL;
                NativeMethods.SetWindowPlacement(hWnd, ref placement);

                if (activate)
                {
                    // SW_SHOW* activates the window; this is what brings it back in front.
                    NativeMethods.ShowWindow(hWnd, record.WasMaximized ? NativeMethods.SW_SHOWMAXIMIZED : NativeMethods.SW_SHOW);
                }
            }

            if (activate) WindowActivation.ForceForeground(hWnd);
            return NativeMethods.IsWindowVisible(hWnd);
        }

        /// <summary>Drops records for windows that were closed or shown by something other than us.</summary>
        private void Prune()
        {
            for (int i = hidden.Count - 1; i >= 0; i--)
            {
                IntPtr hWnd = hidden[i].Handle;
                if (!NativeMethods.IsWindow(hWnd) || NativeMethods.IsWindowVisible(hWnd))
                {
                    if (hWnd == lastForeground) lastForeground = IntPtr.Zero;
                    hidden.RemoveAt(i);
                }
            }
            if (hidden.Count == 0) lastForeground = IntPtr.Zero;
        }
    }
}
