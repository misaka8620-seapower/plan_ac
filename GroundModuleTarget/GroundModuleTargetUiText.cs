using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using SeaPower;

namespace GroundModuleTargetMod
{
    /// <summary>
    /// UI 文案：按游戏语言读取 mod 目录下 language_cn / language_en 的
    /// groundmoduletarget_ui.ini（单列 键=文案）；读不到时退回代码里的默认。
    /// </summary>
    internal static class GmtUiText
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
                    string langDir = Path.Combine(dir, "language_" + lang);
                    string enDir = Path.Combine(dir, "language_en");
                    ReadSingle(Path.Combine(langDir, "groundmoduletarget_ui.ini"));
                    if (Exact.Count == 0 && !string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
                    {
                        ReadSingle(Path.Combine(enDir, "groundmoduletarget_ui.ini"));
                    }
                    // 原版地面单位模块名的预设翻译表（遍历原版 ini 生成）
                    int before = Exact.Count;
                    ReadSingle(Path.Combine(langDir, "groundmoduletarget_modules.ini"));
                    if (Exact.Count == before && !string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
                    {
                        ReadSingle(Path.Combine(enDir, "groundmoduletarget_modules.ini"));
                    }
                }
            }
            catch (Exception e)
            {
                GmtLog.Warn("UI 文案表加载异常: " + e.Message);
            }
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

        /// <summary>按键取文案；key 缺省走代码里的中英兜底。</summary>
        public static string T(string key, string cn, string en)
        {
            Ensure();
            string v;
            if (Exact.TryGetValue(key, out v) && !string.IsNullOrEmpty(v)) return v;
            return _cn ? cn : en;
        }

        /// <summary>归一化模块原始标签（小写、下划线转空格、压缩空格）。</summary>
        public static string NormalizeModuleKey(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim().ToLowerInvariant().Replace('_', ' ');
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Trim();
        }

        /// <summary>
        /// 模块名翻译：查预设表 Module.&lt;归一化原始标签&gt;（language_xx/groundmoduletarget_modules.ini）；
        /// 表里没有就原样返回（英文原始标签）。
        /// </summary>
        public static string Module(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            Ensure();
            string key = "Module." + NormalizeModuleKey(raw);
            string v;
            if (Exact.TryGetValue(key, out v) && !string.IsNullOrEmpty(v)) return v;
            return raw.Trim();
        }
    }
}
