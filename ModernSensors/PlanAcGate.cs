using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PlanAcShared
{
    /// <summary>
    /// plan_ac 功能开关（PlanAcManagerMod 写入、各 plan_ac 插件读取；各工程各带一份同样的源码）。
    /// 记忆方式沿用 AC Pack (euro ac) 的 submods.ini：
    ///   Application.persistentDataPath/Mods/PlanAC/features.ini
    ///   [Features]
    ///   id=true / false
    /// 缺省（无文件 / 无该键）一律视为开；文件变更后 0.5s 内自动生效（不用重启）。
    /// </summary>
    public static class PlanAcGate
    {
        // ── 功能 id（必须与 PlanAcManagerMod 的列表一致）──
        public const string KinematicRange = "planac.kinematic-range";
        public const string KinematicRangeNoTargetDrag = "planac.kinematic-range.no-target-drag";
        public const string WobbleStageControl = "planac.wobble-stage-control";
        public const string BombPhysics = "planac.bomb-physics";
        public const string SecondThrust = "planac.second-thrust";
        public const string SubAmmunition = "planac.sub-ammunition";
        public const string ModernSensorsSeekerLpi = "planac.modern-sensors.seeker-lpi";
        public const string ModernSensorsRadarLpi = "planac.modern-sensors.radar-lpi";
        public const string ModernSensorsMaws = "planac.modern-sensors.maws";
        public const string ModernSensorsDircm = "planac.modern-sensors.dircm";
        public const string ModernSensorsChaff = "planac.modern-sensors.chaff-extras";
        public const string GroundModuleTarget = "planac.ground-module-target";

        private static readonly Dictionary<string, bool> Values =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Sync = new object();
        private static bool _loaded;
        private static bool _exists;
        private static DateTime _stamp = DateTime.MinValue;
        private static float _nextCheck;

        public static string FilePath()
        {
            try
            {
                string root = Application.persistentDataPath;
                if (!string.IsNullOrEmpty(root))
                    return Path.Combine(root, "Mods", "PlanAC", "features.ini");
            }
            catch { /* 忽略 */ }
            try
            {
                string dir = Path.GetDirectoryName(typeof(PlanAcGate).Assembly.Location);
                if (!string.IsNullOrEmpty(dir)) return Path.Combine(dir, "planac_features.ini");
            }
            catch { /* 忽略 */ }
            return "planac_features.ini";
        }

        /// <summary>功能是否启用（缺省 / 读失败 = 开）。</summary>
        public static bool IsEnabled(string id)
        {
            if (string.IsNullOrEmpty(id)) return true;
            try
            {
                lock (Sync)
                {
                    float now = Time.realtimeSinceStartup;
                    if (!_loaded || now >= _nextCheck)
                    {
                        _nextCheck = now + 0.5f;
                        RefreshLocked();
                    }
                    bool v;
                    if (Values.TryGetValue(id, out v)) return v;
                }
            }
            catch { /* 忽略 */ }
            return true;
        }

        private static void RefreshLocked()
        {
            string path = FilePath();
            bool exists = false;
            DateTime stamp = DateTime.MinValue;
            try
            {
                if (File.Exists(path))
                {
                    exists = true;
                    stamp = File.GetLastWriteTimeUtc(path);
                }
            }
            catch { /* 忽略 */ }
            if (_loaded && exists == _exists && stamp == _stamp) return;
            _loaded = true;
            _exists = exists;
            _stamp = stamp;
            Values.Clear();
            if (!exists) return;
            try
            {
                string[] lines = File.ReadAllLines(path);
                bool inSection = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string t = (lines[i] ?? "").Trim().TrimStart('\ufeff');
                    if (t.Length == 0 || t[0] == ';' || t[0] == '#') continue;
                    if (t[0] == '[')
                    {
                        inSection = t.Equals("[Features]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inSection) continue;
                    int eq = t.IndexOf('=');
                    if (eq < 1) continue;
                    string k = t.Substring(0, eq).Trim();
                    string v = t.Substring(eq + 1).Trim();
                    if (k.Length == 0) continue;
                    bool b;
                    if (bool.TryParse(v, out b)) Values[k] = b;
                }
            }
            catch { /* 忽略 */ }
        }
    }
}
