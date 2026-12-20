# Window Hider

A small Windows tray app that hides chosen windows completely — no taskbar button, no Alt+Tab entry — with a single global hotkey, and brings them back with the next press.

![Window Hider Settings window](docs/settings.png)

- **Deliverable:** `dist\WindowHider.exe` (single file, no installer, no dependencies beyond the .NET Framework 4.x that ships with Windows 10/11)
- **Default shortcut:** `Ctrl+Alt+H`
- **Configuration:** `%APPDATA%\WindowHider\settings.xml` (created when you save settings)

## Quick start

1. Run `dist\WindowHider.exe`.
2. On first run the **Window Hider Settings** window opens automatically.
3. Click **Add window...**, tick one or more open windows in the list, choose how they should match (see below), and click **Add selected**.
4. Click **Save**. Window Hider stays running in the notification area (system tray).
5. Press `Ctrl+Alt+H`. Matching visible windows disappear from the desktop, taskbar, and Alt+Tab; their apps' audio is muted in the Windows Volume Mixer; the taskbar icon shows how many are hidden.
6. Press `Ctrl+Alt+H` again. The hidden windows are shown again in the state they had before hiding, the last active one is brought to the foreground, and the audio is unmuted.

If no windows match when you press the hotkey, or no targets have been configured, a tray notification explains what to do.

## Using the tray icon

- **Double-click** the tray icon to hide / show target windows.
- **Right-click** for the menu:
  - **Hide target windows / Show hidden windows** — same as pressing the hotkey.
  - **Settings...** — edit shortcut, targets, and startup.
  - **Pause hotkey / Resume hotkey** — temporarily release the global shortcut without closing the app.
  - **Start with Windows** — toggles the per-user Run entry (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).
  - **Exit** — restores any hidden windows before quitting.

Launching `WindowHider.exe` a second time does not start another copy; it opens Settings in the running instance. Running `WindowHider.exe --settings` also opens Settings.

## Choosing targets

A window is hidden by the hotkey when it matches **any** rule in the list. Each rule uses one of three match modes:

| Mode | Matches |
| --- | --- |
| **Application (process name)** | Any window belonging to that process, e.g. `notepad.exe` or `chrome`. The `.exe` suffix is optional; case is ignored. |
| **Window title contains** | Any window whose title contains the text, case-insensitively. |
| **Application and title** | Both must match (AND). |

Notes:

- **Add window...** lists the visible top-level windows open right now. Tick one or more rows, pick how they should match under *When this window is open, hide:*, and click **Add selected**:
  - *All windows from the same app* — records only the process name (matches every window of that app, including new ones).
  - *Only this title, from the same app* — records the process name plus the window's full title.
  - *Only this title, from any app* — records only the full title text.
- **Add rule...** creates a rule by hand (process name, title text, or both).
- **Edit...** changes the selected rule; **Remove** deletes it.
- Rules apply to windows opened later too — for example, a process rule for `notepad.exe` will also hide Notepad windows you open after pressing the hotkey.

## Muting hidden apps

While any target windows are hidden, Window Hider mutes their applications in the Windows Volume Mixer (the speaker icon next to the app — the same setting as the mixer itself, via the Core Audio session API). Unhiding restores the sound.

- **Per application, not per window.** Windows audio sessions belong to a process, so hiding one Firefox window mutes *all* Firefox audio — including any other Firefox window still on screen. The app is matched by executable name across every active playback device.
- **Already-muted apps stay muted.** Only mute states that Window Hider changed are undone on restore.
- **Sessions created while hidden are muted too.** The mixer state is re-checked every ~2 seconds while windows are hidden, so an app that starts playing audio after being hidden is silenced as well. If you manually unmute a hidden app in the mixer, it will be muted again on the next check.
- **System Sounds are never muted.**
- **Exclusive-mode audio is not affected.** Applications using WASAPI exclusive / ASIO bypass the mixer.
- **Unmuting happens on restore, Exit, and unexpected-exception cleanup.** After a hard crash or power loss, a mute applied by Window Hider may remain until you unmute the app in the Volume Mixer or close it.
- Turn the feature off with the **Mute hidden apps in the Windows Volume Mixer** checkbox in Settings if you don't want it (enabled by default).

## Changing the shortcut

Click the shortcut box in Settings and press the new combination (`Ctrl`, `Alt`, or `Win` plus a regular key or F-key; `Shift` may be added). Press `Esc` to cancel recording. If the combination is incomplete or already owned by Windows or another app, **Save** shows a warning and keeps Settings open so you can record a different one.

## Behavior details

- Hiding uses `ShowWindow(SW_HIDE)` — the window truly disappears (taskbar button removed, absent from Alt+Tab and the desktop). It is not minimized and not moved off-screen.
- Restoring re-shows each hidden window independently and preserves whether it was normal, maximized, or minimized beforehand.
- If a hidden window is shown again by something else (another app, or the user reopening it from a jump list), it is dropped from the hidden set and the hotkey goes back to hide mode for the remaining/all matching windows.
- If a hidden window is closed while hidden, it is simply skipped on restore.
- Window Hider never targets its own windows, the desktop, the taskbar, or other shell surfaces, and ignores top-level windows that have no title.
- Settings changes are validated before saving. If the configured shortcut cannot be registered when the app starts, the tray icon shows "hotkey unavailable" and a notification lets you open Settings to pick another one.

## Settings file

Settings are stored as XML at `%APPDATA%\WindowHider\settings.xml`:

```xml
<WindowHiderSettings>
  <HotkeyModifiers>3</HotkeyModifiers>   <!-- MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8 -->
  <HotkeyKey>72</HotkeyKey>              <!-- virtual-key code; 72 = 'H' -->
  <Paused>false</Paused>
  <MuteHiddenApps>true</MuteHiddenApps>
  <Rules>
    <Rule>
      <ProcessName>notepad.exe</ProcessName>
      <TitleContains />
    </Rule>
    <Rule>
      <ProcessName />
      <TitleContains>Project Notes</TitleContains>
    </Rule>
  </Rules>
</WindowHiderSettings>
```

Set the environment variable `WINDOWHIDER_CONFIG_DIR` to a folder path to make Window Hider read/write `settings.xml` there instead (useful for portable use and for the tests). If the file is missing or unreadable, defaults are used and the problem is reported.

## Building

Requirements: Windows with .NET Framework 4.x (the built-in `csc.exe` is used; no Visual Studio or SDK needed).

```bat
build.cmd
```

This compiles `src\*.cs` into `dist\WindowHider.exe`, then compiles and runs the automated test suite in `tests\TestProgram.cs`. Options:

```bat
build.cmd -SkipTests   :: build the app only
build.cmd -Clean       :: delete dist\ and tests\bin\ first
```

The icon `assets\app.ico` is checked in; if it is missing, the build regenerates it with `tools\make-icon.ps1`. The manifest (`src\app.manifest`) makes the app per-monitor DPI aware and enables common controls v6.

## Testing

- **Unit and integration tests** (run by `build.cmd`, or directly after building): `tests\bin\WindowHider.Tests.exe` covers rule matching, settings/defaults/sanitizing, shortcut parsing and recording, startup-entry toggling, global hotkey registration and conflict detection, settings persistence/corruption, audio-session muting/unmuting (using a helper process that opens a silent playback stream), and real-window hide/restore for normal and maximized windows, title-only, process-only and combined rules, external re-show pruning, and closing a window while hidden.
- **End-to-end hotkey test**:

  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\integration.ps1
  ```

  It starts the built app with an isolated config folder, launches a test window, presses the real global hotkey (`Ctrl+Alt+Shift+F10` for the test only) and verifies the window is hidden (and its taskbar button disappears), restored, and that repeated hide/restore cycles work. Close any running Window Hider first; the script kills its own app and test window when done.

## Limitations and notes

- Only top-level windows with a title bar can be targeted. Tool windows, popups, and child controls are not.
- Store-app windows (for example Settings or Calculator, hosted by `ApplicationFrameHost.exe`) are matched using the hosted app's real process name where Windows exposes it.
- Windows running elevated (as administrator) or protected windows may not respond when Window Hider is not elevated; if a target refuses to hide or restore, run `WindowHider.exe` as administrator.
- The hotkey must be free: Windows-reserved combinations (for example `Win+L`) and shortcuts already registered by other apps cannot be used. Settings reports this when you try to record them.
- If Window Hider exits unexpectedly it attempts to restore hidden windows; the normal **Exit** command always restores them first.
- Per-user startup entry: enabling "Start with Windows" writes the path of the executable you are running, so move the exe first and re-enable if you relocate it.

## Project layout

```text
src\                 Application source (C# 5, WinForms)
  Program.cs         Entry point, single-instance handling, --settings flag
  TrayApplicationContext.cs   Tray icon, menus, hotkey toggling, settings flow
  SettingsForm.cs / HotkeyTextBox.cs / WindowPickerForm.cs / RuleDialog.cs / UiHelpers.cs   UI
  WindowEngine.cs    Hide / restore state machine for target windows
  AudioSessionMuter.cs   Core Audio COM interop: mutes/unmutes hidden apps' sessions
  WindowEnumerator.cs / WindowActivation.cs / NativeMethods.cs   Win32 interop helpers
  TargetRule.cs / AppSettings.cs / SettingsStore.cs / HotkeySpec.cs / HotkeyManager.cs / StartupManager.cs
  AppIcon.cs / AssemblyInfo.cs / app.manifest
assets\app.ico       Application and tray icon
docs\settings.png    Screenshot used in this README
dist\WindowHider.exe Built application (the file to run)
tests\               Automated tests (TestProgram.cs, MuteHelper.cs) and end-to-end scripts
tools\make-icon.ps1  Regenerates assets\app.ico
build.ps1 / build.cmd  Build and test script
```
