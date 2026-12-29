using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace ModBombPhysicsMod
{
    internal static class BpUtil
    {
        private static readonly Dictionary<int, double> PromptTimes = new Dictionary<int, double>();
        private static MethodInfo _calcGeo;
        private static readonly FieldInfo FDiscarded = AccessTools.Field(typeof(WeaponBase), "_discardedFromLauncher");
        private static readonly FieldInfo FLaunched = AccessTools.Field(typeof(WeaponBase), "_isLaunched");

        public static bool IsDiscarded(Bomb b) { try { return FDiscarded != null && (bool)FDiscarded.GetValue(b); } catch { return false; } }
        public static bool IsLaunched(Bomb b) { try { return FLaunched != null && (bool)FLaunched.GetValue(b); } catch { return false; } }

        public static void UpdateGeo(Bomb bomb)
        {
            try
            {
                if (_calcGeo == null)
                    _calcGeo = AccessTools.Method(typeof(ObjectBase), "CalculateGeoPosition");
                if (_calcGeo != null) _calcGeo.Invoke(bomb, null);
                // 跳过原版 Bomb/WeaponBase.OnFixedUpdate 后，要自己刷新状态面板用的速度/高度/航向属性
                try
                {
                    bomb.Heading.Value = bomb.getHeading();
                    bomb.Velocity.Value = bomb.getVelocityInKnots();
                    bomb.Altitude.Value = bomb.getHeightInFeet();
                }
                catch { /* 忽略 */ }
            }
            catch { /* 忽略 */ }
        }

        public static Vector3 AimForObject(Bomb bomb, ObjectBase obj, out Vector3 targetVelU)
        {
            targetVelU = Vector3.zero;
            if (obj == null || obj.IsDestroyed) return bomb.transform.position;
            try
            {
                targetVelU = obj.UnityVelocityVector;
                if (obj is LandUnit) return obj.transform.TransformPoint(bomb._currentTargetPoint._position);
                return obj.transform.position;
            }
            catch { return bomb.transform.position; }
        }

        public static Vector3 GetAimWorld(Bomb bomb, BombPhysicsParams p, out Vector3 targetVelU)
        {
            targetVelU = Vector3.zero;
            try
            {
                var target = bomb.CurrentIntendedTargetObject;
                if (!p.Mitl && p.ModGuidance != 0)
                {
                    try
                    {
                        var echo = bomb.CurrentStrongestTargetEcho;
                        if (echo != null && echo._objectBase != null && !echo._objectBase.IsDestroyed)
                            target = echo._objectBase;
                    }
                    catch { /* 忽略探测头异常，回退目标 */ }
                }
                if (target != null && !target.IsDestroyed)
                {
                    Vector3 aim;
                    if (target is LandUnit)
                        aim = target.transform.TransformPoint(bomb._currentTargetPoint._position);
                    else
                        aim = target.transform.position;
                    targetVelU = target.UnityVelocityVector;
                    return aim;
                }
                return bomb.AimPointGeoPosition.ToUnity();
            }
            catch
            {
                return bomb.transform.position;
            }
        }

        public static Vector3 GetAlignmentAimWorld(AlignUnitToTarget al)
        {
            if (al == null) return Vector3.zero;
            var target = al._targetObject;
            if (target == null) return al._targetPosition;
            if (target is LandUnit && al._currentTargetPoint._position != Vector3.zero)
                return target.transform.TransformPoint(al._currentTargetPoint._position);
            return target.transform.position;
        }

        public static Vector3 GetHardpointAimWorld(WeaponSystemHardpoint hp)
        {
            try
            {
                var target = hp._targetObject;
                if (target == null) return hp._targetPosition;
                if (target is LandUnit)
                {
                    var baseObj = hp._baseObject;
                    if (baseObj != null && baseObj.Aligning && baseObj._alignmentTasks != null)
                    {
                        for (int i = 0; i < baseObj._alignmentTasks.Count; i++)
                        {
                            var al = baseObj._alignmentTasks[i];
                            if (al != null && al._uid == hp._alignmentUID)
                                return target.transform.TransformPoint(al._currentTargetPoint._position);
                        }
                    }
                    if (hp._currentTargetPoint._position != Vector3.zero)
                        return target.transform.TransformPoint(hp._currentTargetPoint._position);
                }
                return target.transform.position;
            }
            catch { return hp._targetPosition; }
        }

        public static WeaponSystem.EngageState MapState(int reason)
        {
            if (reason == BombFlightModel.ReasonTooFar) return WeaponSystem.EngageState.TargetTooFar;
            if (reason == BombFlightModel.ReasonTooClose) return WeaponSystem.EngageState.TargetTooClose;
            return WeaponSystem.EngageState.TargetIsNotInFiringArcs;
        }

        public static void Prompt(Aircraft aircraft, BombPhysicsParams p, int reason)
        {
            if (aircraft == null || p == null) return;
            try
            {
                if (!aircraft.IsPlayerObject) return;
                double now = GameTime.missionElapsedTime;
                double next;
                int key = aircraft.UniqueID * 7 + reason;
                if (PromptTimes.TryGetValue(key, out next) && now < next) return;
                PromptTimes[key] = now + 2.0;
                string text;
                if (reason == BombFlightModel.ReasonTooFar)
                    text = BpUiText.T("TooFar", "无法投放：超出投放包线（目标过远）", "Cannot release: outside release envelope (target too far)");
                else if (reason == BombFlightModel.ReasonTooClose)
                    text = BpUiText.T("TooClose", "无法投放：超出投放包线（目标过近）", "Cannot release: outside release envelope (target too close)");
                else
                    text = BpUiText.T("DeadZone", "无法投放：姿态/转弯不足，来不及对准目标", "Cannot release: insufficient turn/attitude to reach target");
                var mgv = Globals._mainGameViewModel;
                if (mgv != null) mgv.RaiseAlert(aircraft, text);
            }
            catch { /* 忽略提示异常 */ }
        }
    }

    // ───────── 弹药参数解析 ─────────
    [HarmonyPatch(typeof(AmmunitionParameters), MethodType.Constructor, new[] { typeof(string), typeof(int), typeof(WeaponSystem) })]
    internal static class Patch_AmmunitionParametersCtor
    {
        private static void Postfix(AmmunitionParameters __instance)
        {
            try { BombPhysicsRegistry.ParseAndRegister(__instance); }
            catch (Exception e) { BpLog.Warn("解析 [ModBombPhysics] 失败: " + e.Message); }
        }
    }

    // ───────── 炸弹投放后初始化 ─────────
    [HarmonyPatch]
    internal static class Patch_BombContainerLaunch
    {
        private static MethodBase TargetMethod()
        {
            // Bomb.Container_Launch 在当前版本与 WeaponBase 虚方法同名同参
            return AccessTools.Method(typeof(Bomb), "Container_Launch", new[] { typeof(ObjectBase), typeof(Vector3), typeof(Vector3), typeof(WeaponSystem) });
        }

        private static void Postfix(Bomb __instance, ObjectBase targetObject)
        {
            try
            {
                var p = BombPhysicsRegistry.Get(__instance._ap);
                if (p == null) return;
                var st = BombPhysicsRegistry.Runtime(__instance);
                st.Initialized = true;
                st.SeekerReady = false;
                st.HasMitlAim = false;
                st.HasSeekerMemory = false;
                st.MemPosU = Vector3.zero;
                st.MemVelU = Vector3.zero;
                st.MemTime = 0.0;
                st.MemSource = null;
                st.SeekerEnabled = targetObject != null && !targetObject.IsDestroyed;
                if (p.Mitl)
                {
                    __instance.ConnectionLost.Value = false;
                }
                if (!p.Mitl && p.ModGuidance == 1)
                {
                    try
                    {
                        if (st.SeekerEnabled)
                        {
                            var ls = __instance._seeker as LaserSeeker;
                            if (ls != null)
                            {
                                ls.setCurrentTarget(targetObject);
                                ls.setGuidingSystem();
                            }
                        }
                    }
                    catch (Exception e) { BpLog.Warn(p.AmmoName + ": 初始化激光导引头异常 " + e.Message); }
                }
                else if (!p.Mitl && p.ModGuidance == 2)
                {
                    try { if (st.SeekerEnabled) __instance._seeker?.setActive(true); } catch { /* 忽略 */ }
                }
                BpLog.Info(__instance.getUIDAndName() + " 投放: Type=" + p.Kind + " GlideGR=" + p.GlideRatio.ToString("0.#")
                    + " ModGuidance=" + p.ModGuidance + " MITL=" + p.Mitl
                    + " 高度=" + __instance.transform.position.y.ToString("0.#")
                    + " 速度(kn)=" + __instance._velocityInKnots.ToString("0"));
            }
            catch (Exception e) { BpLog.Warn("Container_Launch 补丁异常: " + e.Message); }
        }
    }

    // ───────── 自定义炸弹物理（接管 Bomb.OnFixedUpdate） ─────────
    // 强制播放飞行特效（尾迹）：mod 接管物理后由 mod 自己生成并挂到弹体上
    internal static class BpEffect
    {
        public static void EnsureInFlight(Bomb b, BombPhysicsParams p)
        {
            try
            {
                if (b == null || b._isInFlightEffectStarted) return;
                var eff = b._ap != null ? b._ap._inFlightEffect : null;
                if (eff == null || !eff._isAvailable || eff._isIgnored) return;
                b._isInFlightEffectStarted = true;
                var go = Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(eff, b.transform));
                if (go == null) return;
                b._inFlightEffect = go;
                go.transform.localPosition = eff._position;
                go.transform.localEulerAngles = eff._localRotation;
                var tr = go.GetComponent<TrailRenderer>();
                if (tr != null) tr.Clear();
                // 根节点没有 ParticleSystem 或粒子不循环时，原版 ParticleAutoDestroy 会提前回收整个特效；
                // 用定时器接管，销毁时由 StopInFlight 停止。
                var pad = go.GetComponent<ParticleAutoDestroy>();
                if (pad != null)
                {
                    bool needTimer = go.GetComponent<ParticleSystem>() == null;
                    if (!needTimer)
                    {
                        try { needTimer = !go.GetComponent<ParticleSystem>().main.loop; } catch { /* 忽略 */ }
                    }
                    if (needTimer) pad.setTimer(600f);
                }
                BpLog.Info("强制播放飞行特效 " + b._ap._ammunitionFileName + " cls=" + eff._effectClassName
                    + " rootPS=" + (go.GetComponent<ParticleSystem>() != null)
                    + " trails=" + go.GetComponentsInChildren<TrailRenderer>(true).Length);
            }
            catch (Exception e) { BpLog.Warn("强制播放飞行特效异常: " + e.Message); }
        }

        // 集束炸弹降到抛撒高度：强制播放散开特效（BoosterEffect，原地爆开+子弹抛撒），并隐藏母弹模型
        public static void EnsureBooster(Bomb b, BombPhysicsParams p)
        {
            try
            {
                if (b == null || b._isBoosterEffectStarted) return;
                var ap = b._ap;
                if (ap == null || ap._subType != Ammunition.Type.Cluster) return;
                float altNow = b.AltitudeOverSurface;
                bool ejectByAlt = altNow < ap._bombletsEjectAltitude;
                bool ejectByDist = false;
                if (!ejectByAlt && p != null && p.ClusterEjectDistM > 0f)
                {
                    try
                    {
                        Vector3 aimU = b.AimPointGeoPosition.ToUnity();
                        Vector3 posU = b.transform.position;
                        float horizU = new Vector2(aimU.x - posU.x, aimU.z - posU.z).magnitude;
                        ejectByDist = horizU <= p.ClusterEjectDistM * BombFlightModel.UnityPerMeter;
                    }
                    catch { /* 忽略 */ }
                }
                if (!ejectByAlt && !ejectByDist) return;
                b._isBoosterEffectStarted = true;
                try { if (b._weaponInstance._mainMesh != null) b._weaponInstance._mainMesh.SetActive(false); } catch { /* 忽略 */ }
                try { if (b._weaponInstance._mainMeshForLaunch != null) b._weaponInstance._mainMeshForLaunch.SetActive(false); } catch { /* 忽略 */ }
                try { if (b._weaponInstance._mainMeshCanister != null) b._weaponInstance._mainMeshCanister.SetActive(false); } catch { /* 忽略 */ }
                var eff = ap._boosterEffect;
                if (eff == null || !eff._isAvailable || eff._isIgnored)
                {
                    // 未配置 BoosterEffect 的集束弹（如 GB-6/GB-6A）用原版默认子母弹抛撒特效兜底
                    try
                    {
                        var res = Singleton<ResourceLoader>.Instance.getGameObjectResource("effects/weapons/emitters/rockeye_release", suppressError: true);
                        if (res != null)
                        {
                            eff = (Effect)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Effect));
                            eff._name = "BoosterEffect";
                            eff._singleEffect = res;
                            eff._effectClassName = "";
                            eff._isAvailable = true;
                            eff._isIgnored = false;
                            eff._position = Vector3.zero;
                            eff._localRotation = Vector3.zero;
                            eff._scale = Vector3.zero;
                        }
                    }
                    catch { /* 忽略 */ }
                }
                if (eff == null || !eff._isAvailable || eff._isIgnored)
                {
                    BpLog.Info("集束抛撒 " + ap._ammunitionFileName + " 高度=" + altNow.ToString("0.#") + " 距准=" + ejectByDist + "（无可用散开特效）");
                    return;
                }
                var go = Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(eff, b.transform));
                if (go == null) return;
                b._boosterEffect = go;
                go.transform.localPosition = eff._position;
                go.transform.localEulerAngles = eff._localRotation;
                var tr = go.GetComponent<TrailRenderer>();
                if (tr != null) tr.Clear();
                var pad = go.GetComponent<ParticleAutoDestroy>();
                if (pad != null)
                {
                    bool needTimer = go.GetComponent<ParticleSystem>() == null;
                    if (!needTimer)
                    {
                        try { needTimer = !go.GetComponent<ParticleSystem>().main.loop; } catch { /* 忽略 */ }
                    }
                    if (needTimer) pad.setTimer(600f);
                }
                BpLog.Info("集束抛撒 " + ap._ammunitionFileName + " 高度=" + altNow.ToString("0.#") + " 距准触发=" + ejectByDist
                    + " 特效=" + (eff._singleEffect != null ? eff._singleEffect.name : eff._effectClassName));
            }
            catch (Exception e) { BpLog.Warn("集束抛撒特效异常: " + e.Message); }
        }

        public static void StopBooster(WeaponBase w)
        {
            try
            {
                var go = w != null ? w._boosterEffect : null;
                if (go == null) return;
                if (go.transform.parent != null && go.transform.parent.tag != "PoolManager")
                    go.transform.SetParent(null);
                var audio = go.GetComponent<AudioSource>();
                if (audio != null) audio.Stop();
                var pss = go.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < pss.Length; i++)
                {
                    try { pss[i].Stop(true, ParticleSystemStopBehavior.StopEmitting); } catch { /* 忽略 */ }
                }
                var pad = go.GetComponent<ParticleAutoDestroy>();
                if (pad != null) pad.setTimer(20f);
                w._boosterEffect = null;
            }
            catch { /* 忽略 */ }
        }

        public static void StopInFlight(WeaponBase w)
        {
            try
            {
                var go = w != null ? w._inFlightEffect : null;
                if (go == null) return;
                if (go.transform.parent != null && go.transform.parent.tag != "PoolManager")
                    go.transform.SetParent(null);
                var audio = go.GetComponent<AudioSource>();
                if (audio != null) audio.Stop();
                var pss = go.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < pss.Length; i++)
                {
                    try { pss[i].Stop(true, ParticleSystemStopBehavior.StopEmitting); } catch { /* 忽略 */ }
                }
                var trs = go.GetComponentsInChildren<TrailRenderer>(true);
                for (int i = 0; i < trs.Length; i++)
                {
                    try { trs[i].emitting = false; } catch { /* 忽略 */ }
                }
                var pad = go.GetComponent<ParticleAutoDestroy>();
                if (pad != null) pad.setTimer(20f);
                w._inFlightEffect = null;
            }
            catch { /* 忽略 */ }
        }
    }

    [HarmonyPatch(typeof(WeaponBase), "destroyObject")]
    internal static class Patch_WeaponDestroyEffect
    {
        private static void Prefix(WeaponBase __instance)
        {
            try
            {
                if (!(__instance is Bomb)) return;
                if (BombPhysicsRegistry.Get(__instance._ap) == null) return;
                BpEffect.StopInFlight(__instance);
                BpEffect.StopBooster(__instance);
            }
            catch { /* 忽略 */ }
        }
    }

    [HarmonyPatch(typeof(Bomb), nameof(Bomb.OnFixedUpdate))]
    internal static class Patch_BombOnFixedUpdate
    {
        private static bool Prefix(Bomb __instance)
        {
            BombPhysicsParams p = null;
            try
            {
                p = BombPhysicsRegistry.Get(__instance._ap);
                if (p == null) return true;
                if (BpUtil.IsDiscarded(__instance)) return true;
                if (!BpUtil.IsLaunched(__instance)) return true;
                if (__instance.IsDestroyed) return false;
                if (__instance._flightStage != WeaponBase.FlightStage.DropFromAircraft && __instance._flightStage != WeaponBase.FlightStage.TerminalApproach)
                    return true;

                if (__instance._externalDestructionNotified)
                {
                    __instance.Destruction(__instance.transform.position, __instance.transform.rotation, null);
                    __instance._flightStage = WeaponBase.FlightStage.Terminated;
                    return false;
                }

                float dt = GameTime.fixedDeltaTime;
                if (dt <= 0f) return false;
                __instance._dt = (float)(GameTime.missionElapsedTime - __instance._launchTime);
                BpEffect.EnsureInFlight(__instance, p);
                BpEffect.EnsureBooster(__instance, p);

                var stDict = BombPhysicsRegistry.Runtime(__instance);
                Vector3 posU = __instance.transform.position;

                if (posU.y >= -0.02f)
                {
                    __instance._lastPos = posU;
                    __instance._newPos = posU;

                    Vector3 aimU;
                    Vector3 tvelU;
                    if (p.Mitl)
                    {
                        bool connected = __instance._launchPlatform != null && !__instance._launchPlatform.IsDestroyed;
                        __instance.ConnectionLost.Value = !connected;
                        if (connected)
                        {
                            aimU = BpUtil.GetAimWorld(__instance, p, out tvelU);
                            stDict.LastMitlAimU = aimU;
                            stDict.HasMitlAim = true;
                        }
                        else if (stDict.HasMitlAim)
                        {
                            aimU = stDict.LastMitlAimU;
                            tvelU = Vector3.zero;
                        }
                        else
                        {
                            aimU = BpUtil.GetAimWorld(__instance, p, out tvelU);
                        }
                    }
                    else
                    {
                        aimU = BpUtil.GetAimWorld(__instance, p, out tvelU);
                    }

                    // 非 MITL 激光/红外：仅在有有效单位目标时启动导引头搜索/记忆；
                    // 地面/海面点攻击（目标为空/已毁且无记忆）直接瞄准地面点，不搜索目标、不绕圈
                    if (!p.Mitl && p.ModGuidance != 0)
                    {
                        try
                        {
                            bool validTarget = stDict.SeekerEnabled
                                && __instance.CurrentIntendedTargetObject != null
                                && !__instance.CurrentIntendedTargetObject.IsDestroyed;

                            if (validTarget)
                            {
                                if (__instance._seeker != null && __instance._dt > __instance._ap._initialFlightPhaseDuration)
                                    __instance._seeker.update();

                                // 目标被外部改掉（如重定目标）时清掉旧记忆
                                if (stDict.HasSeekerMemory && stDict.MemSource != null
                                    && !ReferenceEquals(__instance.CurrentIntendedTargetObject, stDict.MemSource))
                                {
                                    stDict.HasSeekerMemory = false;
                                    stDict.MemSource = null;
                                }

                                ObjectBase echoObj = null;
                                var echo = __instance.CurrentStrongestTargetEcho;
                                if (echo != null && echo._objectBase != null && !echo._objectBase.IsDestroyed)
                                    echoObj = echo._objectBase;

                                if (echoObj != null)
                                {
                                    Vector3 ev;
                                    Vector3 eAim = BpUtil.AimForObject(__instance, echoObj, out ev);
                                    aimU = eAim;
                                    tvelU = ev;
                                    // 记住提前量三要素：位置/速度/时间
                                    stDict.HasSeekerMemory = true;
                                    stDict.MemPosU = eAim;
                                    stDict.MemVelU = ev;
                                    stDict.MemTime = GameTime.missionElapsedTime;
                                    stDict.MemSource = echoObj;
                                }
                                else if (stDict.HasSeekerMemory)
                                {
                                    // 中途失去目标：按最后记录的目标速度外推当前位置，继续用同一速度算提前量
                                    double age = Math.Min(120.0, Math.Max(0.0, GameTime.missionElapsedTime - stDict.MemTime));
                                    aimU = stDict.MemPosU + stDict.MemVelU * (float)age;
                                    tvelU = stDict.MemVelU;
                                }
                            }
                            else if (stDict.HasSeekerMemory)
                            {
                                // 目标中途被毁但已锁定过：保持最后记忆外推
                                double age = Math.Min(120.0, Math.Max(0.0, GameTime.missionElapsedTime - stDict.MemTime));
                                aimU = stDict.MemPosU + stDict.MemVelU * (float)age;
                                tvelU = stDict.MemVelU;
                            }
                            else
                            {
                                // 无单位目标：直接瞄地面/海面瞄准点，不进行导引头搜索
                                aimU = __instance.AimPointGeoPosition.ToUnity();
                                tvelU = Vector3.zero;
                            }
                        }
                        catch { /* 导引头异常时保持瞄准点制导 */ }
                    }

                    var st = new BpSimState
                    {
                        PosM = posU * BombFlightModel.MetersPerUnity,
                        VelM = __instance._velocityVecInUnity * BombFlightModel.MetersPerUnity,
                        Time = 0f
                    };
                    Vector3 aimM = aimU * BombFlightModel.MetersPerUnity;
                    Vector3 tvelM = tvelU * BombFlightModel.MetersPerUnity;
                    BombFlightModel.StepM(ref st, aimM, tvelM, p, dt, __instance._dt);

                    Vector3 newPosU = st.PosM * BombFlightModel.UnityPerMeter;
                    Vector3 newVelU = st.VelM * BombFlightModel.UnityPerMeter;
                    __instance._velocityVecInUnity = newVelU;
                    float vU = newVelU.magnitude;
                    __instance._velocityInUnity = vU;
                    __instance._velocityInKnots = vU / 0.0076554087f;
                    __instance._dropSpeed = Mathf.Max(0f, -newVelU.y);
                    __instance._forwardSpeed = new Vector2(newVelU.x, newVelU.z).magnitude;

                    if (__instance._skipFirstMoveUpdate)
                        __instance._skipFirstMoveUpdate = false;
                    else
                        __instance._newPos = newPosU;

                    __instance.CheckCollision();
                    __instance.transform.position = __instance._newPos;
                    // 撞击海面/地面判定（无单位目标时按瞄准点高程；海面始终 y<=0 自毁）
                    bool hitGround = newPosU.y <= 0f
                        || ((__instance.CurrentIntendedTargetObject == null || __instance.CurrentIntendedTargetObject.IsDestroyed)
                            && !stDict.HasSeekerMemory && newPosU.y <= Mathf.Max(0f, aimU.y) + 0.02f);
                    if (hitGround && __instance._flightStage != WeaponBase.FlightStage.Terminated)
                    {
                        __instance.Destruction(__instance._newPos, __instance.transform.rotation, null, true);
                        __instance._flightStage = WeaponBase.FlightStage.Terminated;
                        return false;
                    }
                    if (newVelU.sqrMagnitude > 0.0001f)
                    {
                        Quaternion lookRot = Quaternion.LookRotation(newVelU.normalized);
                        // 滑翔段按原版 SeaSkimmingNoseUp 方法给弹体拉一个抬头攻角（视觉姿态，不改速度方向）；末段归零
                        float noseUpDeg = 1.0f;
                        try
                        {
                            if (__instance._ap != null && __instance._ap._seaSkimmingNoseUp != 0f)
                                noseUpDeg = __instance._ap._seaSkimmingNoseUp;
                        }
                        catch { /* 忽略 */ }
                        float termDistU = p.TerminalRangeM * BombFlightModel.UnityPerMeter;
                        try
                        {
                            if (__instance._ap != null && __instance._ap._terminalApproachDist > 0.01f && __instance._ap._terminalApproachDist < 100000f)
                                termDistU = __instance._ap._terminalApproachDist;
                        }
                        catch { /* 忽略 */ }
                        float hDistU = new Vector2(aimU.x - posU.x, aimU.z - posU.z).magnitude;
                        bool terminalNow = hDistU <= termDistU || (posU.y - aimU.y) <= 40f * BombFlightModel.UnityPerMeter;
                        Quaternion targetRot = lookRot * Quaternion.Euler(terminalNow ? 0f : -noseUpDeg, 0f, 0f);
                        __instance.transform.rotation = Quaternion.Slerp(
                            __instance.transform.rotation,
                            targetRot,
                            60f * dt);
                    }
                    // 跳过原版 WeaponBase.OnFixedUpdate 后，需要自己关掉挂在上面的默认 TrailRenderer（否则会有一条黑线尾迹）
                    try
                    {
                        var rootTrail = __instance.GetComponent<TrailRenderer>();
                        if (rootTrail != null && rootTrail.enabled && !DM._showWeaponTrails)
                            rootTrail.enabled = false;
                    }
                    catch { /* 忽略 */ }
                    try { __instance.CommandPosition = __instance.AimPointGeoPosition; } catch { /* 忽略 */ }
                    BpUtil.UpdateGeo(__instance);

                    if (__instance._dt <= 1.5f)
                        BpLog.Diag(__instance._ap._ammunitionFileName + " dt=" + __instance._dt.ToString("0.0")
                            + " posY=" + __instance.transform.position.y.ToString("0.#")
                            + " vKn=" + __instance._velocityInKnots.ToString("0")
                            + " distU=" + Vector3.Distance(__instance.transform.position, aimU).ToString("0.#")
                            + " missTol=" + p.ReleaseToleranceM.ToString("0"));
                }
                else
                {
                    if (__instance._flightStage != WeaponBase.FlightStage.Terminated)
                    {
                        __instance.Destruction(__instance.transform.position, __instance.transform.rotation, null, true);
                        __instance._flightStage = WeaponBase.FlightStage.Terminated;
                    }
                }
                return false;
            }
            catch (Exception e)
            {
                BpLog.Warn("炸弹物理前缀异常(" + (p != null ? p.AmmoName : "?") + "): " + e.Message);
                return true;
            }
        }
    }

    // ───────── 投放包线与提示 ─────────
    [HarmonyPatch]
    internal static class Patch_HardpointCheckMaxRange
    {
        private static MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("SeaPower.WeaponSystemHardpoint");
            if (t == null) return null;
            return AccessTools.Method(t, "CheckMaxRange", Type.EmptyTypes);
        }

        private static bool Prefix(WeaponSystemHardpoint __instance, ref bool __result)
        {
            try
            {
                var ammo = __instance._ammoForEngage;
                var p = ammo != null ? BombPhysicsRegistry.Get(ammo._ap) : null;
                if (p == null) return true;
                var aircraft = __instance._baseObject as Aircraft;
                if (aircraft == null) return true;
                var target = __instance._targetObject;
                if (target != null && target.IsDestroyed) return true;

                // 同步右键菜单选择的投放数量（Mod 类炸弹不用挂架预设 SalvoFireAmount），并阻止同一任务派给多个挂架
                string ammoName = ammo._ap._ammunitionFileName;
                int desiredSalvo = BombPhysicsRegistry.GetSalvo(aircraft, ammoName);
                try { __instance._salvoAmounts[ammoName] = desiredSalvo; } catch { /* 忽略 */ }
                var taken = __instance._takenEngageTask;
                if (taken != null && !ReferenceEquals(taken._targetObject, null))
                {
                    try { aircraft.RemoveEngageTask(taken); } catch { /* 忽略 */ }
                }

                Vector3 aim = BpUtil.GetHardpointAimWorld(__instance);
                Vector3 tvel = target != null ? target.UnityVelocityVector : Vector3.zero;
                var env = BombFlightModel.EvaluateAircraft(aircraft, p, aim, tvel);
                if (!env.Allowed)
                {
                    __instance._engageState = BpUtil.MapState(env.Reason);
                    __result = false;
                    return false;
                }
                ObjectBase.EngagementRange calc;
                try
                {
                    calc = aircraft.GetMaxEngagementRanges(target, ammo, false, true, false, __instance._targetPosition);
                }
                catch
                {
                    calc = new ObjectBase.EngagementRange();
                }
                // 原版 ExecuteLaunch 用 _calculatedRange 反推“飞到投放远界还要多久”：
                //   num5 = (水平距离 - min(KinematicRange, SlantToHorizontalRange(SensorRange, Δy))) / _velocityInUnity
                //   _lastLaunchTime = now + num5，随后齐投 while 循环按 (now - _lastLaunchTime) 补投。
                // 之前把三项射程灌成“远界+300”，num5 变成几十秒的负数 → while 一次把整个 salvo 全部投出，
                // 不遵守原版投放间隔。这里改为 KinematicRange = 当前水平距离 + 1.5×投放间隔位移，
                // 使 num5 ≈ -1.5×dropInterval：首轮只投 1 枚，后续交给原版 CheckFiringConstraints 的
                // _bombDropInterval(0.2s) 门控 + dropInterval(0.34/速度) 间距逐枚投放。
                float flatDist = aircraft.transform.position.FlatDistance(__instance._targetPosition);
                float dropInterval = 0.09f;
                try { dropInterval = Bomb.GetDropInterval(aircraft, __instance._targetPosition, 0.34017825f, ammo._ap); } catch { /* 忽略 */ }
                if (dropInterval < 0.001f) dropInterval = 0.001f;
                float velU = Mathf.Max(0.01f, aircraft._velocityInUnity);
                float releaseRange = flatDist + dropInterval * velU * 1.5f;
                float altSep = aircraft.transform.position.y - Mathf.Max(__instance._targetPosition.y, 0f);
                calc.KinematicRange = releaseRange;
                // 保证 SlantToHorizontalRange(SensorRange, Δy) >= KinematicRange，num4 取 KinematicRange
                calc.SensorRange = Mathf.Sqrt(releaseRange * releaseRange + altSep * altSep) + 1f;
                calc.TerrainRange = float.MaxValue;
                __instance._calculatedRange = calc;
                if (taken != null)
                    taken.MaxRange = Mathf.Max(env.MaxRangeU, env.DistU);
                __instance._sensorPreLaunchAligned = true;
                if (!__instance.openSystem())
                {
                    __instance._engageState = WeaponSystem.EngageState.OpeningSystem;
                    __result = false;
                    return false;
                }
                __result = true;
                return false;
            }
            catch (Exception e)
            {
                BpLog.Warn("CheckMaxRange 补丁异常: " + e.Message);
                return true;
            }
        }
    }

    [HarmonyPatch]
    internal static class Patch_HardpointCheckFiringConstraints
    {
        public const double DropIntervalSeconds = 1.0;
        private static readonly Dictionary<int, double> LastDropTime = new Dictionary<int, double>();

        private static MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("SeaPower.WeaponSystemHardpoint");
            if (t == null) return null;
            return AccessTools.Method(t, "CheckFiringConstraints", new[] { typeof(Vector3).MakeByRefType() });
        }

        private static bool Prefix(WeaponSystemHardpoint __instance, ref bool __result)
        {
            try
            {
                var ammo = __instance._ammoForEngage;
                var p = ammo != null ? BombPhysicsRegistry.Get(ammo._ap) : null;
                if (p == null) return true;
                var aircraft = __instance._baseObject as Aircraft;
                if (aircraft == null) return true;
                var target = __instance._targetObject;
                if (target != null && target.IsDestroyed) return true;
                Vector3 aim = BpUtil.GetHardpointAimWorld(__instance);
                Vector3 tvel = target != null ? target.UnityVelocityVector : Vector3.zero;
                var env = BombFlightModel.EvaluateAircraft(aircraft, p, aim, tvel);
                if (!env.Allowed)
                {
                    __instance._engageState = BpUtil.MapState(env.Reason);
                    __result = false;
                    return false;
                }
                // 逐枚投放间隔：同一挂架两枚炸弹之间至少 1 秒
                int hpId = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(__instance);
                double now = GameTime.missionElapsedTime;
                double lastDrop;
                if (LastDropTime.TryGetValue(hpId, out lastDrop) && now - lastDrop < DropIntervalSeconds)
                {
                    __instance._engageState = WeaponSystem.EngageState.FirerateDelay;
                    __result = false;
                    return false;
                }
                LastDropTime[hpId] = now;
                return true;
            }
            catch (Exception e)
            {
                BpLog.Warn("CheckFiringConstraints 补丁异常: " + e.Message);
                return true;
            }
        }
    }

    // 原版 ExecuteLaunch 的 while 循环会按 dropInterval 追补多枚（_lastLaunchTime 停留在过去时会一口气投完）。
    // 齐投第 2 枚起，把 _lastLaunchTime 钳到"当前现在 - 1.5×dropInterval"，保证每次进入只投 1 枚；
    // 相邻两枚之间的 1 秒间隔由 CheckFiringConstraints 里的 LastDropTime 门控负责。
    [HarmonyPatch]
    internal static class Patch_HardpointExecuteLaunch
    {
        private static FieldInfo _fShot;

        private static MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("SeaPower.WeaponSystemHardpoint");
            if (t == null) return null;
            _fShot = AccessTools.Field(t, "_currentShotInSalvo");
            return AccessTools.Method(t, "ExecuteLaunch", new[] { typeof(Vector3) });
        }

        private static void Prefix(WeaponSystemHardpoint __instance)
        {
            try
            {
                var ammo = __instance._ammoForEngage;
                var p = ammo != null ? BombPhysicsRegistry.Get(ammo._ap) : null;
                if (p == null) return;
                int shot = _fShot != null ? (int)_fShot.GetValue(__instance) : 0;
                if (shot <= 0) return;
                float di = 0.09f;
                try { di = Bomb.GetDropInterval(__instance._baseObject, __instance._targetPosition, 0.34017825f, ammo._ap); } catch { /* 忽略 */ }
                if (di < 0.001f) di = 0.001f;
                __instance._lastLaunchTime = GameTime.missionElapsedTime - 1.5 * di;
            }
            catch (Exception e) { BpLog.Warn("ExecuteLaunch 补丁异常: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(AircraftStates.EngageSurfaceContact), "isInsideLaunchRange")]
    internal static class Patch_EngageInsideLaunchRange
    {
        private static bool Prefix(AircraftStates.EngageSurfaceContact __instance, ref bool __result)
        {
            try
            {
                var al = __instance.currentAlignment;
                var p = al != null ? BombPhysicsRegistry.Get(al._ap) : null;
                if (p == null) return true;
                var aircraft = __instance._aircraft;
                if (aircraft == null) return true;
                var target = al._targetObject;
                Vector3 aim = BpUtil.GetAlignmentAimWorld(al);
                Vector3 tvel = target != null ? target.UnityVelocityVector : Vector3.zero;
                var env = BombFlightModel.EvaluateAircraft(aircraft, p, aim, tvel);
                __result = env.Allowed;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(AircraftStates.EngageSurfaceContact), "isInsideMinRange")]
    internal static class Patch_EngageInsideMinRange
    {
        private static bool Prefix(AircraftStates.EngageSurfaceContact __instance, ref bool __result)
        {
            try
            {
                var al = __instance.currentAlignment;
                var p = al != null ? BombPhysicsRegistry.Get(al._ap) : null;
                if (p == null) return true;
                var aircraft = __instance._aircraft;
                if (aircraft == null) return true;
                var target = al._targetObject;
                Vector3 aim = BpUtil.GetAlignmentAimWorld(al);
                Vector3 tvel = target != null ? target.UnityVelocityVector : Vector3.zero;
                var env = BombFlightModel.EvaluateAircraft(aircraft, p, aim, tvel);
                __result = env.Reason == BombFlightModel.ReasonTooClose;
                return false;
            }
            catch { return true; }
        }
    }

    // ───────── MITL：沿用之前自定义的飞行中重定目标能力 ─────────
    [HarmonyPatch(typeof(WeaponBase), nameof(WeaponBase.CanRetargetTo))]
    internal static class Patch_CanRetargetTo
    {
        private static bool Prefix(WeaponBase __instance, ObjectBase possibleTarget, ref bool __result)
        {
            try
            {
                if (!(__instance is Bomb)) return true;
                var p = BombPhysicsRegistry.Get(__instance._ap);
                if (p == null || !p.Mitl) return true;
                bool ok = possibleTarget != null && possibleTarget != __instance && !possibleTarget.IsDestroyed
                    && !possibleTarget.isSubmerged() && __instance.DoesAmmoMatchTarget(possibleTarget);
                __result = ok;
                return false;
            }
            catch { return true; }
        }
    }

    // ───────── Mod 炸弹选中后底部 UI：“连接至 <投放单位>”（原版 ObjectBombControlViewModel 文案） ─────────
    [HarmonyPatch]
    internal static class Patch_BombControlBottomUi
    {
        private static Type _type;
        private static PropertyInfo _prop;

        private static MethodBase TargetMethod()
        {
            _type = AccessTools.TypeByName("SeapowerUI.ViewModels.ObjectBombControlViewModel");
            if (_type == null) return null;
            _prop = _type.GetProperty("ObjectState", BindingFlags.Public | BindingFlags.Instance);
            return AccessTools.Method(_type, "GetState", new[] { typeof(Bomb), typeof(SensorSystemLaserDesignator) });
        }

        private static bool Prefix(SeapowerUI.ViewModels.ObjectBombControlViewModel __instance, Bomb objectBase)
        {
            try
            {
                if (objectBase == null || _prop == null) return true;
                var p = BombPhysicsRegistry.Get(objectBase._ap);
                if (p == null || !p.Mitl) return true;
                var lh = Singleton<LanguageResourceHandler>.Instance;
                string state;
                if (objectBase.ConnectionLost.Value || objectBase.ConnectionLostForever.Value)
                {
                    string text = lh.getText("BottomRow", "Status_ConnectionLost");
                    string parent = objectBase._launchPlatform != null ? objectBase._launchPlatform.getName() : "Other side";
                    text = text.Replace("${ParentName}", parent).Replace("${Timer}", "");
                    state = text + "<LineBreak/>" + lh.getText("BottomRow", "Status_NoTargetInfo");
                }
                else
                {
                    string text = lh.getText("BottomRow", "Status_Datalink");
                    string parent = objectBase._launchPlatform != null ? objectBase._launchPlatform.getName() : "Nibiru";
                    text = text.Replace("${ParentName}", parent);
                    string newValue = lh.getText("BottomRow", "Status_NoTarget");
                    ObjectBase obj = null;
                    try
                    {
                        var echo = objectBase.CurrentStrongestTargetEcho;
                        if (echo != null) obj = echo._objectBase;
                    }
                    catch { /* 忽略 */ }
                    if (obj == null) obj = objectBase.CurrentIntendedTargetObject;
                    if (obj != null)
                    {
                        int id = obj.GetMapContactID();
                        if (id > 0)
                        {
                            newValue = id.ToString();
                            text = text + "<LineBreak/>" + lh.getText("BottomRow", "Status_Target");
                        }
                        else newValue = lh.getText("BottomRow", "Status_NoTargetInfo");
                    }
                    state = text.Replace("${TrackId}", newValue);
                }
                _prop.SetValue(__instance, state);
                return false;
            }
            catch { return true; }
        }
    }

    // ───────── 战术地图最大射程红圈（指向空地分支直接调 GetKinematicRange） ─────────
    [HarmonyPatch]
    internal static class Patch_GetKinematicRange
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(ObjectBase), "GetKinematicRange", new[]
            {
                typeof(ObjectBase), typeof(Ammunition), typeof(Vector3), typeof(bool), typeof(float)
            });
        }

        private static void Postfix(ObjectBase __instance, ObjectBase targetObject, Ammunition ammo, Vector3 firePos,
                                    ref MissileSimulator.KinematicRangeResult __result)
        {
            try
            {
                var aircraft = __instance as Aircraft;
                if (aircraft == null || ammo == null) return;
                var p = BombPhysicsRegistry.Get(ammo._ap);
                if (p == null) return;
                Vector3 aim;
                Vector3 tvel = Vector3.zero;
                if (targetObject != null && !targetObject.IsDestroyed)
                {
                    aim = targetObject.transform.position;
                    tvel = targetObject.UnityVelocityVector;
                }
                else
                {
                    aim = firePos;
                }
                var env = BombFlightModel.EvaluateAircraft(aircraft, p, aim, tvel);
                if (env.MaxRangeU > 1f)
                {
                    __result.MaxRange = env.MaxRangeU;
                    __result.InterceptTime = Mathf.Max(__result.InterceptTime, env.PredictedTime);
                    __result.DistPercent = 0f;
                }
            }
            catch (Exception e)
            {
                BpLog.Warn("GetKinematicRange 补丁异常: " + e.Message);
            }
        }
    }

    // ───────── 战术地图最大射程红圈：对 Mod 类炸弹用我们的包线最远界（AttackingState 每 0.2s 取 GetMaxEngagementRanges） ─────────
    [HarmonyPatch]
    internal static class Patch_GetMaxEngagementRanges
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(ObjectBase), "GetMaxEngagementRanges", new[]
            {
                typeof(ObjectBase), typeof(Ammunition), typeof(bool), typeof(bool), typeof(bool), typeof(Vector3?)
            });
        }

        private static void Postfix(ObjectBase __instance, ObjectBase targetObject, Ammunition ammo,
                                    Vector3? bearingFirePos, ref ObjectBase.EngagementRange __result)
        {
            try
            {
                var aircraft = __instance as Aircraft;
                if (aircraft == null || ammo == null) return;
                var p = BombPhysicsRegistry.Get(ammo._ap);
                if (p == null) return;
                Vector3 aim;
                Vector3 tvel = Vector3.zero;
                if (targetObject != null && !targetObject.IsDestroyed)
                {
                    aim = targetObject.transform.position;
                    tvel = targetObject.UnityVelocityVector;
                }
                else if (bearingFirePos.HasValue)
                {
                    aim = bearingFirePos.Value;
                }
                else
                {
                    Vector3 fwd = aircraft.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
                    fwd.Normalize();
                    aim = aircraft.transform.position + fwd * 1000f;
                    aim.y = 0f;
                }
                var env = BombFlightModel.EvaluateAircraft(aircraft, p, aim, tvel);
                if (env.MaxRangeU > 1f)
                {
                    __result.KinematicRange = env.MaxRangeU;
                    // 防止 SensorRange/TerrainRange 把红圈再钳小
                    __result.SensorRange = Mathf.Max(__result.SensorRange, env.MaxRangeU * 1.5f + 200f);
                    __result.TerrainRange = Mathf.Max(__result.TerrainRange, env.MaxRangeU);
                }
            }
            catch (Exception e)
            {
                BpLog.Warn("GetMaxEngagementRanges 补丁异常: " + e.Message);
            }
        }
    }

    // ───────── Mod 类炸弹对原版表现为“无制导武器”：不触发载机 Guiding 状态、不走激光/红外门控 ─────────
    [HarmonyPatch]
    internal static class Patch_GuidanceTypeForTarget
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(AmmunitionParameters), "GuidanceTypeForTarget", new[] { typeof(ObjectBase) });
        }

        private static bool Prefix(AmmunitionParameters __instance, ref AmmunitionParameters.GuidanceType __result)
        {
            try
            {
                if (__instance == null || BombPhysicsRegistry.Get(__instance) == null) return true;
                __result = AmmunitionParameters.GuidanceType.None;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch]
    internal static class Patch_GuidanceTypeForTargetType
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(AmmunitionParameters), "GuidanceTypeForTargetType", new[] { typeof(ObjectBase.ObjectType) });
        }

        private static bool Prefix(AmmunitionParameters __instance, ref AmmunitionParameters.GuidanceType __result)
        {
            try
            {
                if (__instance == null || BombPhysicsRegistry.Get(__instance) == null) return true;
                __result = AmmunitionParameters.GuidanceType.None;
                return false;
            }
            catch { return true; }
        }
    }

    // ───────── Mod 类炸弹允许点击地面/地图点攻击（不强制指定单位目标） ─────────
    [HarmonyPatch]
    internal static class Patch_DoesEngageRequiresTarget
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(ObjectBase), "DoesEngageRequiresTarget", new[] { typeof(AmmunitionParameters) });
        }

        private static bool Prefix(AmmunitionParameters ap, ref bool __result)
        {
            try
            {
                if (ap == null || BombPhysicsRegistry.Get(ap) == null) return true;
                __result = false;
                return false;
            }
            catch { return true; }
        }
    }

    // ───────── 右键武器菜单：Mod 类炸弹用导弹式投放数量选择 ─────────
    [HarmonyPatch]
    internal static class Patch_WeaponEntrySalvoCommands
    {
        private static readonly MethodInfo TryStartMethod =
            AccessTools.Method(AccessTools.TypeByName("SeapowerUI.ViewModels.AttackingState"), "TryStart",
                new[] { typeof(InteractionStateManager), typeof(ObjectBase), typeof(string), typeof(int), typeof(bool) });

        private static MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("SeapowerUI.ViewModels.WeaponEntry");
            if (t == null) return null;
            return AccessTools.Method(t, "GetSalvoCommands", new[]
            {
                typeof(ObjectBase), typeof(AmmunitionParameters), typeof(UniRx.ReactiveProperty<string>), typeof(bool)
            });
        }

        private static void InvokeTryStart(ObjectBase obj, string ammo, int salvo, bool waypointEdit)
        {
            try
            {
                var mgv = Globals._mainGameViewModel;
                if (mgv == null || mgv.StateManager == null || TryStartMethod == null) return;
                TryStartMethod.Invoke(null, new object[] { mgv.StateManager, obj, ammo, salvo, waypointEdit });
            }
            catch (Exception e) { BpLog.Warn("TryStart 调用失败: " + e.Message); }
        }

        private static bool Prefix(ObjectBase obj, AmmunitionParameters ap, UniRx.ReactiveProperty<string> modeProperty,
                                   bool isWaypointEdit, ref TrulyObservableCollection<ContextMenuItem> __result)
        {
            try
            {
                if (ap == null || obj == null || isWaypointEdit) return true;
                if (BombPhysicsRegistry.Get(ap) == null) return true;
                var items = new TrulyObservableCollection<ContextMenuItem>();
                string ammo = ap._ammunitionFileName;
                var lh = Singleton<LanguageResourceHandler>.Instance;
                items.Add(new ContextMenuItem(lh.getText("ContextMenu", "SingleShot"), null, new DelegateCommand(delegate
                {
                    InvokeTryStart(obj, ammo, -1, isWaypointEdit);
                })));
                int[] counts = { 2, 4, 8, 16, 20 };
                for (int i = 0; i < counts.Length; i++)
                {
                    int count = counts[i];
                    string label = lh.getText("ContextMenu", "SalvoFire").Replace("${salvoSize}", count.ToString());
                    items.Add(new ContextMenuItem(label, null, new DelegateCommand(delegate
                    {
                        InvokeTryStart(obj, ammo, count, isWaypointEdit);
                    })));
                }
                __result = items;
                return false;
            }
            catch (Exception e)
            {
                BpLog.Warn("投放数量菜单补丁异常: " + e.Message);
                return true;
            }
        }
    }

    // ───────── 记录攻击任务的投放数量（供挂架执行时使用） ─────────
    [HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.InsertEngageTask))]
    internal static class Patch_InsertEngageTask
    {
        private static void Postfix(ObjectBase __instance, string ammoId, int shotsToFire, EngageTask __result)
        {
            try
            {
                if (__result == null || __result._ammunition == null || __result._ammunition._ap == null) return;
                if (BombPhysicsRegistry.Get(__result._ammunition._ap) == null) return;
                BombPhysicsRegistry.SetSalvo(__instance, ammoId, shotsToFire);
            }
            catch { /* 忽略 */ }
        }
    }

    [HarmonyPatch(typeof(WeaponBase), nameof(WeaponBase.RetargetWeaponToGeoPosition))]
    internal static class Patch_RetargetToGeoPosition
    {
        private static bool Prefix(WeaponBase __instance, GeoPosition targetGeoPosition)
        {
            try
            {
                if (!(__instance is Bomb)) return true;
                var p = BombPhysicsRegistry.Get(__instance._ap);
                if (p == null || !p.Mitl) return true;
                __instance.CurrentIntendedTargetObject = null;
                targetGeoPosition._height = __instance.AimPointGeoPosition._height;
                __instance.AimPointGeoPosition = targetGeoPosition;
                __instance.InitialTargetGeoPosition = targetGeoPosition;
                __instance.ConnectionLost.Value = __instance._launchPlatform != null && !__instance._launchPlatform.IsDestroyed;
                var st = BombPhysicsRegistry.Runtime(__instance);
                if (st != null) st.HasMitlAim = false;
                BpLog.Info(__instance.getUIDAndName() + " MITL 改变瞄准点");
                return false;
            }
            catch { return true; }
        }
    }

}
