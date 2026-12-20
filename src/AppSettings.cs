using System;
using System.Collections.Generic;
using System.Xml.Serialization;

namespace WindowHider
{
    [XmlRoot("WindowHiderSettings")]
    public class AppSettings
    {
        public int HotkeyModifiers { get; set; }
        public int HotkeyKey { get; set; }
        public bool Paused { get; set; }
        public bool MuteHiddenApps { get; set; }
        public List<TargetRule> Rules { get; set; }

        public AppSettings()
        {
            HotkeySpec def = HotkeySpec.Default;
            HotkeyModifiers = (int)def.Modifiers;
            HotkeyKey = (int)def.Key;
            Paused = false;
            MuteHiddenApps = true;
            Rules = new List<TargetRule>();
        }

        [XmlIgnore]
        public HotkeySpec Hotkey
        {
            get { return new HotkeySpec(HotkeyModifiers, HotkeyKey); }
            set
            {
                HotkeySpec spec = value ?? HotkeySpec.Default;
                HotkeyModifiers = (int)spec.Modifiers;
                HotkeyKey = (int)spec.Key;
            }
        }

        public AppSettings Clone()
        {
            AppSettings copy = new AppSettings();
            copy.HotkeyModifiers = HotkeyModifiers;
            copy.HotkeyKey = HotkeyKey;
            copy.Paused = Paused;
            copy.MuteHiddenApps = MuteHiddenApps;
            copy.Rules = new List<TargetRule>();
            if (Rules != null)
            {
                foreach (TargetRule rule in Rules)
                    if (rule != null) copy.Rules.Add(rule.Clone());
            }
            return copy;
        }

        /// <summary>
        /// Normalizes rules, removes duplicates, and repairs invalid values.
        /// </summary>
        public void Sanitize()
        {
            HotkeySpec spec = new HotkeySpec(HotkeyModifiers, HotkeyKey);
            if (!spec.IsValid) spec = HotkeySpec.Default;
            HotkeyModifiers = (int)spec.Modifiers;
            HotkeyKey = (int)spec.Key;

            List<TargetRule> clean = new List<TargetRule>();
            if (Rules != null)
            {
                foreach (TargetRule raw in Rules)
                {
                    if (raw == null) continue;
                    TargetRule rule = new TargetRule(raw.ProcessName, raw.TitleContains);
                    if (rule.IsEmpty) continue;
                    bool duplicate = false;
                    foreach (TargetRule existing in clean)
                    {
                        if (existing.SameTarget(rule)) { duplicate = true; break; }
                    }
                    if (!duplicate) clean.Add(rule);
                }
            }
            Rules = clean;
        }
    }
}
