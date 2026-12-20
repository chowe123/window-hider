using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WindowHider
{
    public class SettingsForm : Form
    {
        private readonly HotkeyTextBox hotkeyBox;
        private readonly ListView ruleList;
        private readonly Label targetsHint;
        private readonly Label targetCount;
        private readonly Button editButton;
        private readonly Button removeButton;
        private readonly CheckBox muteCheck;
        private readonly CheckBox startupCheck;
        private readonly Button saveButton;
        private readonly Button cancelButton;
        private readonly Func<HotkeySpec, string> hotkeyValidator;
        private readonly List<TargetRule> workingRules;
        private readonly bool workingPaused;

        public AppSettings ResultSettings { get; private set; }
        public bool StartWithWindows { get; private set; }

        public SettingsForm(AppSettings current, Func<HotkeySpec, string> hotkeyValidator, bool startWithWindows)
        {
            this.hotkeyValidator = hotkeyValidator;
            workingRules = new List<TargetRule>();
            if (current.Rules != null)
            {
                foreach (TargetRule rule in current.Rules)
                    if (rule != null) workingRules.Add(rule.Clone());
            }
            workingPaused = current.Paused;

            Text = "Window Hider Settings";
            Font = new Font("Segoe UI", 9.5f);
            BackColor = UiTheme.Background;
            ClientSize = new Size(700, 690);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            try { Icon = AppIcon.GetLarge(); } catch { }

            HeaderPanel header = new HeaderPanel();
            header.Location = new Point(0, 0);
            header.Size = new Size(700, 92);
            Controls.Add(header);

            Label title = UiTheme.Label("Window Hider", 19f, FontStyle.Bold, Color.White);
            title.Location = new Point(26, 16);
            header.Controls.Add(title);

            Label subtitle = UiTheme.Label("One shortcut hides your chosen windows completely from the taskbar. Press it again to bring them back.", 9.5f, FontStyle.Regular, Color.FromArgb(219, 234, 254));
            subtitle.Location = new Point(29, 56);
            header.Controls.Add(subtitle);

            CardPanel shortcutCard = new CardPanel();
            shortcutCard.Location = new Point(24, 108);
            shortcutCard.Size = new Size(652, 116);
            Controls.Add(shortcutCard);

            Label shortcutTitle = UiTheme.Label("Toggle shortcut", 10.5f, FontStyle.Bold, UiTheme.Text);
            shortcutTitle.Location = new Point(20, 14);
            shortcutCard.Controls.Add(shortcutTitle);

            hotkeyBox = new HotkeyTextBox();
            hotkeyBox.Location = new Point(20, 44);
            hotkeyBox.Size = new Size(236, 40);
            hotkeyBox.Shortcut = current.Hotkey;
            shortcutCard.Controls.Add(hotkeyBox);

            Label shortcutHint = new Label();
            shortcutHint.AutoSize = false;
            shortcutHint.Location = new Point(278, 27);
            shortcutHint.Size = new Size(352, 66);
            shortcutHint.Font = new Font("Segoe UI", 8.5f);
            shortcutHint.ForeColor = UiTheme.Muted;
            shortcutHint.BackColor = Color.Transparent;
            shortcutHint.Text = "Click the box, then press the new key combination. Include Ctrl, Alt or Win. Press Esc to cancel recording.";
            shortcutCard.Controls.Add(shortcutHint);

            CardPanel targetsCard = new CardPanel();
            targetsCard.Location = new Point(24, 238);
            targetsCard.Size = new Size(652, 300);
            Controls.Add(targetsCard);

            Label targetsTitle = UiTheme.Label("Windows to hide", 10.5f, FontStyle.Bold, UiTheme.Text);
            targetsTitle.Location = new Point(20, 14);
            targetsCard.Controls.Add(targetsTitle);

            targetsHint = new Label();
            targetsHint.AutoSize = false;
            targetsHint.Location = new Point(20, 39);
            targetsHint.Size = new Size(612, 18);
            targetsHint.Font = new Font("Segoe UI", 8.5f);
            targetsHint.ForeColor = UiTheme.Muted;
            targetsHint.BackColor = Color.Transparent;
            targetsCard.Controls.Add(targetsHint);

            ruleList = new ListView();
            ruleList.View = View.Details;
            ruleList.FullRowSelect = true;
            ruleList.MultiSelect = false;
            ruleList.HideSelection = false;
            ruleList.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            ruleList.Location = new Point(20, 62);
            ruleList.Size = new Size(612, 158);
            ruleList.Columns.Add("Match type", 142);
            ruleList.Columns.Add("Match target", 448);
            ruleList.SelectedIndexChanged += delegate { UpdateRuleButtons(); };
            ruleList.DoubleClick += delegate { EditRule(); };
            ruleList.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Delete) { RemoveRule(); e.Handled = true; }
            };
            targetsCard.Controls.Add(ruleList);

            Button addWindowButton = UiTheme.Button("Add window...", true);
            addWindowButton.Location = new Point(20, 234);
            addWindowButton.Size = new Size(132, 34);
            addWindowButton.Click += OnAddWindowClick;
            targetsCard.Controls.Add(addWindowButton);

            Button addRuleButton = UiTheme.Button("Add rule...", false);
            addRuleButton.Location = new Point(160, 234);
            addRuleButton.Size = new Size(102, 34);
            addRuleButton.Click += OnAddRuleClick;
            targetsCard.Controls.Add(addRuleButton);

            editButton = UiTheme.Button("Edit...", false);
            editButton.Location = new Point(270, 234);
            editButton.Size = new Size(76, 34);
            editButton.Click += delegate { EditRule(); };
            targetsCard.Controls.Add(editButton);

            removeButton = UiTheme.Button("Remove", false);
            removeButton.Location = new Point(354, 234);
            removeButton.Size = new Size(86, 34);
            removeButton.Click += delegate { RemoveRule(); };
            targetsCard.Controls.Add(removeButton);

            targetCount = new Label();
            targetCount.AutoSize = false;
            targetCount.Location = new Point(470, 244);
            targetCount.Size = new Size(162, 20);
            targetCount.TextAlign = ContentAlignment.MiddleRight;
            targetCount.Font = new Font("Segoe UI", 8.5f);
            targetCount.ForeColor = UiTheme.Muted;
            targetCount.BackColor = Color.Transparent;
            targetsCard.Controls.Add(targetCount);

            muteCheck = new CheckBox();
            muteCheck.Text = "Mute hidden apps in the Windows Volume Mixer";
            muteCheck.AutoSize = true;
            muteCheck.Font = new Font("Segoe UI", 9.5f);
            muteCheck.Location = new Point(28, 554);
            muteCheck.Checked = current.MuteHiddenApps;
            muteCheck.ForeColor = UiTheme.Text;
            Controls.Add(muteCheck);

            Label muteHint = new Label();
            muteHint.AutoSize = true;
            muteHint.Text = "Mutes all audio from their apps while hidden; unmutes when the windows come back.";
            muteHint.Font = new Font("Segoe UI", 8.5f);
            muteHint.ForeColor = UiTheme.Muted;
            muteHint.BackColor = Color.Transparent;
            muteHint.Location = new Point(48, 577);
            Controls.Add(muteHint);

            startupCheck = new CheckBox();
            startupCheck.Text = "Start Window Hider when I sign in to Windows";
            startupCheck.AutoSize = true;
            startupCheck.Location = new Point(28, 602);
            startupCheck.Checked = startWithWindows;
            startupCheck.ForeColor = UiTheme.Text;
            Controls.Add(startupCheck);

            cancelButton = UiTheme.Button("Cancel", false);
            cancelButton.Location = new Point(468, 634);
            cancelButton.Size = new Size(106, 36);
            cancelButton.DialogResult = DialogResult.Cancel;
            Controls.Add(cancelButton);

            saveButton = UiTheme.Button("Save", true);
            saveButton.Location = new Point(586, 634);
            saveButton.Size = new Size(90, 36);
            saveButton.Click += OnSaveClick;
            Controls.Add(saveButton);

            AcceptButton = saveButton;
            CancelButton = cancelButton;
            StartWithWindows = startWithWindows;

            RefreshRules(-1);
        }

        private void OnAddWindowClick(object sender, EventArgs e)
        {
            using (WindowPickerForm picker = new WindowPickerForm())
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                int select = -1;
                foreach (TargetRule rule in picker.ResultRules)
                {
                    int existing = FindRule(rule, -1);
                    if (existing >= 0) select = existing;
                    else
                    {
                        workingRules.Add(rule.Clone());
                        select = workingRules.Count - 1;
                    }
                }
                RefreshRules(select);
            }
        }

        private void OnAddRuleClick(object sender, EventArgs e)
        {
            using (RuleDialog dialog = new RuleDialog(null))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                int existing = FindRule(dialog.ResultRule, -1);
                if (existing >= 0)
                {
                    RefreshRules(existing);
                    MessageBox.Show(this, "That rule is already in the list.", "Rule already exists", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                workingRules.Add(dialog.ResultRule.Clone());
                RefreshRules(workingRules.Count - 1);
            }
        }

        private void EditRule()
        {
            int index = SelectedRuleIndex();
            if (index < 0) return;
            using (RuleDialog dialog = new RuleDialog(workingRules[index]))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                int duplicate = FindRule(dialog.ResultRule, index);
                if (duplicate >= 0)
                {
                    RefreshRules(duplicate);
                    MessageBox.Show(this, "Another rule already matches the same target.", "Rule already exists", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                workingRules[index] = dialog.ResultRule.Clone();
                RefreshRules(index);
            }
        }

        private void RemoveRule()
        {
            int index = SelectedRuleIndex();
            if (index < 0) return;
            workingRules.RemoveAt(index);
            RefreshRules(Math.Min(index, workingRules.Count - 1));
        }

        private int FindRule(TargetRule rule, int ignoreIndex)
        {
            for (int i = 0; i < workingRules.Count; i++)
            {
                if (i != ignoreIndex && workingRules[i].SameTarget(rule)) return i;
            }
            return -1;
        }

        private int SelectedRuleIndex()
        {
            if (ruleList.SelectedItems.Count == 0) return -1;
            return workingRules.IndexOf((TargetRule)ruleList.SelectedItems[0].Tag);
        }

        private void RefreshRules(int selectIndex)
        {
            ruleList.BeginUpdate();
            ruleList.Items.Clear();
            foreach (TargetRule rule in workingRules)
            {
                ListViewItem item = new ListViewItem(rule.KindLabel);
                item.SubItems.Add(rule.ValueLabel);
                item.Tag = rule;
                ruleList.Items.Add(item);
            }
            ruleList.EndUpdate();

            if (selectIndex >= 0 && selectIndex < ruleList.Items.Count)
            {
                ruleList.Items[selectIndex].Selected = true;
                ruleList.Items[selectIndex].Focused = true;
                ruleList.Items[selectIndex].EnsureVisible();
            }

            if (workingRules.Count == 0)
                targetsHint.Text = "No targets yet. Click \"Add window...\" to pick from your open windows.";
            else
                targetsHint.Text = "A window is hidden when it matches any rule. Pressing the hotkey again brings hidden windows back.";
            targetCount.Text = workingRules.Count == 1 ? "1 rule" : workingRules.Count + " rules";
            UpdateRuleButtons();
        }

        private void UpdateRuleButtons()
        {
            bool hasSelection = ruleList.SelectedItems.Count > 0;
            editButton.Enabled = hasSelection;
            removeButton.Enabled = hasSelection;
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            HotkeySpec shortcut = hotkeyBox.Shortcut;
            if (shortcut == null || !shortcut.IsValid)
            {
                MessageBox.Show(this, "Choose a shortcut that includes Ctrl, Alt or Win plus another key.", "Shortcut needed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                hotkeyBox.Focus();
                return;
            }

            if (hotkeyValidator != null)
            {
                string error = hotkeyValidator(shortcut);
                if (!string.IsNullOrEmpty(error))
                {
                    MessageBox.Show(this, error, "Shortcut unavailable", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    hotkeyBox.Focus();
                    return;
                }
            }

            if (workingRules.Count == 0)
            {
                DialogResult answer = MessageBox.Show(this,
                    "No target windows have been added yet, so the hotkey will not hide anything. Save anyway?",
                    "No targets yet", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    ruleList.Focus();
                    return;
                }
            }

            AppSettings result = new AppSettings();
            result.Hotkey = shortcut;
            result.Paused = workingPaused;
            result.MuteHiddenApps = muteCheck.Checked;
            result.Rules = new List<TargetRule>();
            foreach (TargetRule rule in workingRules) result.Rules.Add(rule.Clone());
            result.Sanitize();

            ResultSettings = result;
            StartWithWindows = startupCheck.Checked;
            DialogResult = DialogResult.OK;
        }
    }
}
