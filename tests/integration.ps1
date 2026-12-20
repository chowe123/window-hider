# End-to-end check: launches a real target window and the built app with an
# isolated config, presses a real global hotkey (Ctrl+Alt+Shift+F10), and
# verifies the target is hidden with SW_HIDE and then restored.
param(
    [string]$ExePath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\WindowHider.exe'),
    [switch]$KeepArtifacts
)

$ErrorActionPreference = 'Stop'

Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class WhIntegrationNative
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string className, string windowTitle);
    [DllImport("user32.dll")] public static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public static IntPtr FindVisibleWindowByTitle(string title)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
        {
            if (!IsWindowVisible(hWnd)) return true;
            StringBuilder buffer = new StringBuilder(512);
            GetWindowText(hWnd, buffer, buffer.Capacity);
            if (buffer.ToString() == title) { found = hWnd; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static void PressHotkey(byte[] modifiers, byte key)
    {
        byte scan = (byte)MapVirtualKey(key, 0);
        foreach (byte mod in modifiers)
            keybd_event(mod, (byte)MapVirtualKey(mod, 0), 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(40);
        keybd_event(key, scan, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(40);
        keybd_event(key, scan, 2, UIntPtr.Zero);
        for (int i = modifiers.Length - 1; i >= 0; i--)
            keybd_event(modifiers[i], (byte)MapVirtualKey(modifiers[i], 0), 2, UIntPtr.Zero);
    }

    public static bool IsHotkeyRegistered(uint modifiers, uint key)
    {
        // If our app owns the combination, a probe registration fails with 1409.
        if (RegisterHotKey(IntPtr.Zero, 0x7A11, modifiers, key)) { UnregisterHotKey(IntPtr.Zero, 0x7A11); return false; }
        return Marshal.GetLastWin32Error() == 1409;
    }
}
'@

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Wait-Until([scriptblock]$Condition, [int]$TimeoutMs, [string]$FailureMessage) {
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    while ($watch.ElapsedMilliseconds -lt $TimeoutMs) {
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 60
    }
    if (-not (& $Condition)) { throw $FailureMessage }
}

# Best-effort direct check that Explorer's taskbar button count for the test
# app's group drops when the window is hidden and returns when it is restored.
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

function Get-TaskbarGroupCounts {
    $counts = @{}
    try {
        $tray = [WhIntegrationNative]::FindWindow('Shell_TrayWnd', $null)
        if ($tray -eq [IntPtr]::Zero) { return $counts }
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($tray)
        $condition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button)
        $buttons = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
        for ($i = 0; $i -lt $buttons.Count; $i++) {
            $button = $buttons.Item($i)
            if ($button.Current.ClassName -ne 'Taskbar.TaskListButtonAutomationPeer') { continue }
            if ($button.Current.Name -match '^(.*?)(\d+)\s+running window') {
                $key = $Matches[1].Trim()
                $count = [int]$Matches[2]
                if ($counts.ContainsKey($key)) { $counts[$key] += $count } else { $counts[$key] = $count }
            }
        }
    }
    catch { }
    return $counts
}

$exe = [System.IO.Path]::GetFullPath($ExePath)
if (-not (Test-Path $exe)) { throw "Executable not found: $exe. Run build.cmd first." }
if (Get-Process -Name 'WindowHider' -ErrorAction SilentlyContinue) {
    throw 'Window Hider is already running. Close it (tray icon > Exit) before running the integration test.'
}

$work = Join-Path $env:TEMP ('WindowHiderIntegration_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$configDir = Join-Path $work 'config'
New-Item -ItemType Directory -Force $configDir | Out-Null
$title = 'WindowHider-Integration-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$readyFile = Join-Path $work 'ready.txt'
$targetProcess = $null
$appProcess = $null
$oldConfigDir = $env:WINDOWHIDER_CONFIG_DIR

try {
    $taskbarBaseline = Get-TaskbarGroupCounts

    $testWindowScript = Join-Path $PSScriptRoot 'TestWindow.ps1'
    $targetArgs = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', "`"$testWindowScript`"",
                    '-Title', "`"$title`"", '-ReadyFile', "`"$readyFile`"")
    $targetProcess = Start-Process -FilePath 'powershell.exe' -ArgumentList $targetArgs -PassThru
    Wait-Until { Test-Path -LiteralPath $readyFile } 10000 'The test window did not start.'
    $targetHandle = [IntPtr][long](Get-Content -LiteralPath $readyFile -Raw).Trim()
    Wait-Until { [WhIntegrationNative]::IsWindowVisible($targetHandle) } 5000 'The test window is not visible.'
    Write-Host "[SETUP] Target window handle: $targetHandle"

    # Find which taskbar group gained the test window.
    $taskbarGroupKey = $null
    $taskbarWithWindow = 0
    Start-Sleep -Milliseconds 700
    $taskbarAfterLaunch = Get-TaskbarGroupCounts
    foreach ($key in $taskbarAfterLaunch.Keys) {
        $before = 0
        if ($taskbarBaseline.ContainsKey($key)) { $before = [int]$taskbarBaseline[$key] }
        if ([int]$taskbarAfterLaunch[$key] -gt $before) {
            $taskbarGroupKey = $key
            $taskbarWithWindow = [int]$taskbarAfterLaunch[$key]
            break
        }
    }
    if ($taskbarGroupKey) { Write-Host "[SETUP] Taskbar group: '$taskbarGroupKey' ($taskbarWithWindow running windows)" }
    else { Write-Host '[SETUP] Taskbar button probe unavailable; continuing with window visibility checks.' }

    $configXml = @"
<?xml version="1.0" encoding="utf-8"?>
<WindowHiderSettings>
  <HotkeyModifiers>7</HotkeyModifiers>
  <HotkeyKey>121</HotkeyKey>
  <Paused>false</Paused>
  <Rules>
    <Rule>
      <ProcessName>powershell.exe</ProcessName>
      <TitleContains>$title</TitleContains>
    </Rule>
  </Rules>
</WindowHiderSettings>
"@
    Set-Content -LiteralPath (Join-Path $configDir 'settings.xml') -Value $configXml -Encoding UTF8

    $env:WINDOWHIDER_CONFIG_DIR = $configDir
    $appProcess = Start-Process -FilePath $exe -PassThru
    if ($null -eq $oldConfigDir) { Remove-Item Env:\WINDOWHIDER_CONFIG_DIR -ErrorAction SilentlyContinue }
    else { $env:WINDOWHIDER_CONFIG_DIR = $oldConfigDir }

    Wait-Until { [WhIntegrationNative]::IsHotkeyRegistered(7, 121) } 6000 'Window Hider did not register Ctrl+Alt+Shift+F10.'
    Start-Sleep -Milliseconds 250
    Write-Host '[PASS] App started and registered the global hotkey'

    $hotkeyModifiers = [byte[]](0x11, 0x12, 0x10) # Ctrl, Alt, Shift

    [WhIntegrationNative]::PressHotkey($hotkeyModifiers, 0x79) # F10
    Wait-Until { -not [WhIntegrationNative]::IsWindowVisible($targetHandle) } 3000 'Hotkey press did not hide the target window.'
    Assert-True ([WhIntegrationNative]::IsWindow($targetHandle)) 'Target window was destroyed instead of hidden.'
    Write-Host '[PASS] First hotkey press hid the target window (IsWindowVisible = false)'

    if ($taskbarGroupKey) {
        Wait-Until { (Get-TaskbarGroupCounts)[$taskbarGroupKey] -eq ($taskbarWithWindow - 1) } 3000 'The taskbar button for the hidden window is still showing.'
        Write-Host "[PASS] Taskbar button disappeared (group count $taskbarWithWindow -> $($taskbarWithWindow - 1))"
    }

    Start-Sleep -Milliseconds 400
    Assert-True (-not [WhIntegrationNative]::IsWindowVisible($targetHandle)) 'Target window reappeared on its own.'
    [WhIntegrationNative]::PressHotkey($hotkeyModifiers, 0x79)
    Wait-Until { [WhIntegrationNative]::IsWindowVisible($targetHandle) } 3000 'Second hotkey press did not restore the target window.'
    Write-Host '[PASS] Second hotkey press restored the target window'

    if ($taskbarGroupKey) {
        Wait-Until { (Get-TaskbarGroupCounts)[$taskbarGroupKey] -eq $taskbarWithWindow } 3000 'The taskbar button did not come back after restoring.'
        Write-Host "[PASS] Taskbar button returned (group count -> $taskbarWithWindow)"
    }

    # Toggle once more to confirm repeated use works.
    [WhIntegrationNative]::PressHotkey($hotkeyModifiers, 0x79)
    Wait-Until { -not [WhIntegrationNative]::IsWindowVisible($targetHandle) } 3000 'Third hotkey press did not hide the target window.'
    [WhIntegrationNative]::PressHotkey($hotkeyModifiers, 0x79)
    Wait-Until { [WhIntegrationNative]::IsWindowVisible($targetHandle) } 3000 'Fourth hotkey press did not restore the target window.'
    Write-Host '[PASS] Repeated hide/restore cycles work'

    Assert-True (-not $appProcess.HasExited) 'Window Hider exited unexpectedly.'
    Write-Host 'Integration test passed.'
}
finally {
    if ($null -eq $oldConfigDir) { Remove-Item Env:\WINDOWHIDER_CONFIG_DIR -ErrorAction SilentlyContinue }
    else { $env:WINDOWHIDER_CONFIG_DIR = $oldConfigDir }
    if ($appProcess -and -not $appProcess.HasExited) { Stop-Process -Id $appProcess.Id -Force -ErrorAction SilentlyContinue }
    if ($targetProcess -and -not $targetProcess.HasExited) { Stop-Process -Id $targetProcess.Id -Force -ErrorAction SilentlyContinue }
    if (-not $KeepArtifacts) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
