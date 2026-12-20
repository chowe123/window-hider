using System;
using System.Xml;
using System.Xml.Serialization;

namespace WindowHider
{
    /// <summary>
    /// A rule describing which windows to hide. A rule can match by process name,
    /// by a title fragment, or by requiring both.
    /// </summary>
    [XmlType("Rule")]
    public class TargetRule
    {
        public string ProcessName { get; set; }
        public string TitleContains { get; set; }

        public TargetRule()
        {
            ProcessName = "";
            TitleContains = "";
        }

        public TargetRule(string processName, string titleContains)
        {
            ProcessName = NormalizeProcessName(processName);
            TitleContains = NormalizeTitle(titleContains);
        }

        [XmlIgnore]
        public bool HasProcess { get { return ProcessName.Length > 0; } }

        [XmlIgnore]
        public bool HasTitle { get { return TitleContains.Length > 0; } }

        [XmlIgnore]
        public bool IsEmpty { get { return !HasProcess && !HasTitle; } }

        [XmlIgnore]
        public string KindLabel
        {
            get
            {
                if (HasProcess && HasTitle) return "App + title";
                if (HasProcess) return "Application";
                return "Title contains";
            }
        }

        [XmlIgnore]
        public string ValueLabel
        {
            get
            {
                if (HasProcess && HasTitle)
                    return ProcessName + "  \u2022  title contains \"" + TitleContains + "\"";
                if (HasProcess) return ProcessName;
                return "\"" + TitleContains + "\"";
            }
        }

        public bool Matches(WindowInfo window)
        {
            if (window == null || IsEmpty) return false;
            if (HasProcess && !ProcessNamesEqual(ProcessName, window.ProcessName)) return false;
            if (HasTitle && window.Title.IndexOf(TitleContains, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        public TargetRule Clone()
        {
            return new TargetRule(ProcessName, TitleContains);
        }

        public bool SameTarget(TargetRule other)
        {
            if (other == null) return false;
            return ProcessNamesEqual(ProcessName, other.ProcessName) &&
                   string.Equals(TitleContains, other.TitleContains, StringComparison.OrdinalIgnoreCase);
        }

        public static bool ProcessNamesEqual(string a, string b)
        {
            return string.Equals(StripExe(a), StripExe(b), StringComparison.OrdinalIgnoreCase);
        }

        private static string StripExe(string value)
        {
            string s = (value ?? "").Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return s.Substring(0, s.Length - 4).Trim();
            return s;
        }

        public static string NormalizeProcessName(string raw)
        {
            if (raw == null) return "";
            string s = raw.Trim();
            while (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
                s = s.Substring(1, s.Length - 2).Trim();
            if (s.Length == 0) return "";
            int slash = Math.Max(s.LastIndexOf('\\'), s.LastIndexOf('/'));
            if (slash >= 0 && slash < s.Length - 1) s = s.Substring(slash + 1);
            return s.Trim();
        }

        public static string NormalizeTitle(string raw)
        {
            return raw == null ? "" : raw.Trim();
        }
    }
}
