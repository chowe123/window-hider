using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowHider.Tests
{
    internal static class TestProgram
    {
        private static int passed;
        private static int failed;

        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Run("TargetRule matching and normalization", TestRuleMatching);
            Run("AppSettings defaults, cloning and sanitizing", TestAppSettings);
            Run("HotkeySpec modifiers and display names", TestHotkeySpec);
            Run("SettingsStore save, load and corruption handling", TestSettingsStore);
            Run("StartupManager toggles the Windows Run entry", TestStartupManager);
            Run("HotkeyTextBox records, rejects and cancels shortcuts", TestHotkeyRecorder);
            Run("Global hotkey registration and conflict detection", TestHotkeyRegistration);
            Run("AudioSessionMuter mutes and unmutes app sessions", TestAudioSessionMuting);
            Run("WindowHiderEngine hides and restores real windows", TestEngineIntegration);

            Console.WriteLine();
            Console.WriteLine("Passed: " + passed + ", Failed: " + failed);
            return failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine("[FAIL] " + name + ": " + ex.Message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void TestRuleMatching()
        {
            WindowInfo chrome = new WindowInfo();
            chrome.Handle = new IntPtr(123);
            chrome.ProcessName = "chrome.exe";
            chrome.Title = "Project Alpha - Google Chrome";

            Assert(new TargetRule("chrome", "").Matches(chrome), "process name without .exe should match");
            Assert(new TargetRule("CHROME.EXE", "").Matches(chrome), "process match should be case-insensitive");
            Assert(new TargetRule("", "project alpha").Matches(chrome), "title contains should be case-insensitive");
            Assert(new TargetRule("chrome.exe", "google chrome").Matches(chrome), "combined rule should match when both parts match");
            Assert(!new TargetRule("msedge.exe", "alpha").Matches(chrome), "combined rule must reject a different process");
            Assert(!new TargetRule("chrome.exe", "beta").Matches(chrome), "combined rule must reject a different title");
            Assert(!new TargetRule("", "").Matches(chrome), "empty rule must not match");
            Assert(!new TargetRule("chrom", "").Matches(chrome), "process names must not match by prefix");

            Assert(TargetRule.NormalizeProcessName("  \"C:\\Program Files\\My App\\MyApp.exe\"  ") == "MyApp.exe", "path and quotes should be normalized away");
            Assert(TargetRule.NormalizeProcessName("C:/Tools/notepad") == "notepad", "forward-slash path should be normalized");
            Assert(TargetRule.NormalizeProcessName("  ") == "", "blank process should normalize to empty");
            Assert(TargetRule.NormalizeTitle("  Hello World  ") == "Hello World", "title should be trimmed");
            Assert(TargetRule.ProcessNamesEqual("notepad", "NOTEPAD.EXE"), "process equality should ignore .exe and case");
            Assert(!TargetRule.ProcessNamesEqual("note", "notepad"), "process equality must not accept prefixes");

            TargetRule combined = new TargetRule("notepad.exe", "Notes");
            Assert(combined.KindLabel == "App + title", "unexpected kind label: " + combined.KindLabel);
            Assert(combined.ValueLabel.Contains("notepad.exe") && combined.ValueLabel.Contains("\"Notes\""), "value label should show both parts");
            Assert(combined.SameTarget(new TargetRule("NOTEPAD", "notes")), "duplicate detection should ignore case and .exe");
            TargetRule copy = combined.Clone();
            copy.TitleContains = "Changed";
            Assert(combined.TitleContains == "Notes", "clone must be independent");
        }

        private static void TestAppSettings()
        {
            AppSettings settings = new AppSettings();
            Assert(settings.Hotkey.Equals(HotkeySpec.Default), "default hotkey should be Ctrl+Alt+H");
            Assert(settings.Hotkey.DisplayString == "Ctrl+Alt+H", "unexpected default display: " + settings.Hotkey.DisplayString);
            Assert(settings.Rules != null && settings.Rules.Count == 0, "default rules should be empty");
            Assert(settings.MuteHiddenApps, "MuteHiddenApps should default to true");

            settings.MuteHiddenApps = false;
            AppSettings muteClone = settings.Clone();
            Assert(!muteClone.MuteHiddenApps, "Clone should copy MuteHiddenApps");
            muteClone.MuteHiddenApps = true;
            Assert(!settings.MuteHiddenApps, "changing the clone must not affect the original");
            settings.MuteHiddenApps = true;

            settings.HotkeyKey = 0;
            settings.Rules.Add(new TargetRule("notepad.exe", ""));
            settings.Rules.Add(new TargetRule("NOTEPAD", ""));
            settings.Rules.Add(new TargetRule("", "Secret"));
            settings.Rules.Add(new TargetRule("", "secret"));
            settings.Rules.Add(new TargetRule("", ""));
            settings.Rules.Add(null);
            settings.Sanitize();
            Assert(settings.Hotkey.Equals(HotkeySpec.Default), "invalid hotkey should fall back to default");
            Assert(settings.Rules.Count == 2, "sanitize should remove duplicates and empty rules, got " + settings.Rules.Count);

            AppSettings clone = settings.Clone();
            clone.Rules[0].TitleContains = "Changed";
            Assert(settings.Rules[0].TitleContains == "", "cloned settings must not share rule objects");
        }

        private static void TestHotkeySpec()
        {
            HotkeySpec fromKeys = HotkeySpec.FromKeyData(Keys.Control | Keys.Alt | Keys.H, false);
            Assert(fromKeys.Equals(HotkeySpec.Default), "FromKeyData should build Ctrl+Alt+H");
            Assert(fromKeys.IsValid, "Ctrl+Alt+H should be valid");

            HotkeySpec winCombo = HotkeySpec.FromKeyData(Keys.Control | Keys.Shift | Keys.F12, true);
            Assert(winCombo.DisplayString == "Ctrl+Shift+Win+F12", "unexpected display: " + winCombo.DisplayString);
            Assert(winCombo.IsValid, "Ctrl+Shift+Win+F12 should be valid");

            Assert(HotkeySpec.KeyToDisplayName(Keys.D5) == "5", "digit mapping failed");
            Assert(HotkeySpec.KeyToDisplayName(Keys.F5) == "F5", "function key mapping failed");
            Assert(HotkeySpec.KeyToDisplayName(Keys.OemQuestion) == "/", "punctuation mapping failed");
            Assert(HotkeySpec.KeyToDisplayName(Keys.NumPad7) == "Num 7", "numpad mapping failed");

            Assert(!new HotkeySpec(HotkeySpec.ModShift, Keys.A).IsValid, "Shift-only shortcuts should be rejected");
            Assert(!new HotkeySpec(HotkeySpec.ModControl, Keys.ControlKey).IsValid, "modifier-only shortcuts should be rejected");
            Assert(new HotkeySpec(HotkeySpec.ModAlt | HotkeySpec.ModNoRepeat, Keys.Space).IsValid, "Alt+Space should be valid");
            Assert(new HotkeySpec(HotkeySpec.ModAlt | HotkeySpec.ModNoRepeat, Keys.Space).Modifiers == HotkeySpec.ModAlt, "NoRepeat must not be stored as a user modifier");
        }

        private static void TestSettingsStore()
        {
            string dir = Path.Combine(Path.GetTempPath(), "WindowHiderTests_" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "nested", "settings.xml");
            try
            {
                Assert(!File.Exists(path), "test file should not exist yet");
                string error;
                AppSettings fresh = SettingsStore.Load(path, out error);
                Assert(error == null, "loading a missing file should not report an error");
                Assert(fresh.Rules.Count == 0 && fresh.Hotkey.Equals(HotkeySpec.Default), "missing file should yield defaults");

                AppSettings settings = new AppSettings();
                settings.Hotkey = new HotkeySpec(HotkeySpec.ModControl | HotkeySpec.ModShift | HotkeySpec.ModWin, Keys.K);
                settings.Paused = true;
                settings.MuteHiddenApps = false;
                settings.Rules.Add(new TargetRule("notepad.exe", ""));
                settings.Rules.Add(new TargetRule("chrome.exe", "Project <Alpha> & \"Beta\""));
                SettingsStore.Save(path, settings);
                Assert(File.Exists(path), "settings file should have been created");
                Assert(!File.Exists(path + ".tmp"), "temporary file should not be left behind");

                AppSettings loaded = SettingsStore.Load(path, out error);
                Assert(error == null, "loading a valid file should not report an error: " + error);
                Assert(loaded.Hotkey.Equals(settings.Hotkey), "hotkey did not round-trip");
                Assert(loaded.Paused, "paused flag did not round-trip");
                Assert(!loaded.MuteHiddenApps, "MuteHiddenApps did not round-trip");
                Assert(loaded.Rules.Count == 2, "rule count did not round-trip");
                Assert(loaded.Rules[1].ProcessName == "chrome.exe" && loaded.Rules[1].TitleContains == "Project <Alpha> & \"Beta\"", "XML-special characters did not round-trip");

                SettingsStore.Save(path, settings);
                Assert(SettingsStore.Load(path, out error).Rules.Count == 2, "overwriting an existing settings file should work");

                File.WriteAllText(path, "<WindowHiderSettings><this is not valid xml");
                AppSettings broken = SettingsStore.Load(path, out error);
                Assert(!string.IsNullOrEmpty(error), "corrupt settings should report an error");
                Assert(broken.Rules.Count == 0 && broken.Hotkey.Equals(HotkeySpec.Default), "corrupt settings should yield defaults");

                File.WriteAllText(path,
                    "<WindowHiderSettings><HotkeyModifiers>0</HotkeyModifiers><HotkeyKey>0</HotkeyKey><Paused>false</Paused><Rules>" +
                    "<Rule><ProcessName>notepad</ProcessName><TitleContains></TitleContains></Rule>" +
                    "<Rule><ProcessName>NOTEPAD.EXE</ProcessName><TitleContains></TitleContains></Rule>" +
                    "<Rule><ProcessName></ProcessName><TitleContains>   </TitleContains></Rule>" +
                    "</Rules></WindowHiderSettings>");
                AppSettings cleaned = SettingsStore.Load(path, out error);
                Assert(error == null, "valid XML with invalid values should load without error");
                Assert(cleaned.Hotkey.Equals(HotkeySpec.Default), "invalid stored hotkey should be repaired");
                Assert(cleaned.Rules.Count == 1, "stored duplicates and blanks should be removed");
                Assert(cleaned.MuteHiddenApps, "settings saved before the mute option existed should default it to true");
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception) { }
            }
        }

        private static void TestStartupManager()
        {
            const string runPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
            const string valueName = "WindowHider";
            object original = null;
            RegistryValueKind originalKind = RegistryValueKind.String;
            bool hadOriginal = false;
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(runPath, false))
            {
                if (key != null)
                {
                    object value = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if (value != null)
                    {
                        hadOriginal = true;
                        original = value;
                        originalKind = key.GetValueKind(valueName);
                    }
                }
            }

            try
            {
                StartupManager.SetEnabled(false);
                Assert(!StartupManager.IsEnabledForCurrentExecutable(), "startup should be disabled after SetEnabled(false)");

                StartupManager.SetEnabled(true);
                Assert(StartupManager.IsEnabledForCurrentExecutable(), "startup should be enabled after SetEnabled(true)");
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(runPath, false))
                {
                    string command = key == null ? null : key.GetValue(valueName) as string;
                    string expected = "\"" + Path.GetFullPath(Application.ExecutablePath) + "\"";
                    Assert(string.Equals(command, expected, StringComparison.OrdinalIgnoreCase), "Run entry should contain the quoted executable path, got: " + command);
                }

                StartupManager.SetEnabled(false);
                Assert(!StartupManager.IsEnabledForCurrentExecutable(), "startup should be disabled again");
            }
            finally
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(runPath))
                {
                    if (key != null)
                    {
                        if (hadOriginal) key.SetValue(valueName, original, originalKind);
                        else key.DeleteValue(valueName, false);
                    }
                }
            }
        }

        private static bool SendRecorderKeys(HotkeyTextBox box, Keys keyData)
        {
            MethodInfo method = typeof(HotkeyTextBox).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(method != null, "HotkeyTextBox.ProcessCmdKey was not found");
            Message message = Message.Create(IntPtr.Zero, 0x0100, (IntPtr)((int)keyData & 0xFF), IntPtr.Zero);
            object[] arguments = new object[] { message, keyData };
            return (bool)method.Invoke(box, arguments);
        }

        private static void TestHotkeyRecorder()
        {
            using (HotkeyTextBox box = new HotkeyTextBox())
            {
                int changes = 0;
                box.ShortcutChanged += delegate { changes++; };
                Assert(box.Shortcut.DisplayString == "Ctrl+Alt+H", "recorder should start with the default shortcut");

                box.BeginRecord();
                Assert(box.IsRecording, "BeginRecord should start recording");
                Assert(SendRecorderKeys(box, Keys.Control | Keys.Alt | Keys.J), "recorder should consume a valid key combination");
                Assert(!box.IsRecording, "recording should end after a valid combination");
                Assert(box.Shortcut.DisplayString == "Ctrl+Alt+J", "recorder should capture Ctrl+Alt+J, got " + box.Shortcut.DisplayString);
                Assert(changes == 1, "ShortcutChanged should fire once, fired " + changes);

                box.BeginRecord();
                Assert(SendRecorderKeys(box, Keys.K), "recorder should consume a plain letter while recording");
                Assert(box.IsRecording, "a shortcut without Ctrl/Alt/Win must keep recording");
                Assert(box.Shortcut.DisplayString == "Ctrl+Alt+J" && changes == 1, "rejected shortcut must not change the value");

                Assert(SendRecorderKeys(box, Keys.Shift | Keys.A), "recorder should consume Shift+A");
                Assert(box.IsRecording, "Shift-only shortcut must be rejected");
                Assert(SendRecorderKeys(box, Keys.ControlKey | Keys.Control), "recorder should consume a modifier-only press");
                Assert(box.IsRecording, "modifier-only press must be ignored");

                Assert(SendRecorderKeys(box, Keys.Escape), "Esc should be consumed while recording");
                Assert(!box.IsRecording, "Esc should cancel recording");
                Assert(box.Shortcut.DisplayString == "Ctrl+Alt+J" && changes == 1, "Esc must keep the previous shortcut");

                box.BeginRecord();
                Assert(SendRecorderKeys(box, Keys.Control | Keys.Shift | Keys.F8), "recorder should consume Ctrl+Shift+F8");
                Assert(!box.IsRecording && box.Shortcut.DisplayString == "Ctrl+Shift+F8", "F-key combination should be captured");
                Assert(changes == 2, "ShortcutChanged should fire for the second change");

                Assert(SendRecorderKeys(box, Keys.Enter), "Enter should be consumed when idle");
                Assert(box.IsRecording, "Enter should start recording when idle");
                Assert(SendRecorderKeys(box, Keys.Enter), "Enter should be consumed while recording");
                Assert(box.IsRecording, "Enter alone is not a valid shortcut and should keep recording");
                Assert(SendRecorderKeys(box, Keys.Escape) && !box.IsRecording, "Esc should cancel the second recording");
                Assert(changes == 2 && box.Shortcut.DisplayString == "Ctrl+Shift+F8", "cancelled recording must not notify or change the shortcut");
            }
        }

        private static void TestHotkeyRegistration()
        {
            HotkeyManager first = new HotkeyManager();
            HotkeyManager second = new HotkeyManager();
            try
            {
                HotkeySpec chosen = null;
                string error = null;
                Keys[] candidates = new Keys[] { Keys.F9, Keys.F10, Keys.F11, Keys.F12, Keys.F8, Keys.F7, Keys.F6 };
                foreach (Keys key in candidates)
                {
                    HotkeySpec candidate = new HotkeySpec(HotkeySpec.ModControl | HotkeySpec.ModAlt | HotkeySpec.ModShift, key);
                    if (first.Register(candidate, out error)) { chosen = candidate; break; }
                }
                Assert(chosen != null, "no free test shortcut could be registered: " + error);
                Assert(first.IsRegistered && first.Current.Equals(chosen), "manager should report the registered shortcut");

                Assert(!second.Register(chosen, out error), "registering the same shortcut twice must fail");
                Assert(!second.IsRegistered, "failed registration must not mark the manager as registered");
                Assert(error != null && error.Contains("already in use"), "conflict error should mention that it is in use: " + error);

                Assert(!HotkeyManager.TestRegistration(chosen, out error), "probe should detect an in-use shortcut");
                first.Unregister();
                Assert(!first.IsRegistered, "Unregister should clear the state");
                Assert(HotkeyManager.TestRegistration(chosen, out error), "probe should pass after the shortcut is released: " + error);

                Assert(first.Register(chosen, out error), "releasing then re-registering should work: " + error);
                Assert(first.Register(chosen, out error), "re-registering the manager's own shortcut should work: " + error);

                HotkeySpec invalid = new HotkeySpec(0, Keys.A);
                Assert(!first.Register(invalid, out error), "invalid shortcut must be rejected");
                Assert(!first.IsRegistered, "invalid shortcut should leave the manager unregistered");
            }
            finally
            {
                first.Dispose();
                second.Dispose();
            }
        }

        private static List<AudioSessionSnapshot> FindHelperSessions(int helperPid, string helperName)
        {
            List<AudioSessionSnapshot> result = new List<AudioSessionSnapshot>();
            foreach (AudioSessionSnapshot snap in AudioSessionMuter.GetSnapshot())
            {
                if (snap.ProcessId == (uint)helperPid && snap.State != AudioSessionState.Expired)
                    result.Add(snap);
            }
            return result;
        }

        private static bool AllSessionsMuted(List<AudioSessionSnapshot> sessions, bool expected, out string detail)
        {
            detail = "";
            foreach (AudioSessionSnapshot snap in sessions)
            {
                if (snap.IsMuted != expected)
                {
                    detail = "session " + snap.SessionKey + " (" + snap.ProcessName + " pid " + snap.ProcessId +
                             ") muted=" + snap.IsMuted + ", expected " + expected;
                    return false;
                }
            }
            return sessions.Count > 0;
        }

        private static void TestAudioSessionMuting()
        {
            string helperExe = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "WindowHiderMuteHelper.exe");
            Assert(File.Exists(helperExe), "mute helper was not built: " + helperExe);
            string helperName = Path.GetFileName(helperExe);

            Process helper = new Process();
            helper.StartInfo.FileName = helperExe;
            helper.StartInfo.UseShellExecute = false;
            helper.StartInfo.RedirectStandardOutput = true;
            helper.StartInfo.CreateNoWindow = true;
            AudioSessionMuter muter = new AudioSessionMuter();
            AudioSessionMuter other = new AudioSessionMuter();
            try
            {
                helper.Start();
                string line = helper.StandardOutput.ReadLine();
                Assert(line == "READY", "mute helper failed to start: " + line);

                List<AudioSessionSnapshot> sessions = new List<AudioSessionSnapshot>();
                Stopwatch wait = Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 5000)
                {
                    sessions = FindHelperSessions(helper.Id, helperName);
                    if (sessions.Count > 0) break;
                    Thread.Sleep(100);
                }
                Assert(sessions.Count > 0, "no audio session appeared for the mute helper");
                string detail;
                Assert(AllSessionsMuted(sessions, false, out detail), "helper sessions should start unmuted: " + detail);

                // A: every session of the hidden app is muted and tracked.
                int tracked = muter.Reconcile(new string[] { helperName });
                sessions = FindHelperSessions(helper.Id, helperName);
                Assert(tracked == sessions.Count && tracked > 0, "expected to track all " + sessions.Count + " helper sessions, tracked " + tracked);
                Assert(AllSessionsMuted(sessions, true, out detail), "helper sessions should be muted: " + detail);

                // B: unrelated targets don't touch the helper.
                Assert(other.Reconcile(new string[] { "wh-no-such-app-xyz.exe" }) == 0 && other.TrackedCount == 0, "unrelated app must not be tracked");
                Assert(AllSessionsMuted(FindHelperSessions(helper.Id, helperName), true, out detail), "helper should stay muted: " + detail);

                // C: sessions already muted by someone else are not claimed, and restoring that
                // other muter must not unmute them.
                Assert(other.Reconcile(new string[] { helperName }) == 0 && other.TrackedCount == 0, "sessions muted by another owner must not be claimed, tracked " + other.TrackedCount);
                other.Reconcile(null);
                Assert(AllSessionsMuted(FindHelperSessions(helper.Id, helperName), true, out detail), "a muter must not unmute sessions it did not mute: " + detail);

                // D: restoring unmutes what this muter muted.
                Assert(muter.Reconcile(new string[0]) == 0 && muter.TrackedCount == 0, "all sessions should be released");
                Assert(AllSessionsMuted(FindHelperSessions(helper.Id, helperName), false, out detail), "helper should be unmuted after restore: " + detail);

                // E: while hidden, a session we muted that gets unmuted by something else is muted again.
                tracked = muter.Reconcile(new string[] { helperName });
                Assert(tracked > 0 && AllSessionsMuted(FindHelperSessions(helper.Id, helperName), true, out detail), "helper should be muted again: " + detail);
                Assert(AudioSessionMuter.SetMuteForProcessForTests(helperName, false) > 0, "simulated external unmute did not reach the helper session");
                Assert(AllSessionsMuted(FindHelperSessions(helper.Id, helperName), false, out detail), "external unmute should have cleared mute: " + detail);
                muter.Reconcile(new string[] { helperName });
                Assert(AllSessionsMuted(FindHelperSessions(helper.Id, helperName), true, out detail), "hidden tracking should re-mute the session: " + detail);
                muter.Reconcile(null);
                Assert(AllSessionsMuted(FindHelperSessions(helper.Id, helperName), false, out detail), "final restore should unmute: " + detail);
            }
            finally
            {
                try { muter.Reconcile(null); } catch (Exception) { }
                try { other.Reconcile(null); } catch (Exception) { }
                try { if (helper.Id != 0 && !helper.HasExited) helper.Kill(); } catch (Exception) { }
                try { helper.Dispose(); } catch (Exception) { }
            }
        }

        private static void Pump(int milliseconds)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < milliseconds)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Application.DoEvents();
        }

        private static Form MakeWindow(string title, bool maximized, Point location)
        {
            Form form = new Form();
            form.Text = title;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = location;
            form.Size = new Size(360, 220);
            form.ShowInTaskbar = true;
            if (maximized) form.WindowState = FormWindowState.Maximized;
            form.Show();
            return form;
        }

        private static void TestEngineIntegration()
        {
            string id = Guid.NewGuid().ToString("N").Substring(0, 8);
            string alphaTitle = "WH Test Alpha " + id;
            string betaTitle = "WH Test Beta " + id;
            string keepTitle = "WH Test Keep " + id;
            string tempTitle = "WH Test Temp " + id;
            string processName = Process.GetCurrentProcess().ProcessName + ".exe";

            Form alpha = null, beta = null, keep = null, temp = null;
            try
            {
                alpha = MakeWindow(alphaTitle, false, new Point(100, 100));
                beta = MakeWindow(betaTitle, true, new Point(140, 140));
                keep = MakeWindow(keepTitle, false, new Point(180, 180));
                Pump(250);

                Assert(NativeMethods.IsWindowVisible(alpha.Handle), "alpha should start visible");
                Assert(NativeMethods.IsWindowVisible(keep.Handle), "keep should start visible");
                Assert(keep.WindowState == FormWindowState.Normal, "keep should start normal");

                WindowHiderEngine engine = new WindowHiderEngine(0xFFFFFFF0);
                List<TargetRule> rules = new List<TargetRule>();
                rules.Add(new TargetRule(processName, alphaTitle));
                rules.Add(new TargetRule(processName, betaTitle));

                int hidden = engine.HideMatching(rules);
                Pump(150);
                Assert(hidden == 2, "expected to hide 2 windows, hid " + hidden);
                Assert(!NativeMethods.IsWindowVisible(alpha.Handle), "alpha should be hidden (SW_HIDE, not minimized)");
                Assert(!NativeMethods.IsWindowVisible(beta.Handle), "beta should be hidden (SW_HIDE, not minimized)");
                Assert(alpha.WindowState != FormWindowState.Minimized, "alpha must not merely be minimized");
                Assert(beta.WindowState != FormWindowState.Minimized, "beta must not merely be minimized");
                Assert(NativeMethods.IsWindowVisible(keep.Handle), "unmatched window must stay visible");
                Assert(engine.HiddenCount == 2, "engine should track 2 hidden windows, got " + engine.HiddenCount);

                int restored = engine.RestoreAll();
                Pump(250);
                Assert(restored == 2, "expected to restore 2 windows, restored " + restored);
                Assert(NativeMethods.IsWindowVisible(alpha.Handle), "alpha should be visible again");
                Assert(NativeMethods.IsWindowVisible(beta.Handle), "beta should be visible again");
                Assert(alpha.WindowState == FormWindowState.Normal, "alpha should be restored to normal, was " + alpha.WindowState);
                Assert(beta.WindowState == FormWindowState.Maximized, "beta should be restored to maximized, was " + beta.WindowState);
                Assert(engine.HiddenCount == 0, "engine should have no hidden windows after restoring");

                // Title-only rule hides only the matching title, not every window of the process.
                hidden = engine.HideMatching(new TargetRule[] { new TargetRule("", keepTitle) });
                Pump(120);
                Assert(hidden == 1, "title-only rule should hide exactly one window, hid " + hidden);
                Assert(!NativeMethods.IsWindowVisible(keep.Handle), "keep should be hidden by its title");
                Assert(NativeMethods.IsWindowVisible(alpha.Handle) && NativeMethods.IsWindowVisible(beta.Handle), "title-only rule must not hide other windows");
                Assert(engine.RestoreAll() == 1, "title-only rule should restore one window");
                Pump(150);
                Assert(NativeMethods.IsWindowVisible(keep.Handle), "keep should be visible after title-only restore");
                Assert(keep.WindowState == FormWindowState.Normal, "keep should still be normal");

                // A combined rule needs both parts to match.
                hidden = engine.HideMatching(new TargetRule[] { new TargetRule("not-a-real-process.exe", keepTitle) });
                Assert(hidden == 0, "combined rule with the wrong process must not hide anything");
                Assert(NativeMethods.IsWindowVisible(keep.Handle), "keep must remain visible");

                // A process-only rule hides every matching window of the process, then restores all.
                hidden = engine.HideMatching(new TargetRule[] { new TargetRule(processName, "") });
                Pump(120);
                Assert(hidden >= 3, "process-only rule should hide all three test windows, hid " + hidden);
                Assert(!NativeMethods.IsWindowVisible(alpha.Handle) && !NativeMethods.IsWindowVisible(beta.Handle) && !NativeMethods.IsWindowVisible(keep.Handle), "all test windows should be hidden by process rule");
                Assert(engine.RestoreAll() >= 3, "process-only hide should restore all windows");
                Pump(200);
                Assert(NativeMethods.IsWindowVisible(alpha.Handle) && NativeMethods.IsWindowVisible(beta.Handle) && NativeMethods.IsWindowVisible(keep.Handle), "all test windows should be visible again");
                Assert(beta.WindowState == FormWindowState.Maximized, "beta should remain maximized after second restore, was " + beta.WindowState);

                // If something else shows one hidden window, the engine forgets it and restores the rest.
                hidden = engine.HideMatching(new TargetRule[] { new TargetRule("", alphaTitle), new TargetRule("", keepTitle) });
                Pump(120);
                Assert(hidden == 2, "expected 2 windows hidden before external-show test, hid " + hidden);
                NativeMethods.ShowWindow(alpha.Handle, NativeMethods.SW_SHOW);
                Pump(150);
                Assert(NativeMethods.IsWindowVisible(alpha.Handle), "alpha should be visible after external show");
                Assert(engine.HiddenCount == 1, "engine should prune externally shown windows, count " + engine.HiddenCount);
                Assert(engine.RestoreAll() == 1, "engine should restore the remaining hidden window");
                Pump(150);
                Assert(NativeMethods.IsWindowVisible(keep.Handle), "keep should be restored");
                Assert(!engine.HasHiddenWindows, "engine should be empty after restore");

                // Closing a window while it is hidden must not break restore.
                temp = MakeWindow(tempTitle, false, new Point(220, 220));
                Pump(150);
                hidden = engine.HideMatching(new TargetRule[] { new TargetRule("", tempTitle) });
                Assert(hidden == 1, "temp window should be hidden");
                Assert(!NativeMethods.IsWindowVisible(temp.Handle), "temp should be hidden");
                temp.Close();
                Pump(150);
                Assert(engine.HiddenCount == 0, "closing a hidden window should prune its record, count " + engine.HiddenCount);
                Assert(engine.RestoreAll() == 0, "restoring with only closed windows should return 0");
            }
            finally
            {
                Form[] forms = new Form[] { alpha, beta, keep, temp };
                foreach (Form form in forms)
                {
                    if (form == null || form.IsDisposed) continue;
                    try { form.Close(); form.Dispose(); }
                    catch (Exception) { }
                }
            }
        }
    }
}
