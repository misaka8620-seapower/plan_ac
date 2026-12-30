using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PlanAcShared;
using SeaPower;
using UnityEngine;

namespace ModernSensorsMod
{
    /// <summary>
    /// MAWS 驱动：每 0.25 s 扫一遍所有单位，导弹进入 [MAWS] Range 就“发现”。
    ///
    /// 数据源用 ObjectBase._incomingWeapons（GameMain 每帧按武器的
    /// CurrentIntendedTargetObject / 初始目标 直接填充，不依赖探测）——
    /// 因此“导弹到达键值距离就被发现”不需要雷达/ESM 先看到它。
    ///
    /// V2：发现的弹同时加入 _dangerousMissiles；CheckForThreateningMissile
    /// 的后缀（MawsThreatPatch）会把它们补回去并重算 ThreateningMissile。
    /// </summary>
    public sealed class MawsDriver : MonoBehaviour
    {
        /// <summary>扇区/威胁在失去接触后保留的时间（秒），避免闪一下就消失。</summary>
        internal const double PersistenceSec = 3.0;

        /// <summary>1 NM 对应的世界单位（GeoPosition.GetDistance 的返回值单位）。</summary>
        internal const double WorldUnitsPerNm = 27.559496;

        private const double UpdateIntervalSec = 0.25;

        private double _nextUpdate;
        private double _lastUnitErrorLog;

        private void Update()
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsMaws)) return;
                if (GameTime.IsPaused()) return;

                double wall = Time.time;
                if (wall < _nextUpdate) return;
                _nextUpdate = wall + UpdateIntervalSec;

                double now = GameTime.missionElapsedTime;
                var manager = Singleton<ObjectsManager>.Instance;
                if (manager == null) return;

                var units = manager._listOfAllUnits;
                if (units == null) return;

                for (int i = 0; i < units.Count; i++)
                {
                    var unit = units[i];
                    if (unit == null || unit.IsDestroyed || unit._obp == null) continue;

                    try
                    {
                        var settings = IniKeys.Maws(unit._obp);
                        if (!settings.Enabled) continue;

                        UpdateUnit(unit, settings, now);
                    }
                    catch (Exception e)
                    {
                        // 单个单位出错不能拖垮其它单位；日志做节流，避免每 0.25s 刷屏
                        if (wall - _lastUnitErrorLog > 10.0)
                        {
                            _lastUnitErrorLog = wall;
                            Diag.Log("MawsDriver 单位异常（" + unit.getUIDAndName() + "）：" + e.Message);
                        }
                    }
                }

                MawsView.SyncAll();
            }
            catch (Exception e)
            {
                Diag.Log("MawsDriver.Update 异常：" + e.Message);
            }
        }

        private static void UpdateUnit(ObjectBase unit, MawsSettings settings, double now)
        {
            var state = MawsRegistry.GetOrCreate(unit);
            var contacts = state.Contacts;

            for (int i = 0; i < contacts.Count; i++)
                contacts[i].Seen = false;

            var incoming = unit._incomingWeapons;
            if (incoming != null)
            {
                for (int i = 0; i < incoming.Count; i++)
                {
                    var missile = incoming[i] as Missile;
                    if (missile == null || missile.IsDestroyed || !missile.isLaunched()) continue;

                    double distanceWorld = unit._geoPosition.GetDistance(missile._geoPosition, false);
                    float distanceNm = (float)(distanceWorld / WorldUnitsPerNm);
                    if (distanceNm > settings.RangeNm) continue;

                    if (missile.Position == null) continue;

                    // _rwrBearings 里存的是 Unity 偏航；原版 RadarIlluminationWarning.Update
                    // 会再用 UnityYawToTrueHeading 转成真航向。紫色扇区要和红扇区同向，
                    // 所以这里也做同一步转换。
                    float yaw = unit._geoPosition.HeadingRangeMeters(missile.Position.Value).heading;
                    float bearing = Utils.UnityYawToTrueHeading(yaw, unit._geoPosition);

                    MawsContact contact = null;
                    for (int k = 0; k < contacts.Count; k++)
                    {
                        if (ReferenceEquals(contacts[k].Missile, missile))
                        {
                            contact = contacts[k];
                            break;
                        }
                    }
                    if (contact == null)
                    {
                        contact = new MawsContact { Missile = missile };
                        contacts.Add(contact);
                        Diag.Log("MAWS 发现 " + unit.getUIDAndName() + " <- " + missile.getUIDAndName()
                                 + " @" + distanceNm.ToString("0.0") + " NM");
                    }

                    contact.Bearing = bearing;
                    contact.LastSeen = now;
                    contact.Seen = true;

                    // V2：进威胁列表
                    if (!unit._dangerousMissiles.Contains(missile))
                        unit._dangerousMissiles.Add(missile);
                }
            }

            // 清理失去接触/已摧毁的条目
            for (int i = contacts.Count - 1; i >= 0; i--)
            {
                var c = contacts[i];
                if (c.Missile == null || c.Missile.IsDestroyed || now - c.LastSeen > PersistenceSec)
                    contacts.RemoveAt(i);
            }

            state.BuildSnapshot(settings.AngularResolutionDeg, now);
        }

        /// <summary>
        /// 由 CheckForThreateningMissile 的后缀调用：
        /// 把 MAWS 当前看到的弹补回 _dangerousMissiles，并按原版同样规则重算 ThreateningMissile。
        /// </summary>
        internal static void Retain(ObjectBase unit)
        {
            if (unit == null) return;

            var state = MawsRegistry.TryGet(unit);
            if (state == null) return;

            double now = GameTime.missionElapsedTime;
            bool any = false;
            var contacts = state.Contacts;

            for (int i = 0; i < contacts.Count; i++)
            {
                var c = contacts[i];
                var m = c.Missile;
                if (m == null || m.IsDestroyed) continue;
                if (now - c.LastSeen > PersistenceSec) continue;

                if (!unit._dangerousMissiles.Contains(m))
                    unit._dangerousMissiles.Add(m);
                any = true;
            }

            if (!any) return;

            // 原版选择规则（CheckForThreateningMissile 的 LINQ）：
            //   orderby (!(CurrentTarget == this) || _targetLost || IgnoresMissile(m)) ? 1 : 0,
            //           距离平方
            // 第一优先级是“确实在瞄我、没丢目标、不是被忽略的弹”，同优先级再取最近。
            Missile best = null;
            int bestPriority = int.MaxValue;
            float bestSq = float.MaxValue;
            var list = unit._dangerousMissiles;
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                if (m == null || m.IsDestroyed || m.ConnectionLostForever.Value) continue;

                int priority = (!ReferenceEquals(m.CurrentTarget, unit) || m._targetLost || IgnoresMissile(unit, m)) ? 1 : 0;
                float sq = (unit.transform.position - m.transform.position).sqrMagnitude;

                if (priority < bestPriority || (priority == bestPriority && sq < bestSq))
                {
                    bestPriority = priority;
                    bestSq = sq;
                    best = m;
                }
            }

            if (!ReferenceEquals(unit.ThreateningMissile, best))
                unit.ThreateningMissile = best;
        }

        private static readonly ConcurrentDictionary<Type, MethodInfo> IgnoresCache =
            new ConcurrentDictionary<Type, MethodInfo>();

        /// <summary>
        /// 原版 protected virtual bool IgnoresMissile(Missile)：
        /// ObjectBase 返回 false，Aircraft 重写为 “在 _ignoredMissiles 里就忽略”。
        /// 这里按运行时类型反射调用，保证 ThreateningMissile 的排序和原版完全一致。
        /// </summary>
        private static bool IgnoresMissile(ObjectBase unit, Missile missile)
        {
            try
            {
                Type type = unit.GetType();
                MethodInfo method;
                if (!IgnoresCache.TryGetValue(type, out method))
                {
                    method = AccessTools.Method(type, "IgnoresMissile", new[] { typeof(Missile) })
                             ?? AccessTools.Method(typeof(ObjectBase), "IgnoresMissile", new[] { typeof(Missile) });
                    if (method != null) IgnoresCache.TryAdd(type, method);
                }
                if (method == null) return false;

                object result = method.Invoke(unit, new object[] { missile });
                return result is bool ignored && ignored;
            }
            catch
            {
                return false;
            }
        }
    }

    internal sealed class MawsContact
    {
        internal Missile Missile;
        internal float Bearing;
        internal double LastSeen;
        internal bool Seen;
    }

    internal sealed class MawsState
    {
        internal readonly List<MawsContact> Contacts = new List<MawsContact>();

        /// <summary>给渲染用的只读方位快照；每次驱动更新时整体替换（引用赋值是原子的）。</summary>
        internal volatile float[] Snapshot = Array.Empty<float>();

        internal void BuildSnapshot(float angularResolutionDeg, double now)
        {
            float half = Mathf.Max(1f, angularResolutionDeg) * 0.5f;
            var bearings = new List<float>(Contacts.Count);

            for (int i = 0; i < Contacts.Count; i++)
            {
                var c = Contacts[i];
                if (c.Missile == null || c.Missile.IsDestroyed) continue;
                if (now - c.LastSeen > MawsDriver.PersistenceSec) continue;

                bool merged = false;
                for (int k = 0; k < bearings.Count; k++)
                {
                    if (Mathf.Abs(Mathf.DeltaAngle(bearings[k], c.Bearing)) < half)
                    {
                        merged = true;
                        break;
                    }
                }
                if (!merged) bearings.Add(c.Bearing);
            }

            Snapshot = bearings.ToArray();
        }
    }

    internal static class MawsRegistry
    {
        private static readonly ConditionalWeakTable<ObjectBase, MawsState> Table =
            new ConditionalWeakTable<ObjectBase, MawsState>();

        internal static MawsState GetOrCreate(ObjectBase unit)
        {
            return Table.GetValue(unit, _ => new MawsState());
        }

        internal static MawsState TryGet(ObjectBase unit)
        {
            MawsState state;
            return Table.TryGetValue(unit, out state) ? state : null;
        }
    }
}
