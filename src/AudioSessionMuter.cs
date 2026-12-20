using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WindowHider
{
    public enum AudioSessionState
    {
        Inactive = 0,
        Active = 1,
        Expired = 2
    }

    /// <summary>Read-only description of one Windows audio session (used by tests and diagnostics).</summary>
    public sealed class AudioSessionSnapshot
    {
        public string SessionKey { get; set; }
        public uint ProcessId { get; set; }
        public string ProcessName { get; set; }
        public bool IsSystemSounds { get; set; }
        public bool IsMuted { get; set; }
        public float Volume { get; set; }
        public AudioSessionState State { get; set; }
    }

    /// <summary>
    /// Mutes and unmutes applications through the Windows Volume Mixer's audio
    /// sessions (Core Audio: IAudioSessionManager2 / ISimpleAudioVolume).
    /// Windows audio sessions belong to a process, not a window, so "muting an
    /// app" always affects all of that application's audio.
    ///
    /// Only sessions whose mute flag this instance changed are ever unmuted;
    /// sessions the user had already muted are left alone.
    /// </summary>
    public class AudioSessionMuter
    {
        private const int DeviceStateActive = 0x00000001; // DEVICE_STATE_ACTIVE
        private const uint ClsCtxAll = 23;                // CLSCTX_ALL

        // Session instance keys (device id + "|" + instance id) that we muted.
        private readonly HashSet<string> mutedByUs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Normalized exe names for which we have muted at least one session during the current hide.
        private readonly HashSet<string> mutedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object gate = new object();

        /// <summary>Number of live sessions this instance is currently responsible for muting.</summary>
        public int TrackedCount
        {
            get { lock (gate) return mutedByUs.Count; }
        }

        /// <summary>
        /// Brings the audio sessions in line with the hidden windows: mutes every
        /// session belonging to one of <paramref name="processNamesToMute"/> (any
        /// active playback device) and unmutes sessions this instance muted earlier
        /// that are no longer targeted. Pass null or an empty list when nothing is hidden.
        /// </summary>
        public int Reconcile(IEnumerable<string> processNamesToMute)
        {
            lock (gate)
            {
                HashSet<string> targets = NormalizeTargets(processNamesToMute);
                mutedApps.IntersectWith(targets);
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<uint, string> processNames = new Dictionary<uint, string>();

                ForEachSession(delegate(string deviceId, IAudioSessionControl ctl)
                {
                    ReconcileSession(deviceId, ctl, targets, seen, processNames);
                });

                // Sessions we muted that no longer exist (app closed, device removed) need no unmute.
                mutedByUs.RemoveWhere(delegate(string key) { return !seen.Contains(key); });
                return mutedByUs.Count;
            }
        }

        private void ReconcileSession(string deviceId, IAudioSessionControl ctl, HashSet<string> targets,
                                      HashSet<string> seen, Dictionary<uint, string> processNames)
        {
            IAudioSessionControl2 ctl2 = ctl as IAudioSessionControl2;
            ISimpleAudioVolume volume = ctl as ISimpleAudioVolume;
            if (ctl2 == null || volume == null) return;

            int sysHr;
            try { sysHr = ctl2.IsSystemSoundsSession(); }
            catch (Exception) { return; }
            if (sysHr == 0) return;

            uint pid;
            try { ctl2.GetProcessId(out pid); }
            catch (Exception) { return; }
            if (pid == 0) return;

            AudioSessionState state;
            try
            {
                if (ctl2.GetState(out state) != 0 || state == AudioSessionState.Expired) return;
            }
            catch (Exception) { return; }

            string instanceId = null;
            try { ctl2.GetSessionInstanceIdentifier(out instanceId); }
            catch (Exception) { }
            string key = (deviceId ?? "") + "|" +
                         (!string.IsNullOrEmpty(instanceId) ? instanceId : "pid:" + pid);

            string exeName = ResolveProcessName(pid, processNames);
            string exeKey = NormalizeName(exeName);
            if (exeKey.Length == 0) return;

            bool shouldMute = targets.Contains(exeKey);
            bool tracked = mutedByUs.Contains(key);
            bool isMuted;
            try
            {
                if (volume.GetMute(out isMuted) != 0) return;

                if (shouldMute)
                {
                    if (tracked)
                    {
                        seen.Add(key);
                        if (!isMuted) SetMute(volume, true); // re-assert (e.g. after Windows reset a session)
                    }
                    else if (!isMuted)
                    {
                        if (SetMute(volume, true))
                        {
                            mutedByUs.Add(key);
                            mutedApps.Add(exeKey);
                            seen.Add(key);
                        }
                    }
                    else if (mutedApps.Contains(exeKey))
                    {
                        // A replacement session of an app we are already muting came up
                        // muted on its own (for example Windows restored the app's last
                        // mixer state). Treat it as ours so restoring unmutes it.
                        mutedByUs.Add(key);
                        seen.Add(key);
                    }
                    // Otherwise the session was already muted by the user: leave it alone.
                }
                else if (tracked)
                {
                    if (isMuted) SetMute(volume, false);
                    mutedByUs.Remove(key);
                }
            }
            catch (Exception)
            {
                // A session can expire between enumeration and use; skip it.
            }
        }

        private static bool SetMute(ISimpleAudioVolume volume, bool mute)
        {
            Guid context = Guid.Empty;
            return volume.SetMute(mute, ref context) == 0;
        }

        private static HashSet<string> NormalizeTargets(IEnumerable<string> processNames)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (processNames != null)
            {
                foreach (string name in processNames)
                {
                    string normalized = NormalizeName(name);
                    if (normalized.Length > 0) set.Add(normalized);
                }
            }
            return set;
        }

        private static string NormalizeName(string processName)
        {
            string s = TargetRule.NormalizeProcessName(processName);
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s.Trim().ToLowerInvariant();
        }

        private static string ResolveProcessName(uint pid, Dictionary<uint, string> cache)
        {
            string name;
            if (cache.TryGetValue(pid, out name)) return name;
            name = null;
            try
            {
                using (Process process = Process.GetProcessById((int)pid))
                {
                    name = process.ProcessName;
                    if (!string.IsNullOrEmpty(name) && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        name += ".exe";
                }
            }
            catch (Exception) { name = null; }
            cache[pid] = name;
            return name;
        }

        /// <summary>
        /// Test hook: directly flips the mute flag of every session belonging to one
        /// process, bypassing the ownership tracking (simulates the user or Windows
        /// changing the mixer state while windows are hidden).
        /// </summary>
        internal static int SetMuteForProcessForTests(string processName, bool mute)
        {
            int changed = 0;
            string target = NormalizeName(processName);
            Dictionary<uint, string> processNames = new Dictionary<uint, string>();
            ForEachSession(delegate(string deviceId, IAudioSessionControl ctl)
            {
                IAudioSessionControl2 ctl2 = ctl as IAudioSessionControl2;
                ISimpleAudioVolume volume = ctl as ISimpleAudioVolume;
                if (ctl2 == null || volume == null) return;
                if (ctl2.IsSystemSoundsSession() == 0) return;
                uint pid = 0;
                try { ctl2.GetProcessId(out pid); }
                catch (Exception) { return; }
                if (pid == 0) return;
                string exeKey = NormalizeName(ResolveProcessName(pid, processNames));
                if (!string.Equals(exeKey, target, StringComparison.OrdinalIgnoreCase)) return;
                if (SetMute(volume, mute)) changed++;
            });
            return changed;
        }

        /// <summary>Enumerates every session of every active playback device, including inactive ones.</summary>
        public static IList<AudioSessionSnapshot> GetSnapshot()
        {
            List<AudioSessionSnapshot> result = new List<AudioSessionSnapshot>();
            Dictionary<uint, string> processNames = new Dictionary<uint, string>();
            ForEachSession(delegate(string deviceId, IAudioSessionControl ctl)
            {
                AudioSessionSnapshot snap = new AudioSessionSnapshot();
                snap.State = AudioSessionState.Expired;
                IAudioSessionControl2 ctl2 = ctl as IAudioSessionControl2;
                ISimpleAudioVolume volume = ctl as ISimpleAudioVolume;
                if (ctl2 == null || volume == null) return;
                int sysHr;
                try { sysHr = ctl2.IsSystemSoundsSession(); }
                catch (Exception) { return; }
                snap.IsSystemSounds = sysHr == 0;
                AudioSessionState state = AudioSessionState.Expired;
                try { ctl2.GetState(out state); }
                catch (Exception) { return; }
                snap.State = state;
                if (!snap.IsSystemSounds)
                {
                    uint pid = 0;
                    try { ctl2.GetProcessId(out pid); }
                    catch (Exception) { }
                    snap.ProcessId = pid;
                    snap.ProcessName = ResolveProcessName(snap.ProcessId, processNames);
                }
                string instanceId = null;
                try { ctl2.GetSessionInstanceIdentifier(out instanceId); }
                catch (Exception) { }
                snap.SessionKey = (deviceId ?? "") + "|" +
                                  (!string.IsNullOrEmpty(instanceId) ? instanceId : "sys");
                try
                {
                    bool mutedFlag = false;
                    float level = 0f;
                    volume.GetMute(out mutedFlag);
                    snap.IsMuted = mutedFlag;
                    volume.GetMasterVolume(out level);
                    snap.Volume = level;
                }
                catch (Exception) { return; }
                result.Add(snap);
            });
            return result;
        }

        private static void ForEachSession(Action<string, IAudioSessionControl> action)
        {
            object enumeratorObject = null;
            IMMDeviceCollection collection = null;
            try
            {
                enumeratorObject = new MMDeviceEnumeratorComObject();
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)enumeratorObject;
                if (enumerator.EnumAudioEndpoints(EDataFlow.eRender, DeviceStateActive, out collection) != 0 ||
                    collection == null)
                    return;

                uint deviceCount;
                if (collection.GetCount(out deviceCount) != 0) return;
                for (uint d = 0; d < deviceCount; d++)
                {
                    IMMDevice device = null;
                    try
                    {
                        if (collection.Item(d, out device) != 0 || device == null) continue;
                        string deviceId = "";
                        try { device.GetId(out deviceId); }
                        catch (Exception) { }

                        object managerObject = null;
                        try
                        {
                            Guid iid = typeof(IAudioSessionManager2).GUID;
                            if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out managerObject) != 0 ||
                                managerObject == null)
                                continue;
                            IAudioSessionManager2 manager = (IAudioSessionManager2)managerObject;
                            IAudioSessionEnumerator sessions = null;
                            try
                            {
                                if (manager.GetSessionEnumerator(out sessions) != 0 || sessions == null) continue;
                                int sessionCount;
                                if (sessions.GetCount(out sessionCount) != 0) continue;
                                for (int i = 0; i < sessionCount; i++)
                                {
                                    IAudioSessionControl ctl = null;
                                    try
                                    {
                                        if (sessions.GetSession(i, out ctl) != 0 || ctl == null) continue;
                                        action(deviceId ?? "", ctl);
                                    }
                                    catch (Exception)
                                    {
                                        // Skip a single broken session; keep muting the rest.
                                    }
                                    finally
                                    {
                                        ReleaseComObject(ctl);
                                    }
                                }
                            }
                            finally
                            {
                                ReleaseComObject(sessions);
                            }
                        }
                        finally
                        {
                            ReleaseComObject(managerObject);
                        }
                    }
                    catch (Exception)
                    {
                        // A device can be unplugged mid-enumeration.
                    }
                    finally
                    {
                        ReleaseComObject(device);
                    }
                }
            }
            catch (Exception)
            {
                // Audio service unavailable or no render devices: nothing to do.
            }
            finally
            {
                ReleaseComObject(collection);
                ReleaseComObject(enumeratorObject);
            }
        }

        private static void ReleaseComObject(object value)
        {
            if (value == null) return;
            try
            {
                if (Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value);
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------------
        // Core Audio COM interop (Windows Vista and later, built into Windows)
        // ------------------------------------------------------------------

        private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint deviceCount);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object instance);
            [PreserveSig] int OpenPropertyStore(uint access, out IntPtr properties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out uint state);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        private interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, uint streamFlags, out IAudioSessionControl control);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, uint streamFlags, out ISimpleAudioVolume volume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
            [PreserveSig] int RegisterSessionNotification(IntPtr notification);
            [PreserveSig] int UnregisterSessionNotification(IntPtr notification);
            [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionId, IntPtr notification);
            [PreserveSig] int UnregisterDuckNotification(IntPtr notification);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int sessionCount);
            [PreserveSig] int GetSession(int index, out IAudioSessionControl control);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        private interface IAudioSessionControl
        {
            [PreserveSig] int GetState(out AudioSessionState state);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid eventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid eventContext);
            [PreserveSig] int GetGroupingParam(out Guid groupingId);
            [PreserveSig] int SetGroupingParam(ref Guid groupingId, ref Guid eventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr notification);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr notification);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d")]
        private interface IAudioSessionControl2
        {
            // IAudioSessionControl
            [PreserveSig] int GetState(out AudioSessionState state);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid eventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid eventContext);
            [PreserveSig] int GetGroupingParam(out Guid groupingId);
            [PreserveSig] int SetGroupingParam(ref Guid groupingId, ref Guid eventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr notification);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr notification);
            // IAudioSessionControl2
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string sessionId);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string instanceId);
            [PreserveSig] int GetProcessId(out uint processId);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
        private interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float level, ref Guid eventContext);
            [PreserveSig] int GetMasterVolume(out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
    }
}
