using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using SeaPower;
using UnityEngine;

namespace ModernSensorsMod
{
    /// <summary>
    /// 所有 ini 键都在这里读，按名字/文件缓存，避免热路径反复解析。
    ///
    /// 弹药：  [Guidance] SeekerLPI = True        （逐弹）
    /// 雷达：  [雷达节名] LPI = True               （systems/sensors.ini，可用 #!extend 只加这一行）
    /// 单位：  [MAWS] Range = 10                   （海里；0/缺省 = 不装）
    ///         [MAWS] AngularResolution = 5        （度；可选）
    /// </summary>
    internal static class IniKeys
    {
        private static readonly ConcurrentDictionary<string, bool> AmmoLpiCache =
            new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<string, bool> RadarLpiCache =
            new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConditionalWeakTable<ObjectBaseParameters, MawsSettings> MawsCache =
            new ConditionalWeakTable<ObjectBaseParameters, MawsSettings>();

        private static readonly ConditionalWeakTable<ObjectBaseParameters, DircmSettings> DircmCache =
            new ConditionalWeakTable<ObjectBaseParameters, DircmSettings>();

        /// <summary>该弹的主动雷达导引头是否 LPI（不被 ESM 截获）。</summary>
        internal static bool SeekerLpi(AmmunitionParameters ap)
        {
            if (ap == null) return false;
            string name = ap._ammunitionFileName;
            if (string.IsNullOrEmpty(name)) return false;

            bool value;
            if (AmmoLpiCache.TryGetValue(name, out value)) return value;

            try
            {
                var ini = Utils.openIniFile("/ammunition", "/" + name + ".ini", false);
                if (ini == null) return false; // 没读到就不缓存，等下次
                value = ini.readValue("Guidance", "SeekerLPI", false, false);
                AmmoLpiCache[name] = value;
                if (value) Diag.Log("弹药 LPI：" + name);
                return value;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>该雷达是否 LPI（只对 ESM 隐藏）。</summary>
        internal static bool RadarLpi(RadarParameters rp)
        {
            if (rp == null) return false;
            string name = rp._systemName;
            if (string.IsNullOrEmpty(name)) return false;

            bool value;
            if (RadarLpiCache.TryGetValue(name, out value)) return value;

            try
            {
                var ini = SystemLibraries.Sensors != null ? SystemLibraries.Sensors.Ini : null;
                if (ini == null) return false; // 还没准备好就不缓存
                value = ini.readValue(name, "LPI", false, false);
                RadarLpiCache[name] = value;
                if (value) Diag.Log("雷达 LPI：" + name);
                return value;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>该单位型号的 MAWS 设置（按 ObjectBaseParameters 缓存）。</summary>
        internal static MawsSettings Maws(ObjectBaseParameters obp)
        {
            if (obp == null) return MawsSettings.Disabled;
            return MawsCache.GetValue(obp, ReadMaws);
        }

        private static MawsSettings ReadMaws(ObjectBaseParameters obp)
        {
            try
            {
                var ini = ResolveUnitIni(obp);
                if (ini == null) return MawsSettings.Disabled;

                float range = ini.readValue("MAWS", "Range", 0f, false);
                float angular = ini.readValue("MAWS", "AngularResolution", 5f, false);
                if (range < 0f) range = 0f;
                if (angular < 1f) angular = 1f;
                if (angular > 90f) angular = 90f;

                var settings = new MawsSettings(range, angular);
                if (settings.Enabled)
                {
                    Diag.Log("MAWS 启用：" + obp._objectIniName
                             + " Range=" + range.ToString("0.##") + " NM"
                             + " Angular=" + angular.ToString("0.#") + "°");
                }
                return settings;
            }
            catch (Exception e)
            {
                Diag.Log("MAWS 读取异常：" + obp._objectIniName + " :: " + e.Message);
                return MawsSettings.Disabled;
            }
        }

        /// <summary>该单位型号的 DIRCM 设置（按 ObjectBaseParameters 缓存）。</summary>
        internal static DircmSettings Dircm(ObjectBaseParameters obp)
        {
            if (obp == null) return DircmSettings.Disabled;
            return DircmCache.GetValue(obp, ReadDircm);
        }

        private static DircmSettings ReadDircm(ObjectBaseParameters obp)
        {
            try
            {
                var ini = ResolveUnitIni(obp);
                if (ini == null) return DircmSettings.Disabled;

                bool enabled = ini.readValue("DIRCM", "Enabled", false, false);
                if (!enabled) return DircmSettings.Disabled;

                float range = ini.readValue("DIRCM", "Range", 5f, false);
                int channels = ini.readValue("DIRCM", "Channels", 1, false);
                int generation = ini.readValue("DIRCM", "Generation", 1, false);
                float chance = ini.readValue("DIRCM", "Chance", 0.5f, false);
                float cooldown = ini.readValue("DIRCM", "Cooldown", 3f, false);
                float retry = ini.readValue("DIRCM", "RetryInterval", 1f, false);
                string angle = ini.readValue("DIRCM", "Angle", "", false);

                if (float.IsNaN(range) || range < 0f) range = 0f;
                if (channels < 0) channels = 0;
                if (generation != 2) generation = 1;
                if (float.IsNaN(chance)) chance = 0f;
                chance = Mathf.Clamp01(chance);
                if (float.IsNaN(cooldown) || cooldown < 0f) cooldown = 0f;
                if (float.IsNaN(retry) || retry < 0f) retry = 0f;

                float hMin, hMax, vMin, vMax;
                ParseAngle(angle, out hMin, out hMax, out vMin, out vMax);

                var settings = new DircmSettings
                {
                    Enabled = true,
                    RangeKm = range,
                    Channels = channels,
                    Generation = generation,
                    Chance = chance,
                    Cooldown = cooldown,
                    RetryInterval = retry,
                    HMin = hMin,
                    HMax = hMax,
                    VMin = vMin,
                    VMax = vMax
                };

                Diag.Log("DIRCM 启用：" + obp._objectIniName
                         + " Range=" + range.ToString("0.##") + " km"
                         + " Channels=" + channels
                         + " Gen=" + generation
                         + " Chance=" + chance.ToString("0.##")
                         + " Cooldown=" + cooldown.ToString("0.##") + "s"
                         + " Retry=" + retry.ToString("0.##") + "s"
                         + " Angle=" + hMin.ToString("0.#") + "," + hMax.ToString("0.#")
                         + "|" + vMin.ToString("0.#") + "," + vMax.ToString("0.#"));

                return settings;
            }
            catch (Exception e)
            {
                Diag.Log("DIRCM 读取异常：" + obp._objectIniName + " :: " + e.Message);
                return DircmSettings.Disabled;
            }
        }

        /// <summary>
        /// 角度写法与原版雷达 ViewArcs 相同：水平min,水平max|垂直min,垂直max。
        /// 规则：
        ///   缺省/空              → 水平 -180,180；垂直 -45,45
        ///   只有水平段            → 垂直 -45,45
        ///   单个正数 n            → 该轴 -n/2, n/2（总角 n）
        ///   水平 min &gt; max       → 环绕 ±180（后半球）
        /// </summary>
        private static void ParseAngle(string raw, out float hMin, out float hMax, out float vMin, out float vMax)
        {
            hMin = -180f;
            hMax = 180f;
            vMin = -45f;
            vMax = 45f;

            if (string.IsNullOrWhiteSpace(raw)) return;

            string[] parts = raw.Split('|');
            if (parts.Length > 0) ParseAxis(parts[0], ref hMin, ref hMax);
            if (parts.Length > 1) ParseAxis(parts[1], ref vMin, ref vMax);

            if (hMin < -180f) hMin = -180f;
            if (hMax > 180f) hMax = 180f;
            if (vMin < -90f) vMin = -90f;
            if (vMax > 90f) vMax = 90f;
            if (vMin > vMax)
            {
                float t = vMin;
                vMin = vMax;
                vMax = t;
            }
        }

        private static void ParseAxis(string data, ref float min, ref float max)
        {
            if (string.IsNullOrWhiteSpace(data)) return;

            string[] parts = data.Split(',');
            if (parts.Length == 1)
            {
                float n;
                if (float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && n > 0f)
                {
                    min = -n * 0.5f;
                    max = n * 0.5f;
                }
                return;
            }

            float lo, hi;
            if (float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lo)
                && float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out hi))
            {
                min = lo;
                max = hi;
            }
        }

        /// <summary>
        /// 取单位 ini（带 #!extend/#!prepend/copy 修饰链），顺序参考 FlightDeckOps：
        ///   ① 游戏已加载的 obp.Simple._ini
        ///   ② Utils.openIniFile("/分类", "/名字.ini")
        ///   ③ 倒序扫搜索目录（mod 目录优先）
        /// </summary>
        internal static IniHandler ResolveUnitIni(ObjectBaseParameters obp)
        {
            try
            {
                if (obp.Simple != null && obp.Simple._ini != null)
                    return obp.Simple._ini;
            }
            catch { /* 忽略 */ }

            string name = obp._objectIniName;
            if (string.IsNullOrEmpty(name)) return null;
            string folder = obp._objectIniFolder;
            if (string.IsNullOrEmpty(folder)) folder = "aircraft";

            try
            {
                var ini = Utils.openIniFile("/" + folder, "/" + name + ".ini", false, true);
                if (ini != null && ini.Data != null) return ini;
            }
            catch { /* 忽略 */ }

            try
            {
                var fm = Singleton<FileManager>.Instance;
                if (fm != null && fm.Directories != null)
                {
                    for (int i = fm.Directories.Count - 1; i >= 0; i--)
                    {
                        var d = fm.Directories[i];
                        if (d == null || !d.IsChecked || d.DirectoryInfo == null) continue;
                        string p = Path.Combine(d.DirectoryInfo.FullName, folder, name + ".ini");
                        if (!File.Exists(p)) continue;
                        var ini = Utils.openIniFile(Path.GetDirectoryName(p), Path.GetFileName(p), false, false);
                        if (ini != null && ini.Data != null) return ini;
                    }
                }
            }
            catch { /* 忽略 */ }

            return null;
        }
    }

    internal sealed class MawsSettings
    {
        internal static readonly MawsSettings Disabled = new MawsSettings(0f, 5f);

        internal readonly float RangeNm;
        internal readonly float AngularResolutionDeg;

        internal MawsSettings(float rangeNm, float angularResolutionDeg)
        {
            RangeNm = rangeNm;
            AngularResolutionDeg = angularResolutionDeg;
        }

        internal bool Enabled { get { return RangeNm > 0.0001f; } }
    }

    internal sealed class DircmSettings
    {
        internal static readonly DircmSettings Disabled = new DircmSettings
        {
            Enabled = false,
            RangeKm = 0f,
            Channels = 0,
            Generation = 1,
            Chance = 0f,
            Cooldown = 3f,
            RetryInterval = 1f,
            HMin = -180f,
            HMax = 180f,
            VMin = -45f,
            VMax = 45f
        };

        internal bool Enabled;
        internal float RangeKm;
        internal int Channels;
        internal int Generation;
        internal float Chance;
        internal float Cooldown;
        internal float RetryInterval;
        internal float HMin;
        internal float HMax;
        internal float VMin;
        internal float VMax;
    }
}
