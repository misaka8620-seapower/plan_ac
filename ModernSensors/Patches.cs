using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Noesis;
using PlanAcShared;
using SeaPower;
using SeapowerUI;
using UnityEngine;

namespace ModernSensorsMod
{
    /// <summary>
    /// 五个补丁点：
    ///   1. 导引头 LPI  -> RadarCalculator.getSignalStrengthFromWeapon
    ///   2. 雷达 LPI    -> RadarCalculator.getSignalStrength（仅 ESM 调用）
    ///   3. MAWS V2     -> ObjectBase.CheckForThreateningMissile（保留 MAWS 弹并重算威胁）
    ///   4. 紫色扇区    -> GizmoLayer.AddGizmo（把自绘元素挂到玩家单位的 RWR 画布上）
    /// </summary>
    internal static class Patches
    {
        private const string HarmonyId = "io.github.yourname.modern-sensors";

        internal static void Apply()
        {
            var harmony = new Harmony(HarmonyId);

            // ── 1. 导引头 LPI ────────────────────────────────────────────────
            TryPatch(harmony,
                AccessTools.Method(typeof(RadarCalculator), "getSignalStrengthFromWeapon",
                    new[]
                    {
                        typeof(ObjectBase), typeof(ObjectBase), typeof(Vector3), typeof(float),
                        typeof(List<Globals.Frequency>), typeof(WeaponBase).MakeByRefType(), typeof(float)
                    }),
                "getSignalStrengthFromWeapon",
                postfix: new HarmonyMethod(typeof(SeekerLpiPatch), nameof(SeekerLpiPatch.Postfix)));

            // ── 2. 雷达 LPI（带 out 参数的重载）──────────────────────────────
            TryPatch(harmony,
                AccessTools.Method(typeof(RadarCalculator), "getSignalStrength",
                    new[]
                    {
                        typeof(ObjectBase), typeof(ObjectBase), typeof(Vector3), typeof(float),
                        typeof(List<Globals.Frequency>), typeof(List<SensorSystem>).MakeByRefType(),
                        typeof(float), typeof(bool)
                    }),
                "getSignalStrength",
                postfix: new HarmonyMethod(typeof(RadarLpiPatch), nameof(RadarLpiPatch.Postfix)));

            // ── 3. MAWS V2：威胁列表保留 ────────────────────────────────────
            TryPatch(harmony,
                AccessTools.Method(typeof(ObjectBase), "CheckForThreateningMissile", Type.EmptyTypes),
                "CheckForThreateningMissile",
                postfix: new HarmonyMethod(typeof(MawsThreatPatch), nameof(MawsThreatPatch.Postfix)));

            // ── 4. 紫色扇区挂接 ──────────────────────────────────────────────
            TryPatch(harmony,
                AccessTools.Method(typeof(GizmoLayer), "AddGizmo", new[] { typeof(object), typeof(int) }),
                "GizmoLayer.AddGizmo",
                postfix: new HarmonyMethod(typeof(MawsGizmoPatch), nameof(MawsGizmoPatch.Postfix)));

            // ── 5. Chaff 支持 [OnBoardSystems] 与 [Models] ─────────────────────────
            TryPatch(harmony,
                AccessTools.Method(typeof(ChaffCloud), "init",
                    new[] { typeof(ObjectBase), typeof(Vector3), typeof(AmmunitionParameters) }),
                "ChaffCloud.init",
                postfix: new HarmonyMethod(typeof(ChaffSystems), nameof(ChaffSystems.OnInit)));
            TryPatch(harmony,
                AccessTools.Method(typeof(ChaffCloud), "launchChaffEffect",
                    new[] { typeof(WeaponSystemChaff), typeof(GameObject), typeof(GameObject) }),
                "ChaffCloud.launchChaffEffect",
                postfix: new HarmonyMethod(typeof(ChaffSystems), nameof(ChaffSystems.OnLaunch)));
            TryPatch(harmony,
                AccessTools.Method(typeof(ChaffCloud), "OnUpdateEveryFrame", Type.EmptyTypes),
                "ChaffCloud.OnUpdateEveryFrame",
                postfix: new HarmonyMethod(typeof(ChaffSystems), nameof(ChaffSystems.OnUpdateEveryFrame)));

            Diag.Log("补丁应用完成，已挂方法数 = " + harmony.GetPatchedMethods().ToString());
        }

        private static void TryPatch(Harmony harmony, MethodInfo target, string label,
            HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            if (target == null)
            {
                Diag.Log("错误：未找到目标方法 " + label + "，该功能未启用");
                return;
            }

            try
            {
                harmony.Patch(target, prefix, postfix);
                Diag.Log("已挂 " + label);
            }
            catch (Exception e)
            {
                Diag.Log("错误：挂 " + label + " 失败：" + e);
            }
        }
    }

    /// <summary>
    /// 导引头 LPI：主动雷达导引头开机，但 ESM 收不到它的辐射。
    /// 只影响“武器被 ESM 截获”这一条路径（全工程只有 ESM.performESMCalculations 调用此函数）。
    /// </summary>
    internal static class SeekerLpiPatch
    {
        internal static void Postfix(
            ObjectBase targetObject,
            ref WeaponBase detectedEmittingWeapon,
            ref double __result)
        {
            try
            {
                if (__result <= 0.0) return;
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsSeekerLpi)) return;
                if (!(targetObject is WeaponBase wb)) return;

                var ap = wb._ap;
                if (ap == null) return;

                // 只有主动雷达导引头才谈得上“导引头辐射”
                if (ap._guidanceType != AmmunitionParameters.GuidanceType.ActiveRadarHoming) return;
                if (!IniKeys.SeekerLpi(ap)) return;

                __result = 0.0;
                detectedEmittingWeapon = null;
            }
            catch (Exception e)
            {
                Diag.Log("SeekerLpiPatch 异常：" + e.Message);
            }
        }
    }

    /// <summary>
    /// 雷达 LPI：只对 ESM 隐藏。
    ///
    /// 用“频率列表引用相等”识别 ESM 调用：ESM 传的是自己 ESMParameters._frequencies，
    /// 反辐射/被动寻的传的是弹药 _passiveRadarHomingFrequencies，两者是不同实例。
    /// 这样反辐射弹、被动雷达寻的、武器系统检查都保持原版。
    /// </summary>
    internal static class RadarLpiPatch
    {
        internal static void Postfix(
            ObjectBase ownObj,
            List<Globals.Frequency> frequencies,
            ref List<SensorSystem> detectedEmittingSensorSystems,
            ref double __result)
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsRadarLpi)) return;
                if (detectedEmittingSensorSystems == null || detectedEmittingSensorSystems.Count == 0) return;
                if (!IsEsmCall(ownObj, frequencies)) return;

                for (int i = detectedEmittingSensorSystems.Count - 1; i >= 0; i--)
                {
                    var radar = detectedEmittingSensorSystems[i] as SensorSystemRadar;
                    if (radar != null && radar._radar != null && IniKeys.RadarLpi(radar._radar._rp))
                        detectedEmittingSensorSystems.RemoveAt(i);
                }

                if (detectedEmittingSensorSystems.Count == 0) __result = 0.0;
            }
            catch (Exception e)
            {
                Diag.Log("RadarLpiPatch 异常：" + e.Message);
            }
        }

        private static bool IsEsmCall(ObjectBase ownObj, List<Globals.Frequency> frequencies)
        {
            if (ownObj == null || frequencies == null) return false;
            var obp = ownObj._obp;
            if (obp == null) return false;

            var esms = obp._esmSystems;
            if (esms == null) return false;

            for (int i = 0; i < esms.Count; i++)
            {
                var esmSystem = esms[i];
                if (esmSystem == null || esmSystem._esm == null || esmSystem._esm._ep == null) continue;
                if (ReferenceEquals(esmSystem._esm._ep._frequencies, frequencies)) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// MAWS V2：原版 CheckForThreateningMissile 会把“既不在 _threats、又不给 RWR 告警”
    /// 的弹从 _dangerousMissiles 里删掉。MAWS 发现的弹通常不在 _threats，所以这里
    /// 在方法结束后把 MAWS 当前看到的弹补回去，并重算 ThreateningMissile。
    /// </summary>
    internal static class MawsThreatPatch
    {
        internal static void Postfix(ObjectBase __instance)
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsMaws)) return;
                MawsDriver.Retain(__instance);
            }
            catch (Exception e)
            {
                Diag.Log("MawsThreatPatch 异常：" + e.Message);
            }
        }
    }

    /// <summary>
    /// 紫色扇区挂接：AddGizmo 收到的 Canvas 就是原版 RWR 模板里
    /// 绑定单位经纬度的那块画布（UnitOverlay.xaml 的 RadarIlluminationWarning 模板）。
    /// </summary>
    internal static class MawsGizmoPatch
    {
        internal static void Postfix(object gizmo)
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsMaws)) return;
                if (!(gizmo is Canvas canvas)) return;
                if (!(canvas.DataContext is RadarIlluminationWarning warning)) return;

                var viewModel = warning.Unit;
                if (viewModel == null || viewModel.Unit == null) return;

                var unit = viewModel.Unit.BaseObject;
                if (unit == null) return;

                MawsView.Attach(canvas, unit);
            }
            catch (Exception e)
            {
                Diag.Log("MawsGizmoPatch 异常：" + e.Message);
            }
        }
    }
}
