using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PlanAcShared;
using SeaPower;
using UnityEngine;

namespace ModernSensorsMod
{
    /// <summary>
    /// DIRCM 定向红外对抗驱动。
    ///
    /// 单位 ini 的 [DIRCM] 段：
    ///   Enabled=True / Range=5(km) / Channels=1
    ///   Angle=-90,90|-90,45
    ///   Generation=1|2 / Chance=0.5 / Cooldown=3 / RetryInterval=1
    ///
    /// 成功干扰 = 把导弹的 _deviationMagnitudeWithJam 置成原版电子干扰同款 1.8898791，
    /// 之后导弹末端逻辑自动关导引头、断制导、偏离瞄准点。
    ///
    /// 通道模型：
    ///   · 成功才占通道，成功后该通道冷却 Cooldown 秒；
    ///   · 失败不占通道，同一枚弹按 RetryInterval 重试；
    ///   · 有多个空闲通道时，同一轮可以依次干扰多枚。
    /// </summary>
    public sealed class DircmDriver : MonoBehaviour
    {
        private const double UpdateIntervalSec = 0.25;

        /// <summary>原版所有电子干扰路径使用的偏离量。</summary>
        private const float VanillaJamDeviation = 1.8898791f;

        private double _nextUpdate;
        private double _lastUnitErrorLog;

        private void Update()
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsDircm)) return;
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
                        var settings = IniKeys.Dircm(unit._obp);
                        if (!settings.Enabled || settings.RangeKm <= 0f || settings.Channels <= 0) continue;
                        Process(unit, settings, now);
                    }
                    catch (Exception e)
                    {
                        if (wall - _lastUnitErrorLog > 10.0)
                        {
                            _lastUnitErrorLog = wall;
                            Diag.Log("DIRCM 单位异常（" + unit.getUIDAndName() + "）：" + e.Message);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Diag.Log("DircmDriver.Update 异常：" + e.Message);
            }
        }

        private static void Process(ObjectBase unit, DircmSettings settings, double now)
        {
            var state = DircmRegistry.GetOrCreate(unit);
            state.EnsureChannels(settings.Channels);
            Prune(state);

            var incoming = unit._incomingWeapons;
            if (incoming == null) return;

            Vector3 unitPos = unit.transform.position;
            Quaternion invRot = Quaternion.Inverse(unit.transform.rotation);
            float rangeWorld = settings.RangeKm * 1000f * 0.0148809375f;
            float rangeSq = rangeWorld * rangeWorld;

            for (int i = 0; i < incoming.Count; i++)
            {
                var missile = incoming[i] as Missile;
                if (missile == null || missile.IsDestroyed || !missile.isLaunched()) continue;
                if (state.Jammed.Contains(missile)) continue;

                // 已经被雷达干扰/其它 DIRCM 干扰过的弹不再占用通道
                if (missile._deviationMagnitudeWithJam > 0f)
                {
                    state.Jammed.Add(missile);
                    continue;
                }

                var seeker = missile._seeker;
                if (seeker == null) continue;
                if (seeker._guidanceType != AmmunitionParameters.GuidanceType.IRHoming) continue;
                if (!seeker.isActive()) continue;
                if (!ReferenceEquals(missile.CurrentTarget, unit)) continue;

                Vector3 rel = missile.transform.position - unitPos;
                float distSq = rel.sqrMagnitude;
                if (distSq > rangeSq) continue;
                if (!InAngle(rel, invRot, settings)) continue;

                double lastAttempt;
                if (state.LastAttempt.TryGetValue(missile, out lastAttempt)
                    && now - lastAttempt < settings.RetryInterval)
                {
                    continue;
                }

                int channel = FindIdleChannel(state, now);
                if (channel < 0) break;

                state.LastAttempt[missile] = now;
                float actual = ComputeChance(unit, missile, settings);
                float roll = Utils.RandomFloat(0f, 1f);

                if (roll >= actual) continue;

                // 与原版电子干扰完全相同的效果
                missile._deviationMagnitudeWithJam = VanillaJamDeviation;
                state.Jammed.Add(missile);
                state.ChannelReadyAt[channel] = now + settings.Cooldown;

                Diag.Log("DIRCM 干扰成功："
                         + unit.getUIDAndName() + " -> " + missile.getUIDAndName()
                         + " 距离 " + (Mathf.Sqrt(distSq) / (float)MawsDriver.WorldUnitsPerNm).ToString("0.00") + " NM"
                         + " 实际率 " + actual.ToString("0.###")
                         + " 掷骰 " + roll.ToString("0.###")
                         + " 通道冷却 " + settings.Cooldown.ToString("0.##") + "s");

                RaiseJamAlert(unit, missile);
                try { missile._taskforce?.RecordWeaponJammed(missile); } catch { /* 统计失败不影响干扰 */ }
            }
        }

        /// <summary>
        /// 复用原版电子干扰的事件播报：OrderLog/AttackingWeaponJammed。
        /// 文本占位符与 ECM.tryToJamAttackingWeapon 完全一致：
        ///   ${Name}   由 RaiseAlert 用干扰方填充
        ///   ${TrackInfo}${TrackId} 由来袭弹的绘图台接触决定
        ///   ${Target} 由来袭弹的短名称填充
        /// </summary>
        private static void RaiseJamAlert(ObjectBase unit, Missile missile)
        {
            try
            {
                var viewModel = Globals._mainGameViewModel;
                if (viewModel == null) return;

                var language = Singleton<LanguageResourceHandler>.Instance;
                if (language == null) return;

                string text = language.getText("OrderLog", "AttackingWeaponJammed");
                Vehicle mapVehicle = missile.GetMapVehicle(Globals._playerTaskforce);
                if (mapVehicle != null)
                {
                    text = text.Replace("${TrackInfo}", language.getText("OrderLog", "TrackInfo") + " ");
                    text = text.Replace("${TrackId}", mapVehicle.Id.ToString());
                }
                else
                {
                    text = text.Replace("${TrackInfo}", "");
                    text = text.Replace("${TrackId}", "???");
                }
                text = text.Replace("${Target}", missile.DisplayNameShort);

                viewModel.RaiseAlert(unit, text);
            }
            catch (Exception e)
            {
                Diag.Log("DIRCM 播报异常：" + e.Message);
            }
        }

        /// <summary>
        /// 1 代：实际率 = clamp01(Chance * 难度系数 - AntiCountermeasuresBonus)
        /// 2 代：实际率 = clamp01(Chance * 难度系数)
        /// 难度系数与原版电子干扰一致。
        /// </summary>
        private static float ComputeChance(ObjectBase unit, Missile missile, DircmSettings settings)
        {
            float difficulty = 1f;
            if (missile.IsPlayerObject)
                difficulty -= Globals._ecmJamChanceReduction;
            else if (unit.IsPlayerObject)
                difficulty += Globals._ecmJamChanceBonus;

            float chance = Mathf.Clamp01(settings.Chance * difficulty);
            if (float.IsNaN(chance)) chance = 0f;

            if (settings.Generation == 1 && missile._ap != null)
            {
                float anti = missile._ap._antiChaffBonus;
                if (float.IsNaN(anti)) anti = 0f;
                chance = Mathf.Clamp01(chance - anti);
            }

            return float.IsNaN(chance) ? 0f : chance;
        }

        /// <summary>
        /// 机身局部坐标：水平 -180..180（+右/-左），垂直 -90..90（+上/-下）。
        /// 水平 min&gt;max 表示跨 ±180 的后半球弧。
        /// </summary>
        private static bool InAngle(Vector3 rel, Quaternion invRot, DircmSettings settings)
        {
            float distSq = rel.sqrMagnitude;
            if (distSq < 0.0001f) return true;

            float dist = Mathf.Sqrt(distSq);
            Vector3 local = invRot * rel;

            float h = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float v = Mathf.Asin(Mathf.Clamp(local.y / dist, -1f, 1f)) * Mathf.Rad2Deg;

            bool inHorizontal =
                (settings.HMin <= -180f && settings.HMax >= 180f)          // 全向（默认）
                || ((settings.HMin < settings.HMax)
                    ? (settings.HMin < h && h < settings.HMax)
                    : (settings.HMax >= h || h >= settings.HMin));

            if (!inHorizontal) return false;
            return v >= settings.VMin && v <= settings.VMax;
        }

        private static int FindIdleChannel(DircmState state, double now)
        {
            for (int i = 0; i < state.ChannelReadyAt.Length; i++)
            {
                if (state.ChannelReadyAt[i] <= now) return i;
            }
            return -1;
        }

        private static void Prune(DircmState state)
        {
            if (state.Jammed.Count > 0)
            {
                List<Missile> remove = null;
                foreach (var missile in state.Jammed)
                {
                    if (missile == null || missile.IsDestroyed)
                    {
                        if (remove == null) remove = new List<Missile>();
                        remove.Add(missile);
                    }
                }
                if (remove != null)
                {
                    for (int i = 0; i < remove.Count; i++) state.Jammed.Remove(remove[i]);
                }
            }

            if (state.LastAttempt.Count > 0)
            {
                List<Missile> remove = null;
                foreach (var pair in state.LastAttempt)
                {
                    if (pair.Key == null || pair.Key.IsDestroyed)
                    {
                        if (remove == null) remove = new List<Missile>();
                        remove.Add(pair.Key);
                    }
                }
                if (remove != null)
                {
                    for (int i = 0; i < remove.Count; i++) state.LastAttempt.Remove(remove[i]);
                }
            }
        }
    }

    internal sealed class DircmState
    {
        internal double[] ChannelReadyAt;
        internal readonly HashSet<Missile> Jammed = new HashSet<Missile>();
        internal readonly Dictionary<Missile, double> LastAttempt = new Dictionary<Missile, double>();

        internal void EnsureChannels(int count)
        {
            if (count <= 0) count = 1;
            if (ChannelReadyAt == null || ChannelReadyAt.Length != count)
                ChannelReadyAt = new double[count];
        }
    }

    internal static class DircmRegistry
    {
        private static readonly ConditionalWeakTable<ObjectBase, DircmState> Table =
            new ConditionalWeakTable<ObjectBase, DircmState>();

        internal static DircmState GetOrCreate(ObjectBase unit)
        {
            return Table.GetValue(unit, _ => new DircmState());
        }
    }
}
