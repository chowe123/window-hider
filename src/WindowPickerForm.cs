using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WindowHider
{
    /// <summary>Lists currently open application windows so the user can tick the ones to hide.</summary>
    public class WindowPickerForm : Form
    {
        private readonly ListView windowList;
        private readonly ComboBox matchCombo;
        private readonly Label matchHint;
        private readonly Label messageLabel;
        private readonly Button addButton;
        private readonly Button cancelButton;

        public List<TargetRule> ResultRules { get; private set; }

        public WindowPickerForm()
        {
            Text = "Add window";
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.White;
            ClientSize = new Size(720, 506);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ResultRules = new List<TargetRule>();

            Label intro = UiTheme.Label("Tick one or more open windows to add them as hide targets.", 10.5f, FontStyle.Bold, UiTheme.Text);
            intro.Location = new Point(24, 20);
            Controls.Add(intro);

            windowList = new ListView();
            windowList.View = View.Details;
            windowList.CheckBoxes = true;
            windowList.FullRowSelect = true;
            windowList.HideSelection = false;
            windowList.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            windowList.Location = new Point(24, 56);
            windowList.Size = new Size(672, 280);
            windowList.Columns.Add("Window title", 438);
            windowList.Columns.Add("Application", 208);
            windowList.ItemChecked += delegate
            {
                if (windowList.CheckedItems.Count > 0) messageLabel.Text = "";
            };
            Controls.Add(windowList);

            List<WindowInfo> windows = WindowEnumerator.GetOpenWindows(WindowEnumerator.CurrentProcessId);
            foreach (WindowInfo window in windows)
            {
                ListViewItem item = new ListViewItem(window.Title);
                item.SubItems.Add(window.ProcessName);
                item.Tag = window;
                windowList.Items.Add(item);
            }

            Label matchLabel = UiTheme.Label("When this window is open, hide:", 9f, FontStyle.Bold, UiTheme.Text);
            matchLabel.Location = new Point(24, 356);
            Controls.Add(matchLabel);

            matchCombo = new ComboBox();
            matchCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            matchCombo.Font = new Font("Segoe UI", 9.5f);
            matchCombo.Location = new Point(24, 380);
            matchCombo.Width = 332;
            matchCombo.Items.AddRange(new object[]
            {
                "All windows from the same app",
                "Only this title, from the same app",
                "Only this title, from any app"
            });
            matchCombo.SelectedIndex = 0;
            matchCombo.SelectedIndexChanged += delegate { UpdateMatchHint(); };
            Controls.Add(matchCombo);

            matchHint = new Label();
            matchHint.AutoSize = false;
            matchHint.Location = new Point(378, 372);
            matchHint.Size = new Size(318, 48);
            matchHint.Font = new Font("Segoe UI", 8.5f);
            matchHint.ForeColor = UiTheme.Muted;
            matchHint.BackColor = Color.Transparent;
            Controls.Add(matchHint);

            // Sits above the button row so it never overlaps (transparent labels
            // paint over controls that are behind them in z-order).
            messageLabel = new Label();
            messageLabel.AutoSize = false;
            messageLabel.Location = new Point(24, 412);
            messageLabel.Size = new Size(672, 30);
            messageLabel.Font = new Font("Segoe UI", 8.5f);
            messageLabel.ForeColor = UiTheme.Danger;
            messageLabel.BackColor = Color.Transparent;
            Controls.Add(messageLabel);

            cancelButton = UiTheme.Button("Cancel", false);
            cancelButton.Location = new Point(480, 448);
            cancelButton.Width = 96;
            cancelButton.DialogResult = DialogResult.Cancel;
            Controls.Add(cancelButton);

            addButton = UiTheme.Button("Add selected", true);
            addButton.Location = new Point(586, 448);
            addButton.Width = 110;
            addButton.Click += OnAddClick;
            Controls.Add(addButton);

            cancelButton.BringToFront();
            addButton.BringToFront();

            AcceptButton = addButton;
            CancelButton = cancelButton;

            if (windows.Count == 0)
            {
                addButton.Enabled = false;
                messageLabel.ForeColor = UiTheme.Muted;
                messageLabel.Text = "No other windows with titles are open right now. Close this dialog and use \"Add rule...\" to enter an application or title manually.";
            }
            else if (windows.Count == 1)
            {
                windowList.Items[0].Checked = true;
            }
            UpdateMatchHint();
        }

        private void UpdateMatchHint()
        {
            switch (matchCombo.SelectedIndex)
            {
                case 1:
                    matchHint.Text = "Hides windows from the same application whose title contains the selected window's full title.";
                    break;
                case 2:
                    matchHint.Text = "Hides windows from any application whose title contains the selected window's full title.";
                    break;
                default:
                    matchHint.Text = "Hides every window belonging to the selected application, including new windows opened later.";
                    break;
            }
        }

        private void OnAddClick(object sender, EventArgs e)
        {
            if (windowList.CheckedItems.Count == 0)
            {
                messageLabel.ForeColor = UiTheme.Danger;
                messageLabel.Text = "Tick at least one window in the list first.";
                windowList.Focus();
                return;
            }

            int mode = matchCombo.SelectedIndex < 0 ? 0 : matchCombo.SelectedIndex;
            foreach (ListViewItem item in windowList.CheckedItems)
            {
                WindowInfo window = (WindowInfo)item.Tag;
                TargetRule rule;
                if (mode == 1) rule = new TargetRule(window.ProcessName, window.Title);
                else if (mode == 2) rule = new TargetRule("", window.Title);
                else rule = new TargetRule(window.ProcessName, "");
                ResultRules.Add(rule);
            }
            DialogResult = DialogResult.OK;
        }
    }
}
