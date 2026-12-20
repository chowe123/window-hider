using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowHider
{
    /// <summary>Manages the per-user "Start with Windows" registry entry.</summary>
    public static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "WindowHider";

        public static bool IsEnabledForCurrentExecutable()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
            {
                if (key == null) return false;
                string value = key.GetValue(ValueName) as string;
                return string.Equals(value, ExpectedCommand(), StringComparison.OrdinalIgnoreCase);
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (key == null) throw new InvalidOperationException("Could not open the Windows startup registry key.");
                if (enabled) key.SetValue(ValueName, ExpectedCommand(), RegistryValueKind.String);
                else key.DeleteValue(ValueName, false);
            }
        }

        private static string ExpectedCommand()
        {
            return "\"" + Path.GetFullPath(Application.ExecutablePath) + "\"";
        }
    }
}
