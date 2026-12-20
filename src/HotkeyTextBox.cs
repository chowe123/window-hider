using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowHider
{
    /// <summary>
    /// A click-to-record shortcut control. Click it (or focus it and press Enter),
    /// then press the desired key combination. Esc cancels recording.
    /// </summary>
    public class HotkeyTextBox : Control
    {
        private HotkeySpec shortcut;
        private bool recording;
        private string recordMessage = "Press shortcut...";

        public event EventHandler ShortcutChanged;

        public HotkeyTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            shortcut = HotkeySpec.Default;
        }

        public HotkeySpec Shortcut
        {
            get { return shortcut; }
            set
            {
                shortcut = value ?? HotkeySpec.Default;
                if (!recording) Invalidate();
            }
        }

        public bool IsRecording { get { return recording; } }

        public void BeginRecord()
        {
            if (recording) return;
            recording = true;
            recordMessage = "Press shortcut...";
            Invalidate();
        }

        private void EndRecord(bool commit, HotkeySpec newShortcut)
        {
            if (!recording) return;
            recording = false;
            if (commit) shortcut = newShortcut;
            Invalidate();
            if (commit)
            {
                EventHandler handler = ShortcutChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            base.OnMouseDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            BeginRecord();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            EndRecord(false, null);
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!recording)
            {
                if (keyData == Keys.Enter || keyData == Keys.Space)
                {
                    BeginRecord();
                    return true;
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }

            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Escape)
            {
                EndRecord(false, null);
                return true;
            }
            if (key == Keys.None) return true;
            if (HotkeySpec.IsModifierKey(key))
            {
                recordMessage = "Press shortcut...";
                Invalidate();
                return true;
            }

            long leftWin = NativeMethods.GetAsyncKeyState(NativeMethods.VK_LWIN);
            long rightWin = NativeMethods.GetAsyncKeyState(NativeMethods.VK_RWIN);
            bool winDown = (leftWin & 0x8000) != 0 || (rightWin & 0x8000) != 0;
            HotkeySpec candidate = HotkeySpec.FromKeyData(keyData, winDown);
            if (!candidate.IsValid)
            {
                recordMessage = "Add Ctrl, Alt or Win";
                Invalidate();
                return true;
            }

            EndRecord(true, candidate);
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color fill = recording ? Color.FromArgb(254, 249, 195) : Color.White;
            using (SolidBrush brush = new SolidBrush(fill))
                e.Graphics.FillRectangle(brush, ClientRectangle);

            Color border = recording ? Color.FromArgb(217, 119, 6) :
                           (Focused ? UiTheme.Primary : UiTheme.Border);
            int thickness = (recording || Focused) ? 2 : 1;
            using (Pen pen = new Pen(border, thickness))
            {
                int inset = thickness == 2 ? 1 : 0;
                e.Graphics.DrawRectangle(pen, inset, inset, Width - 1 - inset * 2, Height - 1 - inset * 2);
            }

            string text = recording ? recordMessage :
                          (shortcut == null ? "" : shortcut.DisplayString);
            Color color = recording ? Color.FromArgb(146, 64, 14) : UiTheme.Text;
            Rectangle textBounds = new Rectangle(8, 0, Width - 16, Height);
            TextRenderer.DrawText(e.Graphics, text, Font, textBounds, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
