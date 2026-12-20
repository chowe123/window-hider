param(
    [Parameter(Mandatory = $true)][string]$Title,
    [string]$ReadyFile = ''
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$form = New-Object System.Windows.Forms.Form
$form.Text = $Title
$form.Width = 560
$form.Height = 260
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
$form.BackColor = [System.Drawing.Color]::White

$label = New-Object System.Windows.Forms.Label
$label.Text = "Temporary Window Hider test window`r`nPress the global hotkey to hide or restore me."
$label.Dock = [System.Windows.Forms.DockStyle]::Fill
$label.TextAlign = [System.Drawing.ContentAlignment]::MiddleCenter
$label.Font = New-Object System.Drawing.Font('Segoe UI', 13)
$label.ForeColor = [System.Drawing.Color]::FromArgb(30, 41, 59)
$form.Controls.Add($label)

$form.Add_Shown({
    if ($ReadyFile) { Set-Content -LiteralPath $ReadyFile -Value $form.Handle.ToString() -Encoding ASCII }
})

[void][System.Windows.Forms.Application]::Run($form)
