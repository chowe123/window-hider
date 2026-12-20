using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowHider
{
    public class RuleDialog : Form
    {
        private readonly ComboBox kindCombo;
        private readonly Label processLabel;
        private readonly TextBox processBox;
        private readonly Label processHint;
        private readonly Label titleLabel;
        private readonly TextBox titleBox;
        private readonly Label titleHint;
        private readonly Button okButton;
        private readonly Button cancelButton;
        private readonly Label errorLabel;

        public TargetRule ResultRule { get; private set; }

        public RuleDialog(TargetRule existing)
        {
            Text = existing == null ? "Add rule" : "Edit rule";
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.White;
            ClientSize = new Size(468, 420);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);

            Label heading = UiTheme.Label(Text, 14f, FontStyle.Bold, UiTheme.Text);
            heading.Location = new Point(24, 18);
            Controls.Add(heading);

            Label intro = UiTheme.Label("A window is hidden when it matches any rule. Choose how this rule should match.", 9f, FontStyle.Regular, UiTheme.Muted);
            intro.MaximumSize = new Size(420, 0);
            intro.Location = new Point(26, 54);
            Controls.Add(intro);

            Label kindLabel = UiTheme.Label("Match by", 9f, FontStyle.Bold, UiTheme.Text);
            kindLabel.Location = new Point(26, 96);
            Controls.Add(kindLabel);

            kindCombo = new ComboBox();
            kindCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            kindCombo.Font = new Font("Segoe UI", 9.5f);
            kindCombo.Items.AddRange(new object[]
            {
                "Application (process name)",
                "Window title contains",
                "Application and window title contains"
            });
            kindCombo.Location = new Point(26, 118);
            kindCombo.Width = 416;
            kindCombo.SelectedIndexChanged += delegate { UpdateFields(); };
            Controls.Add(kindCombo);

            processLabel = UiTheme.Label("Process name", 9f, FontStyle.Bold, UiTheme.Text);
            processLabel.Location = new Point(26, 162);
            Controls.Add(processLabel);

            processBox = new TextBox();
            processBox.Font = new Font("Segoe UI", 10f);
            processBox.Location = new Point(26, 184);
            processBox.Width = 416;
            Controls.Add(processBox);

            processHint = UiTheme.Label("For example: notepad.exe or chrome. The .exe suffix is optional.", 8.5f, FontStyle.Regular, UiTheme.Muted);
            processHint.Location = new Point(26, 214);
            Controls.Add(processHint);

            titleLabel = UiTheme.Label("Window title contains", 9f, FontStyle.Bold, UiTheme.Text);
            titleLabel.Location = new Point(26, 248);
            Controls.Add(titleLabel);

            titleBox = new TextBox();
            titleBox.Font = new Font("Segoe UI", 10f);
            titleBox.Location = new Point(26, 270);
            titleBox.Width = 416;
            Controls.Add(titleBox);

            titleHint = UiTheme.Label("Case-insensitive text that must appear in the window title.", 8.5f, FontStyle.Regular, UiTheme.Muted);
            titleHint.Location = new Point(26, 300);
            Controls.Add(titleHint);

            errorLabel = new Label();
            errorLabel.AutoSize = false;
            errorLabel.Location = new Point(26, 338);
            errorLabel.Size = new Size(416, 36);
            errorLabel.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            errorLabel.ForeColor = UiTheme.Danger;
            errorLabel.BackColor = Color.Transparent;
            Controls.Add(errorLabel);

            cancelButton = UiTheme.Button("Cancel", false);
            cancelButton.Location = new Point(252, 374);
            cancelButton.Width = 92;
            cancelButton.DialogResult = DialogResult.Cancel;
            Controls.Add(cancelButton);

            okButton = UiTheme.Button(existing == null ? "Add rule" : "Save rule", true);
            okButton.Location = new Point(352, 374);
            okButton.Width = 90;
            okButton.Click += OnOkClick;
            Controls.Add(okButton);

            AcceptButton = okButton;
            CancelButton = cancelButton;

            if (existing != null)
            {
                if (existing.HasProcess && existing.HasTitle) kindCombo.SelectedIndex = 2;
                else if (existing.HasTitle) kindCombo.SelectedIndex = 1;
                else kindCombo.SelectedIndex = 0;
                processBox.Text = existing.ProcessName ?? "";
                titleBox.Text = existing.TitleContains ?? "";
            }
            else
            {
                kindCombo.SelectedIndex = 0;
            }
            UpdateFields();
        }

        private void UpdateFields()
        {
            int index = kindCombo.SelectedIndex < 0 ? 0 : kindCombo.SelectedIndex;
            bool showProcess = index == 0 || index == 2;
            bool showTitle = index == 1 || index == 2;
            processLabel.Visible = showProcess;
            processBox.Visible = showProcess;
            processHint.Visible = showProcess;

            int titleTop = index == 1 ? 162 : 248;
            titleLabel.Visible = showTitle;
            titleLabel.Location = new Point(26, titleTop);
            titleBox.Visible = showTitle;
            titleBox.Location = new Point(26, titleTop + 22);
            titleHint.Visible = showTitle;
            titleHint.Location = new Point(26, titleTop + 52);
            errorLabel.Location = new Point(26, index == 0 ? 244 : (index == 1 ? 250 : 336));
            errorLabel.Text = "";
        }

        private void OnOkClick(object sender, EventArgs e)
        {
            int index = kindCombo.SelectedIndex < 0 ? 0 : kindCombo.SelectedIndex;
            string process = index == 0 || index == 2 ? TargetRule.NormalizeProcessName(processBox.Text) : "";
            string title = index == 1 || index == 2 ? TargetRule.NormalizeTitle(titleBox.Text) : "";

            if ((index == 0 || index == 2) && process.Length == 0)
            {
                ShowError("Enter a process name, for example notepad.exe.", processBox);
                return;
            }
            if ((index == 1 || index == 2) && title.Length == 0)
            {
                ShowError("Enter the text that the window title should contain.", titleBox);
                return;
            }
            if (process.IndexOfAny(new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
            {
                ShowError("The process name contains characters that are not allowed.", processBox);
                return;
            }

            ResultRule = new TargetRule(process, title);
            DialogResult = DialogResult.OK;
        }

        private void ShowError(string message, Control focus)
        {
            errorLabel.Text = message;
            if (focus != null && focus.CanFocus) focus.Focus();
        }
    }
}
