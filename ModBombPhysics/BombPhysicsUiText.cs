using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using SeaPower;

namespace ModBombPhysicsMod
{
    /// <summary>UI 文案：按游戏语言读 language_xx/bombphysics_ui.ini，缺省用代码中英文兜底。</summary>
    internal static class BpUiText
    {
        private static bool _loaded;
        private static bool _cn = true;
        private static readonly Dictionary<string, string> Exact =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void Load() { _loaded = false; Ensure(); }

        private static void Ensure()
        {
            if (_loaded) return;
            _loaded = true;
            Exact.Clear();
            try
            {
                string want = "";
                try
                {
                    var lh = Singleton<LanguageResourceHandler>.Instance;
                    want = lh != null ? (lh.Language ?? "") : "";
                }
                catch { /* 忽略 */ }
                string lang = Normalize(want);
                _cn = lang == "cn";
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (!string.IsNullOrEmpty(dir))
                {
                    ReadSingle(Path.Combine(Path.Combine(dir, "language_" + lang), "bombphysics_ui.ini"));
                    if (Exact.Count == 0 && !string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
                        ReadSingle(Path.Combine(Path.Combine(dir, "language_en"), "bombphysics_ui.ini"));
                }
            }
            catch (Exception e) { BpLog.Warn("UI 文案表加载异常: " + e.Message); }
        }

        private static string Normalize(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s.Length == 0) return "en";
            if (s.StartsWith("zh") || s.StartsWith("chinese") || s == "cn") return "cn";
            return s.StartsWith("en") || s.StartsWith("english") ? "en" : s.Substring(0, Math.Min(2, s.Length));
        }

        private static void ReadSingle(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                foreach (var line in File.ReadAllLines(path))
                {
                    string t = (line ?? "").Trim();
                    if (t.Length == 0 || t[0] == ';' || t[0] == '#' || t[0] == '[') continue;
                    int eq = t.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = t.Substring(0, eq).Trim();
                    string v = t.Substring(eq + 1).Trim();
                    if (k.Length > 0) Exact[k] = v;
                }
            }
            catch { /* 忽略 */ }
        }

        public static string T(string key, string cn, string en)
        {
            Ensure();
            string v;
            if (Exact.TryGetValue(key, out v) && !string.IsNullOrEmpty(v)) return v;
            return _cn ? cn : en;
        }
    }
}
