using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowHider
{
    /// <summary>
    /// Owns a hidden message window that receives WM_HOTKEY for one global shortcut.
    /// </summary>
    public class HotkeyManager : NativeWindow, IDisposable
    {
        private const int HotkeyId = 0x4844;
        private const int ErrorHotkeyAlreadyRegistered = 1409;

        private bool registered;
        private HotkeySpec current;

        public event EventHandler HotkeyPressed;

        public HotkeyManager()
        {
            CreateHandle(new CreateParams());
        }

        public HotkeySpec Current { get { return current; } }
        public bool IsRegistered { get { return registered; } }

        public bool Register(HotkeySpec spec, out string error)
        {
            error = null;
            Unregister();

            if (spec == null || !spec.IsValid)
            {
                error = "That shortcut is not valid. Use Ctrl, Alt or Win plus another key.";
                return false;
            }

            uint modifiers = spec.Modifiers | HotkeySpec.ModNoRepeat;
            if (!NativeMethods.RegisterHotKey(Handle, HotkeyId, modifiers, (uint)spec.Key))
            {
                int code = Marshal.GetLastWin32Error();
                if (code == ErrorHotkeyAlreadyRegistered)
                    error = spec.DisplayString + " is already in use by another program. Choose a different shortcut.";
                else
                    error = "Windows could not register " + spec.DisplayString + " (error " + code + "). Choose a different shortcut.";
                return false;
            }

            registered = true;
            current = spec;
            return true;
        }

        public void Unregister()
        {
            if (!registered) return;
            NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            registered = false;
        }

        /// <summary>Checks whether a shortcut can be registered right now, without keeping it registered.</summary>
        public static bool TestRegistration(HotkeySpec spec, out string error)
        {
            error = null;
            if (spec == null || !spec.IsValid)
            {
                error = "That shortcut is not valid. Use Ctrl, Alt or Win plus another key.";
                return false;
            }

            NativeWindow probe = new NativeWindow();
            probe.CreateHandle(new CreateParams());
            try
            {
                uint modifiers = spec.Modifiers | HotkeySpec.ModNoRepeat;
                if (NativeMethods.RegisterHotKey(probe.Handle, HotkeyId, modifiers, (uint)spec.Key))
                {
                    NativeMethods.UnregisterHotKey(probe.Handle, HotkeyId);
                    return true;
                }
                int code = Marshal.GetLastWin32Error();
                if (code == ErrorHotkeyAlreadyRegistered)
                    error = spec.DisplayString + " is already in use by another program. Choose a different shortcut.";
                else
                    error = "Windows could not register " + spec.DisplayString + " (error " + code + "). Choose a different shortcut.";
                return false;
            }
            finally
            {
                probe.DestroyHandle();
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                EventHandler handler = HotkeyPressed;
                if (handler != null) handler(this, EventArgs.Empty);
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Unregister();
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }
}
