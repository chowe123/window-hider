[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

if ($Clean) {
    Remove-Item -Recurse -Force 'dist', 'tests\bin' -ErrorAction SilentlyContinue
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'The .NET Framework 4.x C# compiler (csc.exe) was not found.' }

if (-not (Test-Path 'assets\app.ico')) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\make-icon.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
}

New-Item -ItemType Directory -Force 'dist' | Out-Null

$common = @(
    '/nologo', '/platform:anycpu', '/optimize+',
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll', '/r:System.Xml.dll'
)
$appSources = Get-ChildItem 'src\*.cs' | ForEach-Object { $_.FullName }
$appArgs = @(
    '/target:winexe', '/out:dist\WindowHider.exe',
    '/win32manifest:src\app.manifest', '/win32icon:assets\app.ico',
    '/resource:assets\app.ico,WindowHider.app.ico'
) + $common + $appSources

& $csc @appArgs
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
Write-Host 'Built dist\WindowHider.exe'

if (-not $SkipTests) {
    New-Item -ItemType Directory -Force 'tests\bin' | Out-Null
    $testSources = @(
        'src\TargetRule.cs', 'src\HotkeySpec.cs', 'src\AppSettings.cs', 'src\SettingsStore.cs',
        'src\StartupManager.cs', 'src\UiHelpers.cs', 'src\NativeMethods.cs', 'src\HotkeyTextBox.cs',
        'src\WindowEnumerator.cs', 'src\WindowActivation.cs', 'src\WindowEngine.cs',
        'src\AudioSessionMuter.cs', 'src\HotkeyManager.cs', 'tests\TestProgram.cs'
    ) | ForEach-Object { (Join-Path $root $_) }
    $testArgs = @(
        '/target:exe', '/out:tests\bin\WindowHider.Tests.exe', '/main:WindowHider.Tests.TestProgram'
    ) + $common + $testSources

    $helperArgs = @(
        '/target:exe', '/out:tests\bin\WindowHiderMuteHelper.exe', '/main:WindowHider.Tests.MuteHelper'
    ) + $common + @((Join-Path $root 'tests\MuteHelper.cs'))

    & $csc @helperArgs
    if ($LASTEXITCODE -ne 0) { throw 'Mute helper build failed.' }
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    & .\tests\bin\WindowHider.Tests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Automated tests failed.' }
}
