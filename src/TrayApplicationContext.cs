using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace WindowHider
{
    public class TrayApplicationContext : ApplicationContext
    {
        private enum BalloonAction { None, OpenSettings }

        private readonly string settingsPath;
        private readonly bool openSettingsOnStart;
        private readonly string loadError;
        private readonly WindowHiderEngine engine;
        private readonly AudioSessionMuter audioMuter;
        private readonly System.Windows.Forms.Timer audioTimer;
        private readonly HotkeyManager hotkeys;
        private readonly NotifyIcon trayIcon;
        private readonly Icon trayIconImage;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem toggleItem;
        private readonly ToolStripMenuItem pauseItem;
        private readonly ToolStripMenuItem startupItem;
        private readonly System.Windows.Forms.Timer startupTimer;
        private readonly Control invoker;
        private readonly EventWaitHandle showSettingsEvent;
        private readonly Thread settingsListener;

        private AppSettings settings;
        private SettingsForm openSettingsForm;
        private string hotkeyError;
        private BalloonAction balloonAction = BalloonAction.None;
        private bool exiting;
        private bool handlingFatal;

        public TrayApplicationContext(string settingsPath, bool openSettingsOnStart)
        {
            this.settingsPath = settingsPath;
            this.openSettingsOnStart = openSettingsOnStart;

            settings = SettingsStore.Load(settingsPath, out loadError);
            engine = new WindowHiderEngine();
            audioMuter = new AudioSessionMuter();
            audioTimer = new System.Windows.Forms.Timer();
            audioTimer.Interval = 2000;
            audioTimer.Tick += OnAudioTimerTick;
            hotkeys = new HotkeyManager();
            hotkeys.HotkeyPressed += delegate { ToggleWindows(); };

            invoker = new Control();
            IntPtr unused = invoker.Handle;

            menu = new ContextMenuStrip();
            menu.Font = new Font("Segoe UI", 9.5f);
            menu.ShowItemToolTips = true;

            toggleItem = new ToolStripMenuItem("Hide target windows");
            toggleItem.Font = new Font(menu.Font, FontStyle.Bold);
            toggleItem.Click += delegate { ToggleWindows(); };
            menu.Items.Add(toggleItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Settings...");
            settingsItem.Click += delegate { ShowSettings(); };
            menu.Items.Add(settingsItem);

            pauseItem = new ToolStripMenuItem("Pause hotkey");
            pauseItem.Click += delegate { TogglePaused(); };
            menu.Items.Add(pauseItem);

            startupItem = new ToolStripMenuItem("Start with Windows");
            startupItem.Click += delegate { ToggleStartup(); };
            menu.Items.Add(startupItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate { ExitApplication(); };
            menu.Items.Add(exitItem);
            menu.Opening += delegate { RefreshState(); };

            trayIconImage = AppIcon.GetSmall();
            trayIcon = new NotifyIcon();
            trayIcon.Icon = trayIconImage;
            trayIcon.Text = "Window Hider";
            trayIcon.ContextMenuStrip = menu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += delegate { ToggleWindows(); };
            trayIcon.BalloonTipClicked += delegate
            {
                if (balloonAction == BalloonAction.OpenSettings) ShowSettings();
            };

            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            try
            {
                showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WindowHider.ShowSettings");
                settingsListener = new Thread(SettingsListenerLoop);
                settingsListener.IsBackground = true;
                settingsListener.Start();
            }
            catch (Exception)
            {
                showSettingsEvent = null;
                settingsListener = null;
            }

            ApplyHotkeyRegistration(false);
            RefreshState();

            startupTimer = new System.Windows.Forms.Timer();
            startupTimer.Interval = 200;
            startupTimer.Tick += OnStartupTick;
            startupTimer.Start();
        }

        private void SettingsListenerLoop()
        {
            while (true)
            {
                try
                {
                    if (!showSettingsEvent.WaitOne()) continue;
                }
                catch (ObjectDisposedException) { return; }
                catch (AbandonedMutexException) { }
                if (exiting) return;
                try
                {
                    if (invoker.IsDisposed) return;
                    invoker.BeginInvoke((MethodInvoker)delegate { ShowSettings(); });
                }
                catch (InvalidOperationException) { return; }
            }
        }

        private void OnStartupTick(object sender, EventArgs e)
        {
            startupTimer.Stop();
            startupTimer.Dispose();
            if (exiting) return;

            if (openSettingsOnStart)
            {
                ShowSettings();
            }
            if (!string.IsNullOrEmpty(loadError) && !openSettingsOnStart)
            {
                ShowBalloon("Settings file problem", loadError, ToolTipIcon.Warning, BalloonAction.OpenSettings);
            }
            else if (!string.IsNullOrEmpty(hotkeyError) && !openSettingsOnStart)
            {
                ShowBalloon("Shortcut unavailable", hotkeyError + " Open Settings to choose another shortcut.", ToolTipIcon.Warning, BalloonAction.OpenSettings);
            }
        }

        private bool ApplyHotkeyRegistration(bool showBalloonOnFailure)
        {
            hotkeys.Unregister();
            hotkeyError = null;
            if (settings.Paused) return true;

            string error;
            if (!hotkeys.Register(settings.Hotkey, out error))
            {
                hotkeyError = error;
                if (showBalloonOnFailure)
                {
                    ShowBalloon("Shortcut unavailable", error + " Open Settings to choose another shortcut.", ToolTipIcon.Warning, BalloonAction.OpenSettings);
                }
                return false;
            }
            return true;
        }

        private string ValidateHotkey(HotkeySpec candidate)
        {
            if (hotkeys.IsRegistered && hotkeys.Current != null && hotkeys.Current.Equals(candidate)) return null;
            string error;
            if (!HotkeyManager.TestRegistration(candidate, out error)) return error;
            return null;
        }

        private void ToggleWindows()
        {
            if (exiting) return;
            try
            {
                if (engine.HasHiddenWindows)
                {
                    int restored = engine.RestoreAll();
                    if (restored == 0)
                    {
                        RefreshState();
                        ShowBalloon("Nothing to restore", "The hidden windows were closed in the meantime. Press the hotkey again to hide matching windows.", ToolTipIcon.Info, BalloonAction.None);
                    }
                }
                else
                {
                    if (settings.Rules == null || settings.Rules.Count == 0)
                    {
                        ShowBalloon("No targets yet", "Open Settings to choose which windows " + settings.Hotkey.DisplayString + " should hide.", ToolTipIcon.Info, BalloonAction.OpenSettings);
                        return;
                    }
                    int hidden = engine.HideMatching(settings.Rules);
                    if (hidden == 0)
                    {
                        ShowBalloon("No matching windows", "No open windows matched your targets. Open Settings to add or adjust them.", ToolTipIcon.Info, BalloonAction.OpenSettings);
                    }
                }
            }
            catch (Exception ex)
            {
                ShowBalloon("Could not toggle windows", ex.Message, ToolTipIcon.Warning, BalloonAction.None);
            }
            RefreshState();
        }

        private void ShowSettings()
        {
            if (exiting) return;
            if (openSettingsForm != null && !openSettingsForm.IsDisposed)
            {
                openSettingsForm.Activate();
                WindowActivation.ForceForeground(openSettingsForm.Handle);
                return;
            }

            bool startupEnabled = GetStartupEnabled();
            SettingsForm form = new SettingsForm(settings, ValidateHotkey, startupEnabled);
            form.Shown += delegate
            {
                form.Activate();
                WindowActivation.ForceForeground(form.Handle);
            };
            openSettingsForm = form;
            try
            {
                if (form.ShowDialog() != DialogResult.OK) return;

                AppSettings previous = settings;
                AppSettings updated = form.ResultSettings;
                settings = updated;
                if (!TrySaveSettings()) { settings = previous; return; }

                bool desiredStartup = form.StartWithWindows;
                if (desiredStartup != GetStartupEnabled())
                {
                    try
                    {
                        StartupManager.SetEnabled(desiredStartup);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("The settings were saved, but the Windows startup setting could not be updated.\n\n" + ex.Message,
                            "Start with Windows", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }

                if (!updated.Paused && (!previous.Hotkey.Equals(updated.Hotkey) || !hotkeys.IsRegistered))
                {
                    ApplyHotkeyRegistration(true);
                }
            }
            finally
            {
                openSettingsForm = null;
                form.Dispose();
                RefreshState();
            }
        }

        private void TogglePaused()
        {
            if (exiting) return;
            if (!settings.Paused)
            {
                bool old = settings.Paused;
                settings.Paused = true;
                if (!TrySaveSettings()) { settings.Paused = old; return; }
                hotkeys.Unregister();
                hotkeyError = null;
            }
            else
            {
                string error;
                if (!hotkeys.Register(settings.Hotkey, out error))
                {
                    hotkeyError = error;
                    MessageBox.Show("The hotkey could not be resumed.\n\n" + error, "Window Hider", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    RefreshState();
                    return;
                }
                settings.Paused = false;
                hotkeyError = null;
                TrySaveSettings();
            }
            RefreshState();
        }

        private void ToggleStartup()
        {
            if (exiting) return;
            try
            {
                StartupManager.SetEnabled(!StartupManager.IsEnabledForCurrentExecutable());
            }
            catch (Exception ex)
            {
                MessageBox.Show("The Windows startup setting could not be updated.\n\n" + ex.Message,
                    "Start with Windows", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            RefreshState();
        }

        private bool GetStartupEnabled()
        {
            try { return StartupManager.IsEnabledForCurrentExecutable(); }
            catch (Exception) { return false; }
        }

        private bool TrySaveSettings()
        {
            try
            {
                SettingsStore.Save(settingsPath, settings);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("The settings could not be saved.\n\n" + ex.Message,
                    "Window Hider", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private void RefreshState()
        {
            if (exiting || trayIcon == null) return;
            int hidden = engine.HiddenCount;
            string shortcut = settings.Paused ? "" : settings.Hotkey.DisplayString;

            toggleItem.Text = hidden > 0 ? "Show hidden windows" : "Hide target windows";
            toggleItem.ShortcutKeyDisplayString = shortcut;
            toggleItem.ToolTipText = (!settings.Paused && !string.IsNullOrEmpty(hotkeyError)) ? hotkeyError : "";
            pauseItem.Checked = settings.Paused;
            pauseItem.Text = settings.Paused ? "Resume hotkey" : "Pause hotkey";
            startupItem.Checked = GetStartupEnabled();

            string tip = "Window Hider";
            if (settings.Paused) tip += " (hotkey paused)";
            else if (hidden > 0) tip += " - " + hidden + (hidden == 1 ? " window hidden" : " windows hidden");
            else if (!string.IsNullOrEmpty(hotkeyError)) tip += " - hotkey unavailable";
            else tip += " - " + shortcut;
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            trayIcon.Text = tip;
            ReconcileAudio();
        }

        /// <summary>
        /// Keeps the Windows Volume Mixer mute state in line with the hidden windows:
        /// mutes the apps owning hidden windows while any are hidden, unmutes on restore.
        /// Re-run periodically while hidden to catch sessions created after hiding and
        /// externally re-shown windows.
        /// </summary>
        private void ReconcileAudio()
        {
            try
            {
                bool shouldMute = !exiting && settings.MuteHiddenApps && engine.HasHiddenWindows;
                if (!shouldMute && audioMuter.TrackedCount == 0)
                {
                    if (audioTimer != null) audioTimer.Stop();
                    return;
                }

                List<string> processNames = null;
                if (shouldMute)
                {
                    processNames = new List<string>();
                    foreach (HiddenWindowRecord record in engine.HiddenWindows)
                    {
                        if (record.Info != null && !string.IsNullOrEmpty(record.Info.ProcessName))
                            processNames.Add(record.Info.ProcessName);
                    }
                }
                audioMuter.Reconcile(processNames);

                if (audioTimer != null)
                {
                    if (!exiting && settings.MuteHiddenApps && engine.HasHiddenWindows)
                    {
                        if (!audioTimer.Enabled) audioTimer.Start();
                    }
                    else
                    {
                        audioTimer.Stop();
                    }
                }
            }
            catch (Exception)
            {
                // Audio control is best-effort and must never break hiding or restoring windows.
            }
        }

        private void OnAudioTimerTick(object sender, EventArgs e)
        {
            if (exiting) return;
            ReconcileAudio();
        }

        private void ShowBalloon(string title, string message, ToolTipIcon icon, BalloonAction action)
        {
            if (exiting || trayIcon == null) return;
            balloonAction = action;
            if (message == null) message = "";
            if (message.Length > 240) message = message.Substring(0, 237) + "...";
            try { trayIcon.ShowBalloonTip(5000, title, message, icon); }
            catch (Exception) { }
        }

        private void ExitApplication()
        {
            if (exiting) return;
            exiting = true;
            try { engine.RestoreAll(); }
            catch (Exception) { }
            try { audioTimer.Stop(); }
            catch (Exception) { }
            try { audioMuter.Reconcile(null); }
            catch (Exception) { }
            try { hotkeys.Unregister(); }
            catch (Exception) { }
            try { trayIcon.Visible = false; }
            catch (Exception) { }
            if (invoker.IsHandleCreated)
            {
                try { invoker.BeginInvoke((MethodInvoker)delegate { ExitThread(); }); }
                catch (Exception) { ExitThread(); }
            }
            else
            {
                ExitThread();
            }
        }

        private void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            HandleFatal(e.Exception);
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            try { engine.RestoreAll(); }
            catch (Exception) { }
            try { audioMuter.Reconcile(null); }
            catch (Exception) { }
        }

        private void HandleFatal(Exception ex)
        {
            if (handlingFatal) return;
            handlingFatal = true;
            try { engine.RestoreAll(); }
            catch (Exception) { }
            try { audioMuter.Reconcile(null); }
            catch (Exception) { }
            try
            {
                MessageBox.Show("Window Hider hit an unexpected error and will close. Any hidden windows have been restored.\n\n" + ex.Message,
                    "Window Hider", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception) { }
            exiting = true;
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (startupTimer != null) startupTimer.Dispose();
                if (audioTimer != null) audioTimer.Dispose();
                if (hotkeys != null) hotkeys.Dispose();
                if (trayIcon != null) trayIcon.Dispose();
                if (trayIconImage != null) trayIconImage.Dispose();
                if (menu != null) menu.Dispose();
                if (invoker != null) invoker.Dispose();
                if (showSettingsEvent != null) showSettingsEvent.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
