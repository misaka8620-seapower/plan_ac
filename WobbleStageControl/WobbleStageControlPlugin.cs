using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using AnchorChain;
using HarmonyLib;
using PlanAcShared;
using SeaPower;
using UnityEngine;

namespace WobbleStageControl
{
    /// <summary>
    /// 按飞行阶段启用/禁用导弹摆动（Wobbling / VerticalWobbling）的 AnchorChain 补丁，放在 plan_ac 目录。
    ///
    /// 背景：现行原版把摆动逻辑全部塞进 WeaponBase.ComputeWobble()，由 setCourseTowardsPosition()
    /// 在几乎所有飞行阶段调用，没有任何 ini 键值可以限制阶段（Guidance 段只有
    /// WobblingStrength / WobblingSpeed / VerticalWobblingStrength / VerticalWobblingSpeed 四个值）。
    ///
    /// 本补丁在 ComputeWobble 的 Postfix 里按当前 _flightStage 把输出的水平/垂直摆幅清零，
    /// 同时可选择是否连"视觉摆动"（VisualWobbleYawDeg / VisualWobblePitchDeg）一起清掉，
    /// 不触碰弹道转向，也不修改任何 ini。
    ///
    /// 配置：DLL 同目录的 WobbleStageControl.cfg（首次运行自动生成）。
    /// </summary>
    [ACPlugin("io.github.yourname.wobble-stage-control", "Wobble Stage Control", "1.0.0")]
    public sealed class WobbleStageControlMod : IAnchorChainMod
    {
        private const string HarmonyId = "io.github.yourname.wobble-stage-control";
        private static bool _initialized;

        public void TriggerEntryPoint()
        {
            if (_initialized) return;
            _initialized = true;

            // 本机 BepInEx 的 Unity 日志写入器启动失败（LogOutput.log 首行报错），
            // Unity Debug.Log 不会进日志，因此额外写一份 DLL 同目录的诊断文件。
            Diag.Init();

            try
            {
                Diag.Log("TriggerEntryPoint 开始");
                Settings.Load();
                Diag.Log(Settings.Describe());
                if (Settings.IsEmpty)
                    Diag.Log("提示：配置里所有阶段列表为空 → 按设计完全保持原版（全程摆动），补丁不会改动任何值。");

                MethodInfo target = AccessTools.Method(typeof(WeaponBase), "ComputeWobble");
                if (target == null)
                {
                    Diag.Log("错误：未找到 WeaponBase.ComputeWobble，补丁未安装！");
                    Debug.LogError("[WobbleStageControl] 未找到 WeaponBase.ComputeWobble（当前游戏版本可能已改动），补丁未安装。");
                    return;
                }
                Diag.Log("找到目标方法：" + target.DeclaringType.FullName + "." + target.Name
                         + "，参数 = " + string.Join(", ", Array.ConvertAll(target.GetParameters(), p => p.ParameterType.Name + " " + p.Name)));

                try
                {
                    Harmony harmony = new Harmony(HarmonyId);
                    harmony.Patch(target, postfix: new HarmonyMethod(typeof(WobblePatch), nameof(WobblePatch.Postfix)));
                    Diag.Log("Harmony 补丁已应用（Postfix 参数按名匹配 out yawDeg/pitchDeg/pitchRateDeg）");
                }
                catch (Exception pe)
                {
                    Diag.Log("错误：Harmony 补丁应用失败：" + pe);
                    throw;
                }

                Diag.Log("可用阶段名 = " + string.Join(", ", Enum.GetNames(typeof(WeaponBase.FlightStage))));
                Debug.Log("[WobbleStageControl] 已挂载 " + target.DeclaringType.FullName + "." + target.Name);
                Debug.Log(Settings.Describe());
                Debug.Log("[WobbleStageControl] 可用阶段名 = " + string.Join(", ", Enum.GetNames(typeof(WeaponBase.FlightStage))));
            }
            catch (Exception e)
            {
                Diag.Log("错误：初始化异常，补丁未安装：" + e);
                Debug.LogError("[WobbleStageControl] 初始化异常，补丁未安装: " + e);
            }
        }
    }

    /// <summary>
    /// 诊断日志：写到 DLL 同目录的 WobbleStageControl.log。
    /// 本机 Unity 日志写入器不可用，Debug.Log 看不到，所以单独落盘，每次启动覆盖。
    /// </summary>
    internal static class Diag
    {
        private static readonly object Lock = new object();
        private static string _path;
        private static bool _ready;

        public static void Init()
        {
            try
            {
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                _path = Path.Combine(dir, "WobbleStageControl.log");
                File.WriteAllText(_path, "", new UTF8Encoding(false));
                _ready = true;
                Log("==== WobbleStageControl 诊断日志 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
            }
            catch
            {
                _ready = false;
            }
        }

        public static void Log(string message)
        {
            if (!_ready) return;
            try
            {
                lock (Lock)
                {
                    File.AppendAllText(_path,
                        DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n",
                        new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// 配置读取与阶段判定。
    /// 规则优先级：Only（白名单）→ Disable（总黑名单）→ DisableHorizontal / DisableVertical（分轴黑名单）。
    /// 所有列表为空 = 完全保持原版行为（全程摆动）。
    /// </summary>
    internal static class Settings
    {
        public static bool Enabled = true;
        public static bool DisableVisual = true;

        private static HashSet<WeaponBase.FlightStage> _only = new HashSet<WeaponBase.FlightStage>();
        private static HashSet<WeaponBase.FlightStage> _disable = new HashSet<WeaponBase.FlightStage>();
        private static HashSet<WeaponBase.FlightStage> _disableH = new HashSet<WeaponBase.FlightStage>();
        private static HashSet<WeaponBase.FlightStage> _disableV = new HashSet<WeaponBase.FlightStage>();

        private static string CfgPath
        {
            get
            {
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                return Path.Combine(dir, "WobbleStageControl.cfg");
            }
        }

        public static void Load()
        {
            try
            {
                string path = CfgPath;
                if (!File.Exists(path))
                {
                    WriteTemplate(path);
                    Debug.Log("[WobbleStageControl] 未找到配置，已生成默认配置: " + path);
                    return;
                }

                Dictionary<string, string> kv = ReadKeyValues(path);

                Enabled = GetBool(kv, "Enabled", true);
                DisableVisual = GetBool(kv, "DisableVisual", true);
                _only = Parse(Get(kv, "Only", ""), "Only");
                _disable = Parse(Get(kv, "Disable", ""), "Disable");
                _disableH = Parse(Get(kv, "DisableHorizontal", ""), "DisableHorizontal");
                _disableV = Parse(Get(kv, "DisableVertical", ""), "DisableVertical");
            }
            catch (Exception e)
            {
                Debug.LogError("[WobbleStageControl] 配置读取异常，使用默认值: " + e);
            }
        }

        private static void WriteTemplate(string path)
        {
            const string template =
                "# WobbleStageControl 配置（导弹摆动阶段控制）\r\n" +
                "# 修改后重启游戏生效。\r\n" +
                "# 阶段名见 BepInEx/LogOutput.log 里 \"[WobbleStageControl] 可用阶段名\" 一行。\r\n" +
                "# 所有阶段列表为空 = 保持原版（全程摆动）。\r\n" +
                "\r\n" +
                "[General]\r\n" +
                "# 总开关\r\n" +
                "Enabled=true\r\n" +
                "# 禁用某阶段摆动时，是否连模型视觉晃动一起停掉（true=物理和视觉都停；false=只停物理）\r\n" +
                "DisableVisual=true\r\n" +
                "\r\n" +
                "[Stages]\r\n" +
                "# 白名单：非空时只保留这些阶段，其余全部禁用（例：Only=TerminalApproach）\r\n" +
                "Only=\r\n" +
                "# 黑名单：这些阶段水平+垂直都禁用\r\n" +
                "Disable=\r\n" +
                "# 只禁用水平摆动\r\n" +
                "DisableHorizontal=\r\n" +
                "# 只禁用垂直摆动\r\n" +
                "DisableVertical=\r\n";

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, template, new UTF8Encoding(false));
        }

        private static Dictionary<string, string> ReadKeyValues(string path)
        {
            var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//") || line.StartsWith(";")) continue;
                if (line.StartsWith("[")) continue;   // 段名忽略，键名全局唯一

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;

                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                if (key.Length > 0) kv[key] = value;
            }
            return kv;
        }

        private static string Get(Dictionary<string, string> kv, string key, string fallback)
        {
            return kv.TryGetValue(key, out string v) ? v : fallback;
        }

        private static bool GetBool(Dictionary<string, string> kv, string key, bool fallback)
        {
            string raw = Get(kv, key, null);
            if (raw == null) return fallback;
            if (bool.TryParse(raw, out bool b)) return b;
            if (raw == "1" || raw.Equals("yes", StringComparison.OrdinalIgnoreCase) || raw.Equals("on", StringComparison.OrdinalIgnoreCase)) return true;
            if (raw == "0" || raw.Equals("no", StringComparison.OrdinalIgnoreCase) || raw.Equals("off", StringComparison.OrdinalIgnoreCase)) return false;
            return fallback;
        }

        private static HashSet<WeaponBase.FlightStage> Parse(string raw, string key)
        {
            var set = new HashSet<WeaponBase.FlightStage>();
            if (string.IsNullOrWhiteSpace(raw)) return set;

            foreach (string token in raw.Split(new[] { ',', ';', '|', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Enum.TryParse(token.Trim(), true, out WeaponBase.FlightStage stage))
                {
                    set.Add(stage);
                }
                else
                {
                    Debug.LogWarning("[WobbleStageControl] 配置 " + key + " 中的阶段名 \"" + token + "\" 无法识别，已忽略。");
                }
            }
            return set;
        }

        /// <summary>四个阶段列表全空 → 设计上等于完全不干预。</summary>
        public static bool IsEmpty
        {
            get { return _only.Count == 0 && _disable.Count == 0 && _disableH.Count == 0 && _disableV.Count == 0; }
        }

        /// <summary>Only 为空 = 所有阶段都允许；否则只允许名单内阶段。</summary>
        public static bool StageAllowed(WeaponBase.FlightStage stage)
        {
            return _only.Count == 0 || _only.Contains(stage);
        }

        public static bool HorizontalDisabled(WeaponBase.FlightStage stage)
        {
            return !StageAllowed(stage) || _disable.Contains(stage) || _disableH.Contains(stage);
        }

        public static bool VerticalDisabled(WeaponBase.FlightStage stage)
        {
            return !StageAllowed(stage) || _disable.Contains(stage) || _disableV.Contains(stage);
        }

        public static string Describe()
        {
            var sb = new StringBuilder();
            sb.Append("[WobbleStageControl] Enabled=").Append(Enabled)
              .Append(" DisableVisual=").Append(DisableVisual)
              .Append(" Only=[").Append(Join(_only)).Append(']')
              .Append(" Disable=[").Append(Join(_disable)).Append(']')
              .Append(" DisableHorizontal=[").Append(Join(_disableH)).Append(']')
              .Append(" DisableVertical=[").Append(Join(_disableV)).Append(']');
            return sb.ToString();
        }

        private static string Join(HashSet<WeaponBase.FlightStage> set)
        {
            return set.Count == 0 ? "" : string.Join(",", set);
        }
    }

    /// <summary>
    /// ComputeWobble 的 Postfix：按 _flightStage 把 out 摆幅清零。
    /// 物理量（yawDeg / pitchDeg / pitchRateDeg）直接阻止弹道摆动；
    /// 视觉量（VisualWobble*）通过反射清掉，阻止模型晃动。
    /// </summary>
    internal static class WobblePatch
    {
        private static bool _refsTried;
        private static FieldInfo _fVisualYaw;
        private static FieldInfo _fVisualPitch;
        private static FieldInfo _fVisualSet;

        // 诊断用：确认 Postfix 真的被原版调用，以及与配置无关地记录阶段流转。
        private static int _calls;
        private static int _stageLogs;
        private static WeaponBase.FlightStage _lastStage = (WeaponBase.FlightStage)(-1);

        internal static void Postfix(WeaponBase __instance, ref float yawDeg, ref float pitchDeg, ref float pitchRateDeg)
        {
            _calls++;
            if (_calls == 1)
            {
                Diag.Log("Postfix 首次被调用：ComputeWobble 已成功拦截，补丁确实生效。");
            }

            if (__instance == null || !Settings.Enabled) return;
            // PLAN AC 功能管理器总开关（实时读取）
            if (!PlanAcGate.IsEnabled(PlanAcGate.WobbleStageControl)) return;

            WeaponBase.FlightStage stage = __instance._flightStage;
            bool hOff = Settings.HorizontalDisabled(stage);
            bool vOff = Settings.VerticalDisabled(stage);

            if (stage != _lastStage && _stageLogs < 100)
            {
                _lastStage = stage;
                _stageLogs++;
                Diag.Log("阶段 -> " + stage + "（水平禁用=" + hOff + "，垂直禁用=" + vOff + "）");
            }

            if (!hOff && !vOff) return;

            EnsureRefs();

            if (hOff)
            {
                yawDeg = 0f;
                if (Settings.DisableVisual && _fVisualYaw != null) _fVisualYaw.SetValue(__instance, 0f);
            }

            if (vOff)
            {
                pitchDeg = 0f;
                pitchRateDeg = 0f;
                if (Settings.DisableVisual && _fVisualPitch != null) _fVisualPitch.SetValue(__instance, 0f);
            }

            // 两轴都禁用时让 Missile.UpdateNoseUpAngle 走平滑回正（20°/s），避免视觉瞬间跳变。
            if (hOff && vOff && Settings.DisableVisual && _fVisualSet != null)
            {
                _fVisualSet.SetValue(__instance, false);
            }
        }

        private static void EnsureRefs()
        {
            if (_refsTried) return;
            _refsTried = true;

            Type t = typeof(WeaponBase);
            _fVisualYaw = AccessTools.Field(t, "VisualWobbleYawDeg");
            _fVisualPitch = AccessTools.Field(t, "VisualWobblePitchDeg");
            _fVisualSet = AccessTools.Field(t, "VisualWobbleSet");

            if (_fVisualYaw == null || _fVisualPitch == null || _fVisualSet == null)
            {
                Debug.LogWarning("[WobbleStageControl] 视觉摆动字段未找到（游戏版本可能已改动），补丁将只控制物理摆动。");
            }
        }
    }
}
