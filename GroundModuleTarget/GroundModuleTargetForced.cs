using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace GroundModuleTargetMod
{
    /// <summary>一次“指定模块攻击”的绑定：某个地面单位 + 玩家指定的 TargetPoint。</summary>
    internal sealed class GmtForcedBinding
    {
        public LandUnit Target;
        public LandUnitParameters.TargetPoint Point;
        /// <summary>非空 = 反辐射弹模式：强制指定这部雷达（Point 只用于日志/名字）。</summary>
        public SensorSystemRadar Radar;
        public float Created;
        public float LastUsed;
    }

    /// <summary>
    /// 指定模块攻击的核心：在玩家方攻击方调用原版
    /// <see cref="Utils.AssignLandUnitTargetPoint"/>（EngageTask 创建、武器发射、对齐重选、炮/CIWS 定期重摇）
    /// 时，如果该目标上有有效绑定，就返回玩家指定的模块。
    ///
    /// · 绑定按【目标地面单位】记，玩家方（AcceptsOrdersFromPlayer）的任何攻击方都遵守，编队僚机一起生效；
    /// · 指定的模块所有关联系统都被摧毁后绑定自动解除，交还原版逻辑重新选点；
    /// · 目标被毁、玩家下达普通右键攻击（不走菜单）、或长时间没有任何已方单位在打它时也会解除。
    /// </summary>
    internal static class GmtForcedTargets
    {
        /// <summary>菜单项回调执行期间置 true，避免原版 AutoAttack 的清理 Prefix 把刚设好的绑定清掉。</summary>
        public static bool MenuInvoking;

        private static readonly Dictionary<int, GmtForcedBinding> _bindings = new Dictionary<int, GmtForcedBinding>();
        private const float IdleGraceSeconds = 10f;

        public static bool AllDestroyed(LandUnitParameters.TargetPoint tp)
        {
            if (tp._associatedSystems == null || tp._associatedSystems.Count == 0) return false;
            for (int i = 0; i < tp._associatedSystems.Count; i++)
            {
                var s = tp._associatedSystems[i];
                if (s != null && !s.IsDestroyed) return false;
            }
            return true;
        }

        public static void Bind(LandUnit target, LandUnitParameters.TargetPoint point)
        {
            if (target == null) return;
            SetBinding(target, point, null);
        }

        /// <summary>反辐射弹：强制指定阵地内某一部雷达（SensorSystemRadar）。</summary>
        public static void BindRadar(LandUnit target, LandUnitParameters.TargetPoint point, SensorSystemRadar radar)
        {
            if (target == null || radar == null) return;
            SetBinding(target, point, radar);
        }

        private static void SetBinding(LandUnit target, LandUnitParameters.TargetPoint point, SensorSystemRadar radar)
        {
            var b = new GmtForcedBinding
            {
                Target = target,
                Point = point,
                Radar = radar,
                Created = Time.realtimeSinceStartup,
                LastUsed = Time.realtimeSinceStartup
            };
            _bindings[target.UniqueID] = b;
            GmtLog.Info((radar != null ? "已指定反辐射雷达: " : "已指定攻击模块: ")
                + target.getUIDAndName() + " -> " + point._name);
        }

        public static bool RadarUsable(SensorSystemRadar radar)
        {
            return radar != null && !radar.IsDestroyed && !radar.Inoperable.Value && radar.IsOn.Value;
        }

        /// <summary>供 RadiationSeeker 补丁查询：目标上有反辐射雷达绑定，且攻击方是玩家方。</summary>
        public static bool TryGetRadarBinding(ObjectBase targetObject, ObjectBase attackingObject, out GmtForcedBinding binding)
        {
            binding = null;
            if (targetObject == null || _bindings.Count == 0) return false;
            if (attackingObject == null || !attackingObject.AcceptsOrdersFromPlayer) return false;
            if (!(targetObject is LandUnit land)) return false;
            GmtForcedBinding b;
            if (!_bindings.TryGetValue(land.UniqueID, out b)) return false;
            if (!ReferenceEquals(b.Target, land) || b.Radar == null) return false;
            binding = b;
            return true;
        }

        public static void Clear(ObjectBase target)
        {
            if (target == null) return;
            if (_bindings.ContainsKey(target.UniqueID))
                GmtLog.Info("已解除模块指定: " + target.getUIDAndName());
            _bindings.Remove(target.UniqueID);
        }

        public static void ClearAll()
        {
            if (_bindings.Count > 0) GmtLog.Info("清空全部模块指定（共 " + _bindings.Count + " 条）");
            _bindings.Clear();
        }

        /// <summary>AssignLandUnitTargetPoint 的 Prefix 调用；返回 true 表示已用绑定结果短路原版。</summary>
        public static bool TryForce(ObjectBase targetObject, ObjectBase attackingObject, ref LandUnitParameters.TargetPoint result)
        {
            if (targetObject == null || _bindings.Count == 0) return false;
            if (attackingObject == null || !attackingObject.AcceptsOrdersFromPlayer) return false;
            if (!(targetObject is LandUnit land)) return false;

            GmtForcedBinding b;
            if (!_bindings.TryGetValue(land.UniqueID, out b)) return false;
            if (!ReferenceEquals(b.Target, land))
            {
                _bindings.Remove(land.UniqueID);
                return false;
            }
            // 反辐射雷达绑定不走 TargetPoint（原版 ARH 本来就不选目标点）
            if (b.Radar != null) return false;
            if (land.IsDestroyed || !Utils.IsCurrentTargetPointStillValid(b.Point))
            {
                _bindings.Remove(land.UniqueID);
                GmtLog.Info("指定模块已摧毁/失效，交还原版选点: " + land.getUIDAndName() + " -> " + b.Point._name);
                return false;
            }
            b.LastUsed = Time.realtimeSinceStartup;
            result = b.Point;
            return true;
        }

        /// <summary>由 Driver 定时调用：清理已失效/已不再被玩家攻击的绑定。</summary>
        public static void TickCleanup()
        {
            if (_bindings.Count == 0) return;
            if (Globals._playerTaskforce == null)
            {
                _bindings.Clear();
                return;
            }

            List<int> remove = null;
            float now = Time.realtimeSinceStartup;
            foreach (var kv in _bindings)
            {
                var b = kv.Value;
                bool drop = false;
                try
                {
                    if (b.Target == null || b.Target.IsDestroyed)
                    {
                        drop = true;
                    }
                    else if (b.Radar != null)
                    {
                        if (!RadarUsable(b.Radar))
                        {
                            drop = true;
                            GmtLog.Info("指定雷达已摧毁/关机，解除绑定: " + b.Target.getUIDAndName() + " -> " + b.Point._name);
                        }
                    }
                    else if (!Utils.IsCurrentTargetPointStillValid(b.Point))
                    {
                        drop = true;
                        GmtLog.Info("指定模块已摧毁，解除绑定: " + b.Target.getUIDAndName() + " -> " + b.Point._name);
                    }
                    else if (!IsTrackedByPlayerAttack(b.Target) && now - Mathf.Max(b.Created, b.LastUsed) > IdleGraceSeconds)
                    {
                        drop = true;
                        GmtLog.Info("已无玩家单位攻击该目标，解除绑定: " + b.Target.getUIDAndName());
                    }
                }
                catch
                {
                    drop = true;
                }
                if (drop)
                {
                    if (remove == null) remove = new List<int>();
                    remove.Add(kv.Key);
                }
            }
            if (remove != null)
            {
                for (int i = 0; i < remove.Count; i++) _bindings.Remove(remove[i]);
            }
        }

        private static bool IsTrackedByPlayerAttack(ObjectBase target)
        {
            var tf = Globals._playerTaskforce;
            if (tf == null) return false;
            // 玩家已发射的武器（导弹/炸弹在途）也算“仍在攻击该目标”
            try
            {
                if (tf._taskforceWeapons != null)
                {
                    for (int i = 0; i < tf._taskforceWeapons.Count; i++)
                    {
                        var wb = tf._taskforceWeapons[i] as WeaponBase;
                        if (wb == null || wb.IsDestroyed) continue;
                        if (wb.CurrentIntendedTargetObject == target) return true;
                        if (wb.CurrentTarget == target) return true;
                    }
                }
            }
            catch { /* 忽略 */ }
            if (tf._taskforceUnits == null) return false;
            for (int i = 0; i < tf._taskforceUnits.Count; i++)
            {
                var u = tf._taskforceUnits[i];
                if (u == null || u.IsDestroyed) continue;
                try
                {
                    var ai = u._ai;
                    if (ai != null)
                    {
                        if (ai._objectToDestroy == target || ai._objectToAttack == target) return true;
                        if (ai._objectsToDestroyList != null && ai._objectsToDestroyList.Contains(target)) return true;
                    }
                    var form = u.Formation;
                    if (form != null && form._objectsToDestroy != null && form._objectsToDestroy.Contains(target)) return true;

                    var tasks = u._currentEngageTasks;
                    if (tasks != null)
                    {
                        for (int j = 0; j < tasks.Count; j++)
                        {
                            var t = tasks[j];
                            if (t != null && t._targetObject == target) return true;
                        }
                    }
                    var aligns = u._alignmentTasks;
                    if (aligns != null)
                    {
                        for (int j = 0; j < aligns.Count; j++)
                        {
                            var a = aligns[j];
                            if (a != null && a._targetObject == target) return true;
                        }
                    }
                    var obp = u._obp;
                    if (obp != null && obp._weaponSystems != null)
                    {
                        for (int j = 0; j < obp._weaponSystems.Count; j++)
                        {
                            var w = obp._weaponSystems[j];
                            if (w == null) continue;
                            if ((w._executingEngageTask && w._targetObject == target)
                                || (w._takenEngageTask != null && w._takenEngageTask._targetObject == target))
                                return true;
                        }
                    }
                }
                catch { /* 忽略单个单位的异常 */ }
            }
            return false;
        }
    }

    /// <summary>原版 AssignLandUnitTargetPoint 的 Prefix：玩家指定了模块时直接返回那个模块。</summary>
    [HarmonyPatch(typeof(Utils), nameof(Utils.AssignLandUnitTargetPoint))]
    internal static class Patch_AssignLandUnitTargetPoint
    {
        private static bool Prefix(ObjectBase targetObject, bool excludeDestroyedSystems, ObjectBase attackingObject,
                                   ref LandUnitParameters.TargetPoint __result)
        {
            try
            {
                return !GmtForcedTargets.TryForce(targetObject, attackingObject, ref __result);
            }
            catch (Exception e)
            {
                GmtLog.Warn("目标点分配补丁异常: " + e.Message);
                return true;
            }
        }
    }

    /// <summary>
    /// 反辐射弹（ARH）的原版导引头会自己在发射目标内挑一部发射中的雷达（RadiationSeeker.getTargetSensorSystemPosition）。
    /// Prefix：如果玩家用菜单指定了某部雷达，且它仍在开机并出现在本帧探测到的发射雷达列表里，就锁定这部雷达。
    /// </summary>
    [HarmonyPatch]
    internal static class Patch_RadiationSeekerTargetRadar
    {
        private static readonly System.Reflection.FieldInfo AmmoField =
            typeof(SeekerBase).GetField("_ammoObject", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(RadiationSeeker), "getTargetSensorSystemPosition",
                new[] { typeof(List<SensorSystem>), typeof(bool) });
        }

        private static bool Prefix(RadiationSeeker __instance, List<SensorSystem> detectedEmittingSensorSystems, ref Vector3 __result)
        {
            try
            {
                var wb = AmmoField != null ? AmmoField.GetValue(__instance) as WeaponBase : null;
                if (wb == null) return true;
                var target = wb.CurrentIntendedTargetObject;
                GmtForcedBinding b;
                if (!GmtForcedTargets.TryGetRadarBinding(target, wb._launchPlatform, out b)) return true;

                var radar = b.Radar;
                if (!GmtForcedTargets.RadarUsable(radar))
                {
                    // 指定雷达被毁/关机：解除绑定，交还原版选雷达
                    GmtForcedTargets.Clear(target);
                    if (ReferenceEquals(__instance._targetSensorSystem, radar)) __instance._targetSensorSystem = null;
                    return true;
                }
                if (detectedEmittingSensorSystems != null && detectedEmittingSensorSystems.Contains(radar))
                {
                    __instance._targetSensorSystem = radar;
                    __result = radar.AimPointPosition;
                    b.LastUsed = Time.realtimeSinceStartup;
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                GmtLog.Warn("反辐射导引头补丁异常: " + e.Message);
                return true;
            }
        }
    }
}
