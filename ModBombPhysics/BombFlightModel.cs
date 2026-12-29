using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace ModBombPhysicsMod
{
    internal struct BpSimState
    {
        public Vector3 PosM;   // 米
        public Vector3 VelM;   // 米/秒
        public float Time;
    }

    internal sealed class BpSimResult
    {
        public Vector3 ImpactPosU;
        public float ImpactPosM_y;
        public float MissM;
        public float Time;
        public float AlongErrorM;
        public float LateralErrorM;
    }

    internal sealed class BpEnvelopeResult
    {
        public bool Allowed;
        public int Reason; // 0=ok 1=TooFar 2=TooClose 3=DeadZone
        public float DistU;
        public float MinRangeU;
        public float MaxRangeU;
        public float MinRangeM;
        public float MaxRangeM;
        public float PredictedMissM;
        public float PredictedTime;
    }

    /// <summary>
    /// 可配置滑翔/动力炸弹的简化点质量飞行模型（全部内部用米/米每秒，接口用游戏 unity 坐标）。
    /// 同一套 Step 同时用于实际炸弹物理与投放包线/落点预测。
    /// </summary>
    internal static class BombFlightModel
    {
        public const float MetersPerUnity = 67.200066f;
        public const float UnityPerMeter = 0.0148809375f;
        public const float Gravity = 9.81f;

        public const int ReasonOk = 0;
        public const int ReasonTooFar = 1;
        public const int ReasonTooClose = 2;
        public const int ReasonDeadZone = 3;

        private sealed class CacheEntry
        {
            public double Time;
            public BpEnvelopeResult Result;
        }

        private static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>();

        /// <summary>推进一个时间步（dt 秒）。elapsed 为距投放时间（用于动力工作时间）。</summary>
        public static void StepM(ref BpSimState st, Vector3 aimM, Vector3 targetVelM, BombPhysicsParams p, float dt, float elapsed)
        {
            Vector3 vel = st.VelM;
            float v = vel.magnitude;
            if (v < 1f) v = 1f;
            Vector3 dir = v > 0.001f ? vel / v : Vector3.forward;

            Vector3 to = aimM - st.PosM;
            float rawDist = to.magnitude;
            if (targetVelM.sqrMagnitude > 0.01f)
            {
                float eta = to.magnitude / Mathf.Max(v, 50f);
                to += targetVelM * Mathf.Min(eta, 180f);
            }
            Vector3 toH = new Vector3(to.x, 0f, to.z);
            float distH = toH.magnitude;
            float alt = st.PosM.y - aimM.y;
            // 末段触发距离：优先用弹药 [Guidance] TerminalApproachDist（有限值时），否则用 ModBombPhysics.TerminalRange
            float termDistU = p.TerminalRangeM * UnityPerMeter;
            if (p.Ap != null && p.Ap._terminalApproachDist > 0.01f && p.Ap._terminalApproachDist < 100000f)
                termDistU = p.Ap._terminalApproachDist;
            float termDistM = termDistU * MetersPerUnity;
            bool terminal = distH <= termDistM || alt <= 40f;

            Vector3 posM = st.PosM;
            float rho = Mathf.Clamp(Mathf.Exp(-Mathf.Max(0f, posM.y - aimM.y) / 8500f), 0.35f, 1.1f);
            float dragK = p.DragK * rho;

            // [Guidance] DropDuration：投放后的初始自由下落阶段（不点火、不滑翔、不制导），同原版导弹
            float dropLeft = 0f;
            try
            {
                if (p.Ap != null && p.Ap._dropDuration > 0f) dropLeft = p.Ap._dropDuration - elapsed;
            }
            catch { /* 忽略 */ }
            if (dropLeft > 0f)
            {
                float vd = vel.magnitude;
                Vector3 dd = vd > 0.001f ? vel / vd : Vector3.forward;
                // 仅重力 + 气动阻力，速度方向按重力下沉
                Vector3 gDir = (dd + Vector3.down * (Gravity * dt / Mathf.Max(vd, 1f))).normalized;
                float newVd = Mathf.Max(15f, vd + (-Gravity * gDir.y - dragK * vd * vd) * dt);
                st.VelM = gDir * newVd;
                st.PosM += st.VelM * dt;
                st.Time += dt;
                return;
            }

            float thrust = 0f;
            if (p.Kind == BombKind.JdamLr)
            {
                bool on = p.MotorBurnTime <= 0f || elapsed < p.MotorBurnTime;
                if (on)
                {
                    if (p.Power == BombPowerKind.Rocket)
                    {
                        thrust = p.MotorThrust;
                    }
                    else
                    {
                        float dragA = dragK * v * v;
                        float extra = p.JetThrustGain * Mathf.Max(0f, p.JetMaxSpeed - v);
                        thrust = Mathf.Clamp(dragA + extra, 0f, p.JetAcceleration);
                    }
                }
            }

            Vector3 desiredDir;
            if (terminal)
            {
                desiredDir = to.sqrMagnitude > 0.0001f ? to.normalized : dir;
            }
            else
            {
                Vector3 hDir = distH > 0.05f ? toH / distH : new Vector3(dir.x, 0f, dir.z).normalized;
                if (hDir.sqrMagnitude < 1e-6f) hDir = Vector3.forward;
                float gammaDes = -Mathf.Atan(1f / Mathf.Max(0.3f, p.GlideRatio));
                // 滑翔段始终保持最佳滑翔角，不提前指向目标；只有进入末段（TerminalApproachDist）才转向目标
                // 动力段近似平飞：-0.03 比最佳滑翔角更平缓，必须用 Max（角度为负，越接近0越平）
                if (thrust > 0.5f) gammaDes = Mathf.Max(gammaDes, -0.03f);
                desiredDir = new Vector3(hDir.x * Mathf.Cos(gammaDes), Mathf.Sin(gammaDes), hDir.z * Mathf.Cos(gammaDes)).normalized;
            }

            float steerG = terminal ? Mathf.Max(p.SteerG, p.TerminalSteerG) : p.SteerG;
            float latRate = (steerG * Gravity) / Mathf.Max(v, 30f);         // 舵面/过载限制的角速度 rad/s
            float liftRate = p.GlideRatio * p.DragK * rho * v;              // 升力限制的抬头角速度 rad/s
            if (terminal) liftRate = latRate;

            float curGamma = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f));
            float desGamma = Mathf.Asin(Mathf.Clamp(desiredDir.y, -1f, 1f));
            float gDiff = desGamma - curGamma;
            float gRate = gDiff >= 0f ? Mathf.Min(latRate, liftRate) : latRate;
            if (terminal) gRate = latRate;
            float gStep = Mathf.Clamp(gDiff, -gRate * dt, gRate * dt);
            float newGamma = curGamma + gStep;

            Vector3 dirH = new Vector3(dir.x, 0f, dir.z);
            Vector3 desH = new Vector3(desiredDir.x, 0f, desiredDir.z);
            if (dirH.sqrMagnitude < 1e-6f) dirH = desH.sqrMagnitude > 1e-6f ? desH : Vector3.forward;
            if (desH.sqrMagnitude > 1e-6f)
            {
                float ang = Vector3.SignedAngle(dirH, desH, Vector3.up) * Mathf.Deg2Rad;
                float maxYaw = latRate * dt;
                float yawStep = Mathf.Clamp(ang, -maxYaw, maxYaw);
                dirH = Quaternion.AngleAxis(yawStep * Mathf.Rad2Deg, Vector3.up) * dirH;
            }
            dirH = dirH.normalized;
            float cosG = Mathf.Cos(newGamma);
            Vector3 newDir = new Vector3(dirH.x * cosG, Mathf.Sin(newGamma), dirH.z * cosG).normalized;

            float alongAcc = -Gravity * newDir.y + thrust - dragK * v * v;
            float newV = Mathf.Max(15f, v + alongAcc * dt);
            st.VelM = newDir * newV;
            st.PosM += st.VelM * dt;
            st.Time += dt;
        }

        /// <summary>从某个投放状态预演到落地/命中高度，返回预测落点与偏差（输入输出为游戏 unity 坐标）。</summary>
        public static BpSimResult Simulate(Vector3 startPosU, Vector3 startVelU, Vector3 aimU, Vector3 targetVelU, BombPhysicsParams p,
                                           float startElapsed = 0f, float maxTime = 200f, float dt = 0.12f)
        {
            var st = new BpSimState
            {
                PosM = startPosU * MetersPerUnity,
                VelM = startVelU * MetersPerUnity,
                Time = 0f
            };
            Vector3 aimM = aimU * MetersPerUnity;
            Vector3 tvelM = targetVelU * MetersPerUnity;
            Vector3 bearing = new Vector3(aimU.x - startPosU.x, 0f, aimU.z - startPosU.z);
            if (bearing.sqrMagnitude > 1e-8f) bearing.Normalize();
            // 目标当前位置与预测位置之间可能差几百米，along/lateral 相对前者意义不大；均由 miss 判定
            int maxSteps = Mathf.CeilToInt(maxTime / Mathf.Max(dt, 0.02f));
            for (int i = 0; i < maxSteps; i++)
            {
                // 预演时 amM 是投放瞬间的目标位置；活动目标每步要推进到当前时刻，StepM 只在此基础上再加未来提前量
                Vector3 aimStepM = aimM + tvelM * st.Time;
                StepM(ref st, aimStepM, tvelM, p, dt, startElapsed + st.Time);
                if (st.PosM.y <= aimM.y + 0.5f || st.PosM.y <= 0.5f) break;
            }
            Vector3 impU = st.PosM * UnityPerMeter;
            // 活动目标：命中判定按目标在飞行时间后的预测位置，避免包线把正常前置量误判为脱靶
            Vector3 aimFinalU = aimU + targetVelU * st.Time;
            Vector3 dh = new Vector3(impU.x - aimFinalU.x, 0f, impU.z - aimFinalU.z);
            float miss = dh.magnitude;
            float along = Vector3.Dot(dh, bearing);
            float lateral = Mathf.Sqrt(Mathf.Max(0f, miss * miss - along * along));
            return new BpSimResult
            {
                ImpactPosU = impU,
                ImpactPosM_y = st.PosM.y,
                MissM = miss * MetersPerUnity,
                Time = st.Time,
                AlongErrorM = along * MetersPerUnity,
                LateralErrorM = lateral * MetersPerUnity
            };
        }

        /// <summary>把模型算出的最近/最远界写回弹药参数，覆盖游戏内武器最小/最大射程（输入为 unity 距离）。</summary>
        public static void ApplyRangeToAmmo(BombPhysicsParams p, float minU, float maxU)
        {
            if (p == null || p.Ap == null) return;
            if (minU < 0f) minU = 0f;
            if (maxU < minU) maxU = minU;
            p.Ap._launchRangesInUnity = new Vector2(minU, maxU);
            p.Ap._minLaunchRangeInMiles = minU / 27.559496f;
            p.Ap._maxLaunchRangeInMiles = maxU / 27.559496f;
        }

        /// <summary>按指定投放高度/速度估算该弹型的最近界/最远界（米）。</summary>
        public static void EstimateReferenceRanges(BombPhysicsParams p, float altM, float speedMps, out float minM, out float maxM)
        {
            minM = 0f; maxM = 0f;
            if (p == null) return;
            Vector3 posU = new Vector3(0f, altM, 0f) * UnityPerMeter;
            Vector3 velU = new Vector3(0f, 0f, speedMps) * UnityPerMeter;
            float tol = p.ReleaseToleranceM;
            Func<float, BpSimResult> missAt = dM =>
                Simulate(posU, velU, new Vector3(0f, 0f, dM * UnityPerMeter), Vector3.zero, p, 0f, 900f, 0.2f);
            float capM = 400000f;
            // 找一个允许投放的参考距离
            float pivot = 500f;
            bool found = false;
            for (int i = 0; i < 40 && pivot <= capM; i++)
            {
                if (missAt(pivot).MissM <= tol) { found = true; break; }
                pivot *= 1.45f;
            }
            if (!found) return;
            // 最远界
            float lo = pivot, hi = capM;
            if (missAt(hi).MissM <= tol) lo = hi;
            else
            {
                for (int i = 0; i < 10; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (missAt(mid).MissM <= tol) lo = mid; else hi = mid;
                }
            }
            maxM = lo;
            // 最近界
            if (missAt(0f).MissM <= tol) minM = 0f;
            else
            {
                float lo2 = 0f, hi2 = pivot;
                for (int i = 0; i < 10; i++)
                {
                    float mid = (lo2 + hi2) * 0.5f;
                    if (missAt(mid).MissM <= tol) hi2 = mid; else lo2 = mid;
                }
                minM = hi2;
            }
        }

        /// <summary>计算投放包线（最近界/最远界 + 当前姿态死区）。结果缓存 0.2 秒。</summary>
        public static BpEnvelopeResult EvaluateAircraft(Aircraft aircraft, BombPhysicsParams p, Vector3 aimU, Vector3 targetVelU)
        {
            if (aircraft == null || p == null)
                return new BpEnvelopeResult { Allowed = false, Reason = ReasonDeadZone };
            string key = aircraft.UniqueID + "|" + p.AmmoName + "|" + Mathf.RoundToInt(aimU.x * 0.5f) + "|" + Mathf.RoundToInt(aimU.z * 0.5f);
            double now = GameTime.missionElapsedTime;
            CacheEntry ce;
            if (Cache.TryGetValue(key, out ce) && now - ce.Time < 0.2 && now >= ce.Time)
                return ce.Result;
            if (Cache.Count > 400) Cache.Clear();

            BpEnvelopeResult res = ComputeEnvelope(aircraft, p, aimU, targetVelU);
            Cache[key] = new CacheEntry { Time = now, Result = res };
            return res;
        }

        private static BpEnvelopeResult ComputeEnvelope(Aircraft aircraft, BombPhysicsParams p, Vector3 aimU, Vector3 targetVelU)
        {
            var res = new BpEnvelopeResult();
            try
            {
                Vector3 posU = aircraft.transform.position;
                Vector3 fwd = aircraft.transform.forward;
                float speedK = Mathf.Abs(aircraft._velocityInKnots);
                if (speedK < 30f) speedK = 30f;
                float speedU = speedK * 0.0076554087f;

                Vector3 to = aimU - posU;
                Vector3 toH = new Vector3(to.x, 0f, to.z);
                float distU = toH.magnitude;
                Vector3 bearing = distU > 0.01f ? toH / distU : new Vector3(fwd.x, 0f, fwd.z).normalized;
                if (bearing.sqrMagnitude < 1e-6f) bearing = Vector3.forward;
                res.DistU = distU;
                float distM = distU * MetersPerUnity;
                float tolM = p.ReleaseToleranceM;

                // 几何包线：以“机头已正对目标”的参考速度计算最近/最远界
                Vector3 geoVelU = bearing * speedU;
                Func<float, BpSimResult> missGeoAtM = dM =>
                {
                    Vector3 aimS = posU + bearing * (dM * UnityPerMeter);
                    aimS.y = aimU.y;
                    return Simulate(posU, geoVelU, aimS, targetVelU, p, 0f, 900f, 0.2f);
                };

                // 最远界：二分查找
                float maxCapM = 400000f;
                float maxM = 0f;
                {
                    BpSimResult atCur = missGeoAtM(distM);
                    if (atCur.MissM <= tolM)
                    {
                        float lo = distM;
                        float hi = Mathf.Min(maxCapM, Mathf.Max(distM * 1.5f, distM + 3000f));
                        while (hi < maxCapM && missGeoAtM(hi).MissM <= tolM)
                        {
                            lo = hi;
                            hi = Mathf.Min(maxCapM, hi * 1.6f + 5000f);
                        }
                        if (missGeoAtM(hi).MissM <= tolM) lo = hi;
                        else
                        {
                            for (int i = 0; i < 9; i++)
                            {
                                float mid = (lo + hi) * 0.5f;
                                if (missGeoAtM(mid).MissM <= tolM) lo = mid; else hi = mid;
                            }
                        }
                        maxM = lo;
                    }
                    else
                    {
                        // 当前距离都到不了（可能实际速度方向不对，这里几何沿目标方向仍到不了 → 最远界小于当前）
                        float hi = distM;
                        float lo = 0f;
                        for (int i = 0; i < 10; i++)
                        {
                            float mid = (lo + hi) * 0.5f;
                            if (missGeoAtM(mid).MissM <= tolM) lo = mid; else hi = mid;
                        }
                        maxM = lo;
                    }
                }

                // 最近界：二分查找
                float minM = 0f;
                {
                    Vector3 aimZero = posU; aimZero.y = aimU.y;
                    if (missGeoAtM(0f).MissM <= tolM) minM = 0f;
                    else
                    {
                        float lo = 0f; // miss > tol
                        float hi = Mathf.Max(distM, 50f); // 目标距离处应 <= tol；若不然用 maxM
                        if (missGeoAtM(hi).MissM > tolM) hi = Mathf.Max(maxM, 50f);
                        for (int i = 0; i < 10; i++)
                        {
                            float mid = (lo + hi) * 0.5f;
                            if (missGeoAtM(mid).MissM <= tolM) hi = mid; else lo = mid;
                        }
                        minM = hi;
                    }
                }

                res.MinRangeM = minM;
                res.MaxRangeM = maxM;
                res.MinRangeU = minM * UnityPerMeter;
                res.MaxRangeU = maxM * UnityPerMeter;

                // 当前实际投放状态（飞机速度方向/姿态）预测落点 → 死区判定
                Vector3 curVelU = fwd * speedU;
                BpSimResult cur = Simulate(posU, curVelU, aimU, targetVelU, p, 0f, 900f, 0.12f);
                res.PredictedMissM = cur.MissM;
                res.PredictedTime = cur.Time;

                if (distM < minM - 1f) res.Reason = ReasonTooClose;
                else if (distM > maxM + 1f) res.Reason = ReasonTooFar;
                else if (cur.MissM > tolM) res.Reason = ReasonDeadZone;
                else res.Reason = ReasonOk;
                res.Allowed = res.Reason == ReasonOk;
            }
            catch (Exception e)
            {
                BpLog.Warn("投放包线计算异常: " + e.Message);
                res.Allowed = false;
                res.Reason = ReasonDeadZone;
            }
            return res;
        }
    }
}
