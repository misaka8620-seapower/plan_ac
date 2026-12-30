using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using AnchorChain;
using HarmonyLib;
using PlanAcShared;
using SeaPower;
using UnityEngine;

namespace KinematicRangeUncap
{
    /// <summary>
    /// 动力学弹药射程放行（AnchorChain 框架 mod，放在 plan_ac 目录）。
    ///
    /// 原版对 ApplyKinematics=True 的弹药，用 AmmunitionParameters.MaxRangeRough()
    /// （KinematicsCache 运动学结算）作为"最远可发射距离"：
    ///   - WeaponSystemLauncher.OnUpdate → 超出时 ReadyUpWhileWaiting()，界面显示"目标过远"；
    ///   - WeaponSystemHardpoint.CheckMaxRange → MissileCanNotReachTarget / TargetTooFar；
    ///   - AI 选弹 / 选目标、单位接战范围显示也用它。
    ///
    /// 本 mod 在弹药 ini 里读 [KinematicRangeOverride]，命中时直接替换该返回值：
    ///   Enabled=True         是否启用
    ///   MaxRange=0           0=用本弹 MaxLaunchRange；-1=无限；>0=指定海里
    ///   PlayerOnly=True      True=只放行玩家发射，AI 行为不变；False=AI 也放行
    ///   Debug=False          读取时输出一条日志
    ///
    /// 另外修正原版无目标时的诱导阻力（按弹药开关，默认关闭）：
    ///   原版 Missile.PerformMoveForward 在 CurrentTarget 为空时，把"查大气密度的高度"
    ///   设成导弹自身高度；弹道弹中段高空密度=0（被钳 0.001），诱导阻力可放大数百倍。
    ///   弹药 ini 的 [KinematicRangeOverride] 里写 NoTargetDragSeaLevel=True 时，
    ///   本 mod 在飞行更新内把该高度改为 0（海平面）；未写的弹药保持原版。
    /// </summary>
    [ACPlugin("io.github.yourname.kinematic-range-uncap", "Kinematic Range Uncap", "1.1.0", null, null)]
    public class KinematicRangeUncapMod : IAnchorChainMod
    {
        public void TriggerEntryPoint()
        {
            try
            {
                Patches.Apply();
                Debug.Log("[KinematicRangeUncap] loaded");
            }
            catch (Exception e)
            {
                Debug.LogError("[KinematicRangeUncap] init failed: " + e);
            }
        }
    }

    internal static class Patches
    {
        private const string HarmonyId = "io.github.yourname.kinematic-range-uncap";

        internal static void Apply()
        {
            var harmony = new Harmony(HarmonyId);

            var maxRange = AccessTools.Method(
                typeof(AmmunitionParameters),
                "MaxRangeRough",
                new Type[] { typeof(ObjectBase), typeof(Vector3), typeof(Vector3), typeof(bool) });
            if (maxRange != null)
            {
                harmony.Patch(
                    maxRange,
                    new HarmonyMethod(typeof(Patches), nameof(MaxRangeRoughPrefix)),
                    null, null, null, null);
            }
            else
            {
                Debug.LogError("[KinematicRangeUncap] 未找到 AmmunitionParameters.MaxRangeRough(ObjectBase,Vector3,Vector3,bool)");
            }

            // 红圈（地图上"最大射程"椭圆 + 标签）由 AttackingState.MaxRangeInLat 驱动，
            // 它用 GetMaxEngagementRanges(usePreciseKinematics=true) 再和传感器/地形取 min，
            // 所以只改 MaxRangeRough 圈不会变。这里直接强制 setter 的写入值。
            Type attackingState = AccessTools.TypeByName("SeapowerUI.ViewModels.AttackingState");
            if (attackingState != null)
            {
                var maxRangeInLat = AccessTools.Method(attackingState, "set_MaxRangeInLat");
                if (maxRangeInLat != null)
                {
                    harmony.Patch(
                        maxRangeInLat,
                        new HarmonyMethod(typeof(Patches), nameof(MaxRangeInLatPrefix)),
                        null, null, null, null);
                }
                else
                {
                    Debug.LogWarning("[KinematicRangeUncap] 未找到 AttackingState.set_MaxRangeInLat，红圈保持原版");
                }
            }

            // 抛体（KappaLoft）航点的"末高度"默认是 OnLineToTarget = 目标高度（海面目标≈0 ft），
            // 这里允许用 [LoftTrajectory] EndAltitude 覆盖 loft 航点的 EndHeight。
            var waypointConfigs = AccessTools.Method(typeof(Missile), "CreateWaypointConfigs");
            if (waypointConfigs != null)
            {
                harmony.Patch(
                    waypointConfigs,
                    null,
                    new HarmonyMethod(typeof(Patches), nameof(CreateWaypointConfigsPostfix)),
                    null, null, null);
            }

            var invalidate = AccessTools.Method(typeof(IniHandler), "invalidateCache", Type.EmptyTypes);
            if (invalidate != null)
            {
                harmony.Patch(
                    invalidate,
                    null,
                    new HarmonyMethod(typeof(Patches), nameof(InvalidateCachePostfix)),
                    null, null, null);
            }

            // 飞行更新期间记录"当前导弹"，供 CalculateDrag 判断是否有目标。
            var moveForward = AccessTools.Method(typeof(Missile), "PerformMoveForward", new Type[] { typeof(Vector3) });
            if (moveForward != null)
            {
                harmony.Patch(
                    moveForward,
                    new HarmonyMethod(typeof(Patches), nameof(PerformMoveForwardPrefix)),
                    new HarmonyMethod(typeof(Patches), nameof(PerformMoveForwardPostfix)),
                    null, null, null);
            }
            else
            {
                Debug.LogError("[KinematicRangeUncap] 未找到 Missile.PerformMoveForward(Vector3)，无目标阻力修正未启用");
            }

            var calculateDrag = AccessTools.Method(
                typeof(MissileSimulator),
                "CalculateDrag",
                new Type[]
                {
                    typeof(float), typeof(float), typeof(float), typeof(float), typeof(float),
                    typeof(bool), typeof(float), typeof(float), typeof(float), typeof(float)
                });
            if (calculateDrag != null)
            {
                harmony.Patch(
                    calculateDrag,
                    new HarmonyMethod(typeof(Patches), nameof(CalculateDragPrefix)),
                    null, null, null, null);
            }
            else
            {
                Debug.LogError("[KinematicRangeUncap] 未找到 MissileSimulator.CalculateDrag(10 参重载)，无目标阻力修正未启用");
            }
        }

        [ThreadStatic]
        private static Missile _dragMissile;

        private static readonly HashSet<string> DragFixedLogged =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static void PerformMoveForwardPrefix(Missile __instance)
        {
            _dragMissile = __instance;
        }

        private static void PerformMoveForwardPostfix()
        {
            _dragMissile = null;
        }

        /// <summary>
        /// 原版 CalculateDrag 的第 7 个参数 targetAltitude 只用来查大气密度（诱导阻力分母）。
        /// 飞行更新里若 CurrentTarget 为空，原版传的是导弹自身高度；这里改成 0（海平面）。
        /// 目标存在时保持原版目标高度不变。
        /// </summary>
        private static void CalculateDragPrefix(ref float __6)
        {
            Missile missile = _dragMissile;
            if (missile == null)
            {
                return;
            }
            if (!PlanAcGate.IsEnabled(PlanAcGate.KinematicRangeNoTargetDrag))
            {
                return;
            }
            try
            {
                if (missile.CurrentTarget == null)
                {
                    // 只对 ini 里显式标记的弹药生效
                    RangeConfig cfg = RangeConfigs.Get(missile._ap);
                    if (cfg == null || !cfg.NoTargetDragSeaLevel)
                    {
                        return;
                    }
                    __6 = 0f;
                    if (missile._ap != null
                        && DragFixedLogged.Add(missile._ap._ammunitionFileName ?? string.Empty))
                    {
                        Debug.Log("[KinematicRangeUncap] " + missile._ap._ammunitionFileName
                                  + ": 无目标，诱导阻力改用海平面密度");
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>把运动学 lofts（KappaLoft/Loft）航点的末高度改成 ini 定义值。</summary>
        private static void CreateWaypointConfigsPostfix(Missile.WaypointCreationContext context, List<Missile.WaypointConfig> __result)
        {
            try
            {
                if (context?.Ap == null || __result == null)
                {
                    return;
                }
                if (!PlanAcGate.IsEnabled(PlanAcGate.KinematicRange))
                {
                    return;
                }
                LoftConfig cfg = LoftConfigs.Get(context.Ap);
                if (cfg == null || !cfg.Configured)
                {
                    return;
                }
                for (int i = 0; i < __result.Count; i++)
                {
                    Missile.WaypointConfig item = __result[i];
                    if (item.Settings == null)
                    {
                        continue;
                    }
                    // 只改运动学抛体航点：原版给它 EndHeight=OnLineToTarget（目标高度）
                    if (item.Settings.PitchMode != Waypoint.ToHeightType.KappaLoft
                        && item.Settings.PitchMode != Waypoint.ToHeightType.Loft)
                    {
                        continue;
                    }
                    if (item.Settings.EndHeight.HeightType != Waypoint.HeightType.OnLineToTarget)
                    {
                        continue;
                    }
                    item.Settings.EndHeight = new Waypoint.HeightSettings
                    {
                        HeightType = cfg.HeightType,
                        Altitude = cfg.AltitudeUnity
                    };
                    __result[i] = item;
                    if (cfg.Debug)
                    {
                        Debug.Log("[KinematicRangeUncap] " + context.Ap._ammunitionFileName
                                  + ": loft 末高度 -> " + cfg.AltitudeFeet.ToString("0.#") + " ft ("
                                  + cfg.HeightType + ", 索引 " + i + ")");
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>地图红圈：把"最大射程"显示改成固定射程。</summary>
        private static void MaxRangeInLatPrefix(object __instance, ref double value)
        {
            try
            {
                if (__instance == null)
                {
                    return;
                }
                if (!PlanAcGate.IsEnabled(PlanAcGate.KinematicRange))
                {
                    return;
                }
                object ammo = AmmoProperty?.GetValue(__instance);
                if (ammo == null)
                {
                    return;
                }
                AmmunitionParameters ap = ((Ammunition)ammo)._ap;
                if (ap == null || ap.Kinematics == AmmunitionParameters.KinematicsLevel.None)
                {
                    return;
                }
                RangeConfig cfg = RangeConfigs.Get(ap);
                if (cfg == null || !cfg.Enabled)
                {
                    return;
                }
                object source = SourceProperty?.GetValue(__instance);
                if (cfg.PlayerOnly && !IsPlayer(source as ObjectBase))
                {
                    return;
                }
                // 红圈不显示无限大：MaxRange=-1 时退回静态射程
                float unity = cfg.MaxRangeNm > 0f ? cfg.MaxRangeNm * 27.559496f : ap._launchRangesInUnity.y;
                value = unity * 0.0006047522103382444;
            }
            catch
            {
            }
        }

        private static PropertyInfo AmmoProperty
        {
            get
            {
                if (_ammoProperty == null)
                {
                    Type t = AccessTools.TypeByName("SeapowerUI.ViewModels.AttackingState");
                    _ammoProperty = t?.GetProperty("Ammo", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                return _ammoProperty;
            }
        }

        private static PropertyInfo SourceProperty
        {
            get
            {
                if (_sourceProperty == null)
                {
                    Type t = AccessTools.TypeByName("SeapowerUI.ViewModels.AttackingState");
                    _sourceProperty = t?.GetProperty("Source", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                return _sourceProperty;
            }
        }

        private static PropertyInfo _ammoProperty;
        private static PropertyInfo _sourceProperty;

        /// <summary>替换"动力学最远射程"。</summary>
        private static bool MaxRangeRoughPrefix(AmmunitionParameters __instance, ObjectBase launcher, ref float __result)
        {
            try
            {
                if (__instance == null)
                {
                    return true;
                }
                if (!PlanAcGate.IsEnabled(PlanAcGate.KinematicRange))
                {
                    return true;
                }
                // 只处理动力学弹药；静态射程弹药本来就是 ini 值
                if (__instance.Kinematics == AmmunitionParameters.KinematicsLevel.None)
                {
                    return true;
                }

                RangeConfig cfg = RangeConfigs.Get(__instance);
                if (cfg == null || !cfg.Enabled)
                {
                    return true;
                }
                if (cfg.PlayerOnly && !IsPlayer(launcher))
                {
                    return true;
                }

                if (cfg.MaxRangeNm < 0f)
                {
                    __result = float.MaxValue;
                }
                else if (cfg.MaxRangeNm > 0f)
                {
                    __result = cfg.MaxRangeNm * 27.559496f;
                }
                else
                {
                    __result = __instance._launchRangesInUnity.y;
                }

                if (cfg.Debug)
                {
                    Debug.Log("[KinematicRangeUncap] " + __instance._ammunitionFileName
                              + ": MaxRangeRough -> " + (__result / 27.559496f).ToString("0.#")
                              + " NM (playerOnly=" + cfg.PlayerOnly + ")");
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static bool IsPlayer(ObjectBase launcher)
        {
            try
            {
                return launcher != null && launcher.IsPlayerObject;
            }
            catch
            {
                return false;
            }
        }

        private static void InvalidateCachePostfix()
        {
            RangeConfigs.Invalidate();
            LoftConfigs.Invalidate();
        }
    }

    internal sealed class LoftConfig
    {
        internal bool Configured;
        internal float AltitudeFeet;
        internal float AltitudeUnity;
        internal Waypoint.HeightType HeightType;
        internal bool Debug;
    }

    internal static class LoftConfigs
    {
        private const string Section = "LoftTrajectory";
        private static readonly ConcurrentDictionary<string, LoftConfig> Cache =
            new ConcurrentDictionary<string, LoftConfig>(StringComparer.OrdinalIgnoreCase);
        private static readonly LoftConfig Disabled = new LoftConfig();

        internal static LoftConfig Get(AmmunitionParameters ap)
        {
            if (ap == null || string.IsNullOrEmpty(ap._ammunitionFileName))
            {
                return Disabled;
            }
            return Cache.GetOrAdd(ap._ammunitionFileName, Load);
        }

        internal static void Invalidate()
        {
            Cache.Clear();
        }

        private static LoftConfig Load(string name)
        {
            var cfg = new LoftConfig();
            try
            {
                IniHandler ini = Utils.openIniFile("/ammunition", "/" + name + ".ini", false, true);
                if (ini == null || !ini.doesSectionExist(Section))
                {
                    return cfg;
                }
                float feet = ini.readValue(Section, "EndAltitude", 0f, false);
                if (feet <= 0f)
                {
                    return cfg;
                }
                cfg.AltitudeFeet = feet;
                cfg.AltitudeUnity = Utils.heightInFeetToUnity(feet);
                cfg.HeightType = ParseHeightType(ini.readValue(Section, "EndAltitudeType", "AboveSeaLevel", false));
                cfg.Debug = ini.readValue(Section, "Debug", false, false);
                cfg.Configured = true;
                if (cfg.Debug)
                {
                    Debug.Log("[KinematicRangeUncap] " + name + " loft 配置: EndAltitude=" + feet.ToString("0.#")
                              + " ft / " + cfg.HeightType + " (" + cfg.AltitudeUnity.ToString("0.###") + " unity)");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KinematicRangeUncap] 读取 " + name + " 的 [LoftTrajectory] 失败: " + e.Message);
            }
            return cfg;
        }

        private static Waypoint.HeightType ParseHeightType(string value)
        {
            switch ((value ?? "").Trim().ToLowerInvariant())
            {
                case "absolute":
                    return Waypoint.HeightType.Absolute;
                case "relativetotarget":
                    return Waypoint.HeightType.RelativeToTarget;
                case "percentageoftarget":
                    return Waypoint.HeightType.PercentageOfTarget;
                case "aboveterrain":
                    return Waypoint.HeightType.AboveTerrain;
                default:
                    return Waypoint.HeightType.AboveSeaLevel;
            }
        }
    }

    internal sealed class RangeConfig
    {
        internal bool Enabled;
        internal float MaxRangeNm;
        internal bool PlayerOnly;
        internal bool Debug;
        internal bool NoTargetDragSeaLevel;
    }

    internal static class RangeConfigs
    {
        private const string Section = "KinematicRangeOverride";
        private static readonly ConcurrentDictionary<string, RangeConfig> Cache =
            new ConcurrentDictionary<string, RangeConfig>(StringComparer.OrdinalIgnoreCase);
        private static readonly RangeConfig Disabled = new RangeConfig();

        internal static RangeConfig Get(AmmunitionParameters ap)
        {
            if (ap == null || string.IsNullOrEmpty(ap._ammunitionFileName))
            {
                return Disabled;
            }
            return Cache.GetOrAdd(ap._ammunitionFileName, Load);
        }

        internal static void Invalidate()
        {
            Cache.Clear();
        }

        private static RangeConfig Load(string name)
        {
            var cfg = new RangeConfig();
            try
            {
                // 走游戏的合并 ini（applyModifiers=true），因此 #!extend 文件里的键同样生效
                IniHandler ini = Utils.openIniFile("/ammunition", "/" + name + ".ini", false, true);
                if (ini == null || !ini.doesSectionExist(Section))
                {
                    return cfg;
                }
                cfg.Enabled = ini.readValue(Section, "Enabled", false, false);
                cfg.MaxRangeNm = ini.readValue(Section, "MaxRange", 0f, false);
                cfg.PlayerOnly = ini.readValue(Section, "PlayerOnly", true, false);
                cfg.Debug = ini.readValue(Section, "Debug", false, false);
                cfg.NoTargetDragSeaLevel = ini.readValue(Section, "NoTargetDragSeaLevel", false, false);
                if (cfg.Debug)
                {
                    Debug.Log("[KinematicRangeUncap] " + name + " 配置: Enabled=" + cfg.Enabled
                              + " MaxRange=" + cfg.MaxRangeNm.ToString("0.###")
                              + " PlayerOnly=" + cfg.PlayerOnly
                              + " NoTargetDragSeaLevel=" + cfg.NoTargetDragSeaLevel);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KinematicRangeUncap] 读取 " + name + " 配置失败: " + e.Message);
            }
            return cfg;
        }
    }
}
