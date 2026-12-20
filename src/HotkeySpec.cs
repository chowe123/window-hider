using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace WindowHider
{
    /// <summary>
    /// A keyboard shortcut: modifier flags (Win32 MOD_*) plus a virtual key.
    /// </summary>
    public sealed class HotkeySpec : IEquatable<HotkeySpec>
    {
        public const uint ModAlt = 0x0001;
        public const uint ModControl = 0x0002;
        public const uint ModShift = 0x0004;
        public const uint ModWin = 0x0008;
        public const uint ModNoRepeat = 0x4000;
        public const uint AllowedModifiers = ModAlt | ModControl | ModShift | ModWin;

        public uint Modifiers { get; private set; }
        public Keys Key { get; private set; }

        public HotkeySpec(uint modifiers, Keys key)
            : this((int)modifiers, (int)key)
        {
        }

        public HotkeySpec(int modifiers, int key)
        {
            Modifiers = ((uint)modifiers) & AllowedModifiers;
            Key = ((Keys)key) & Keys.KeyCode;
        }

        public static HotkeySpec Default
        {
            get { return new HotkeySpec(ModControl | ModAlt, Keys.H); }
        }

        public bool IsValid
        {
            get
            {
                return Key != Keys.None && !IsModifierKey(Key) &&
                       (Modifiers & (ModControl | ModAlt | ModWin)) != 0;
            }
        }

        public string DisplayString
        {
            get
            {
                List<string> parts = new List<string>();
                if ((Modifiers & ModControl) != 0) parts.Add("Ctrl");
                if ((Modifiers & ModAlt) != 0) parts.Add("Alt");
                if ((Modifiers & ModShift) != 0) parts.Add("Shift");
                if ((Modifiers & ModWin) != 0) parts.Add("Win");
                parts.Add(KeyToDisplayName(Key));
                return string.Join("+", parts.ToArray());
            }
        }

        public static bool IsModifierKey(Keys key)
        {
            Keys k = key & Keys.KeyCode;
            return k == Keys.ControlKey || k == Keys.LControlKey || k == Keys.RControlKey ||
                   k == Keys.Menu || k == Keys.LMenu || k == Keys.RMenu ||
                   k == Keys.ShiftKey || k == Keys.LShiftKey || k == Keys.RShiftKey ||
                   k == Keys.LWin || k == Keys.RWin;
        }

        public static HotkeySpec FromKeyData(Keys keyData, bool windowsKeyDown)
        {
            uint modifiers = 0;
            if ((keyData & Keys.Control) == Keys.Control) modifiers |= ModControl;
            if ((keyData & Keys.Alt) == Keys.Alt) modifiers |= ModAlt;
            if ((keyData & Keys.Shift) == Keys.Shift) modifiers |= ModShift;
            if (windowsKeyDown) modifiers |= ModWin;
            return new HotkeySpec(modifiers, keyData & Keys.KeyCode);
        }

        public static string KeyToDisplayName(Keys key)
        {
            Keys k = key & Keys.KeyCode;
            if (k >= Keys.A && k <= Keys.Z)
                return ((char)('A' + ((int)k - (int)Keys.A))).ToString();
            if (k >= Keys.D0 && k <= Keys.D9)
                return ((char)('0' + ((int)k - (int)Keys.D0))).ToString();
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9)
                return "Num " + ((int)k - (int)Keys.NumPad0);
            if (k >= Keys.F1 && k <= Keys.F24)
                return "F" + ((int)k - (int)Keys.F1 + 1);

            switch (k)
            {
                case Keys.Space: return "Space";
                case Keys.Return: return "Enter";
                case Keys.Escape: return "Esc";
                case Keys.Back: return "Backspace";
                case Keys.Delete: return "Del";
                case Keys.Insert: return "Ins";
                case Keys.Prior: return "Page Up";
                case Keys.Next: return "Page Down";
                case Keys.Capital: return "Caps Lock";
                case Keys.Snapshot: return "Print Screen";
                case Keys.Scroll: return "Scroll Lock";
                case Keys.Oemtilde: return "`";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemPipe: return "\\";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.Oem102: return "\\";
                case Keys.Multiply: return "Num *";
                case Keys.Add: return "Num +";
                case Keys.Subtract: return "Num -";
                case Keys.Decimal: return "Num .";
                case Keys.Divide: return "Num /";
                default:
                    string name = k.ToString();
                    return name.Replace("Oem", "").Replace("Key", "");
            }
        }

        public bool Equals(HotkeySpec other)
        {
            return other != null && Modifiers == other.Modifiers && Key == other.Key;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as HotkeySpec);
        }

        public override int GetHashCode()
        {
            return ((int)Modifiers * 397) ^ (int)Key;
        }

        public override string ToString()
        {
            return DisplayString;
        }
    }
}
