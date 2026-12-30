using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using AnchorChain;
using BepInEx.Logging;
using HarmonyLib;
using PlanAcShared;
using SeaPower;
using UnityEngine;

namespace SecondThrustMod
{
    [ACPlugin("io.github.yourname.second-thrust", "Second Thrust", "1.0.0", null, null)]
    public class SecondThrustMod : IAnchorChainMod
    {
        private static Harmony _harmony;

        public static SecondThrustMod Instance { get; private set; }

        public void TriggerEntryPoint()
        {
            Instance = this;
            SecondThrustDebug.Init();
            _harmony = new Harmony("io.github.yourname.second-thrust");
            Type type = AccessTools.TypeByName("SeaPower.MissileSimulator") ?? typeof(Missile);
            MethodInfo methodInfo = AccessTools.Method(type, "CalculateThrustOverTime", new Type[4]
            {
                typeof(AmmunitionParameters),
                typeof(bool),
                typeof(float),
                typeof(float)
            });
            SecondThrustDebug.Diag("CalculateThrustOverTime -> type=" + type?.FullName + ", method=" + ((methodInfo != null) ? (methodInfo.DeclaringType?.Name + "." + methodInfo.Name) : "NULL"));
            if (methodInfo != null)
            {
                _harmony.Patch(methodInfo, null, new HarmonyMethod(typeof(KillOfficialSustainerPatch), "Postfix"));
            }
            _harmony.PatchAll();
            SecondThrustDebug.Diag("PatchAll done");
        }
    }

    internal static class SecondThrustDebug
    {
        private static string FilePath;

        private static readonly object Sync = new object();

        private static readonly HashSet<string> Once = new HashSet<string>();

        private static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("SecondThrust");

        public static bool Enabled { get; private set; }

        public static void Init()
        {
            try
            {
                string directoryName = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string text = Path.Combine(directoryName ?? "", "debug.ini");
                Enabled = File.Exists(text) && File.ReadAllText(text).IndexOf("Enabled=1", StringComparison.OrdinalIgnoreCase) >= 0;
                if (Enabled)
                {
                    FilePath = Path.Combine(directoryName ?? "", "SecondThrust_debug.log");
                    File.WriteAllText(FilePath, "=== SecondThrust debug " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===\n");
                    Log.LogInfo("Debug logging ON -> " + FilePath);
                }
                else
                {
                    Log.LogInfo("Debug logging OFF (create " + text + " with 'Enabled=1' to enable)");
                }
            }
            catch (Exception ex)
            {
                Log.LogError("SecondThrustDebug.Init: " + ex);
            }
        }

        public static void Key(string msg)
        {
            if (Enabled)
            {
                Log.LogInfo(msg);
                Write(msg);
            }
        }

        public static void Diag(string msg)
        {
            if (Enabled)
            {
                Log.LogInfo(msg);
            }
        }

        public static void Trace(string msg)
        {
            Write(msg);
        }

        public static void TraceOnce(string msg)
        {
            if (!Enabled)
            {
                return;
            }
            lock (Sync)
            {
                if (!Once.Add(msg))
                {
                    return;
                }
            }
            Write(msg);
        }

        private static void Write(string msg)
        {
            if (!Enabled || string.IsNullOrEmpty(FilePath))
            {
                return;
            }
            try
            {
                lock (Sync)
                {
                    File.AppendAllText(FilePath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
                }
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// 0.8.3 之后 GameTime.time 被删、WeaponBase._boosterEffectStartTime 变成 double。
    /// 这里用反射自适应两种版本：float → (GameTime.time, float 起始时刻)，double → (missionElapsedTime, double 起始时刻)。
    /// </summary>
    /// <summary>
    /// 0.9.0 兼容：游戏删除了 `Utils.openIniFile(string fullPath, bool, bool, bool)`，
    /// 只保留 `openIniFile(string rootPath, string name, bool, bool)`（内部 Path.Join，绝对目录同样可用）。
    /// </summary>
    internal static class SecondThrustIni
    {
        internal static IniHandler Open(string fullPath, bool logErrors = false, bool useCaching = false)
        {
            if (string.IsNullOrEmpty(fullPath)) return null;
            string dir = Path.GetDirectoryName(fullPath);
            string name = Path.GetFileName(fullPath);
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name)) return null;
            return Utils.openIniFile(dir, name, logErrors, useCaching);
        }
    }

    internal static class SecondThrustCompat
    {
        private static readonly Func<WeaponBase, float> GetBoosterStartTimeFn;

        private static readonly Func<float> CurrentTimeFn;

        public static float CurrentTime => CurrentTimeFn();

        static SecondThrustCompat()
        {
            FieldInfo fieldInfo = AccessTools.Field(typeof(WeaponBase), "_boosterEffectStartTime") ?? throw new InvalidOperationException("SecondThrust: field WeaponBase._boosterEffectStartTime not found");
            bool flag = fieldInfo.FieldType == typeof(float);
            ParameterExpression parameterExpression = Expression.Parameter(typeof(WeaponBase), "wb");
            Expression expression = Expression.Field(parameterExpression, fieldInfo);
            if (!flag)
            {
                expression = Expression.Convert(expression, typeof(float));
            }
            GetBoosterStartTimeFn = Expression.Lambda<Func<WeaponBase, float>>(expression, new ParameterExpression[1] { parameterExpression }).Compile();
            Expression expression2 = Expression.Call(AccessTools.PropertyGetter(typeof(GameTime), flag ? "time" : "missionElapsedTime") ?? throw new InvalidOperationException("SecondThrust: GameTime time getter not found"));
            if (!flag)
            {
                expression2 = Expression.Convert(expression2, typeof(float));
            }
            CurrentTimeFn = Expression.Lambda<Func<float>>(expression2, Array.Empty<ParameterExpression>()).Compile();
            SecondThrustDebug.Diag("SecondThrustCompat: mode=" + (flag ? "release (GameTime.time, float start)" : "test (missionElapsedTime, double start)"));
        }

        public static float GetBoosterStartTime(WeaponBase missile)
        {
            return GetBoosterStartTimeFn(missile);
        }
    }

    internal sealed class SecondThrustConfig
    {
        public float SpeedThreshold;

        public bool HasStage;

        public WeaponBase.FlightStage Stage;

        public float StageOffset;

        public Effect Effect;

        public bool DefaultImmediate;
    }

    internal sealed class SecondThrustState
    {
        public SecondThrustConfig Config;

        public bool Triggered;

        public float TriggerTime;

        public bool StageEntered;

        public float StageEnterTime;

        /// <summary>第二段点火特效实例。原版靠 UpdateFlightEffects 到点主动 Stop，
        /// 我们是额外 spawn 的，没人管它，所以必须自己持有引用并在燃烧结束时停掉。</summary>
        public GameObject EffectInstance;
    }

    internal static class SecondThrustConfigs
    {
        public static readonly ConditionalWeakTable<AmmunitionParameters, SecondThrustConfig> Table = new ConditionalWeakTable<AmmunitionParameters, SecondThrustConfig>();
    }

    internal static class SecondThrustContext
    {
        [ThreadStatic]
        public static bool InFlight;

        /// <summary>
        /// **正在算"这一架"导弹的移动**（`Missile.PerformMoveForward` 的 Prefix 里设、Postfix 里清）。
        /// 原版算续航推力（`CalculateThrustOverTime`）是在这段里被调的，所以这个指针能代表"当前这架"，
        /// 让"掐续航"那个补丁能**按机**判断（见 `KillOfficialSustainerPatch`）。
        /// </summary>
        [ThreadStatic]
        public static Missile Current;
    }

    /// <summary>
    /// 把原版自己的续航段推力清零（改由 SecondThrustPatch 在条件触发时施加）。
    /// </summary>
    internal static class KillOfficialSustainerPatch
    {
        public static void Postfix([HarmonyArgument(0)] AmmunitionParameters ap, [HarmonyArgument(2)] float timeSinceLaunch, ref float __result)
        {
            if (!PlanAcGate.IsEnabled(PlanAcGate.SecondThrust)) return;
            if (!SecondThrustContext.InFlight)
            {
                if (SecondThrustDebug.Enabled)
                {
                    SecondThrustDebug.TraceOnce("sustain-guard skip: not in flight (simulation), file=" + ap?._ammunitionFileName);
                }
            }
            else
            {
                if (ap == null || ap._sustainerBurnAcceleration <= 0f || !(timeSinceLaunch >= ap._accelerationTime))
                {
                    return;
                }
                // ★ **配了 `SecondThrustTime` 的弹药：原版续航一律阻断**（用户 2026-10-19：
                //   "没有阻断原版的第二时间推力"）。第二段时间完全由本 mod 的触发条件决定；
                //   以前只在"mod 正在烧"时才掐，导致触发窗口之外原版续航一直白给推力。
                //   "卡在空中"的问题已由下面 Postfix 的**助推期速度条件记忆**解决：
                //   助推段里只要满足过速度阈值，助推结束就会立刻触发。
                if (SecondThrustPatch.GetConfig(ap).DefaultImmediate)
                {
                    if (SecondThrustDebug.Enabled)
                    {
                        SecondThrustDebug.TraceOnce("sustain kept (vanilla, no config): file=" + ap._ammunitionFileName);
                    }
                    return;
                }
                __result = 0f;
                if (SecondThrustDebug.Enabled)
                {
                    SecondThrustDebug.Trace($"SUSTAIN-KILLED: file={ap._ammunitionFileName}, tsl={timeSinceLaunch:F2}, accTime={ap._accelerationTime:F2}");
                }
            }
        }
    }

    [HarmonyPatch(typeof(Missile), "PerformMoveForward", new Type[] { typeof(Vector3) })]
    internal static class SecondThrustPatch
    {
        private const float Gravity = 9.81f;

        private const float MsToKnots = 1.94384f;

        private const float ThrustFactor = 1.2f;

        private static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("SecondThrust");

        private static readonly ConditionalWeakTable<Missile, SecondThrustState> States = new ConditionalWeakTable<Missile, SecondThrustState>();

        [HarmonyPrefix]
        private static void Prefix(Missile __instance)
        {
            SecondThrustContext.InFlight = true;
            SecondThrustContext.Current = __instance;      // 让"掐续航"那个补丁知道现在算的是哪一架
        }

        [HarmonyPostfix]
        private static void Postfix(Missile __instance)
        {
            SecondThrustContext.InFlight = false;
            SecondThrustContext.Current = null;
            if (!PlanAcGate.IsEnabled(PlanAcGate.SecondThrust)) return;
            AmmunitionParameters ap = __instance._ap;
            if (ap == null)
            {
                SecondThrustDebug.TraceOnce($"[id={__instance.GetInstanceID()}] skip: _ap null");
                return;
            }
            if (ap._sustainerBurnAcceleration <= 0f || ap._sustainerBurnTime <= 0f)
            {
                SecondThrustDebug.TraceOnce($"skip: no sustainer acc={ap._sustainerBurnAcceleration} t={ap._sustainerBurnTime} file={ap._ammunitionFileName}");
                return;
            }
            SecondThrustState state = States.GetOrCreateValue(__instance);
            SecondThrustConfig config = state.Config;
            if (config == null)
            {
                config = (state.Config = GetConfig(ap));
                if (SecondThrustDebug.Enabled)
                {
                    SecondThrustDebug.Trace($"[id={__instance.GetInstanceID()}] config attached file={ap._ammunitionFileName} DefaultImmediate={config.DefaultImmediate} Speed={config.SpeedThreshold} Stage={(config.HasStage ? (config.Stage.ToString() + "+" + config.StageOffset) : "-")} Effect={config.Effect != null}");
                }
            }
            if (config.DefaultImmediate)
            {
                if (SecondThrustDebug.Enabled)
                {
                    SecondThrustDebug.TraceOnce($"[id={__instance.GetInstanceID()}] skip (vanilla, no SecondThrustTime): file={ap._ammunitionFileName}");
                }
                return;
            }
            float currentTime = SecondThrustCompat.CurrentTime;
            if (SecondThrustCompat.GetBoosterStartTime(__instance) <= 0f)
            {
                if (SecondThrustDebug.Enabled)
                {
                    SecondThrustDebug.Trace($"[id={__instance.GetInstanceID()}] wait: boosterEffectStartTime<=0 file={ap._ammunitionFileName}");
                }
                return;
            }
            // ★ 速度阈值只在助推结束后判断。助推刚开始时 v 必然低于阈值（起飞速度低），
            //   若在助推段记 "曾经满足过"，会让所有导弹在助推结束瞬间（v 仍很高）误触发；
            //   正确语义是等导弹速度衰减到阈值以下再点火。
            float timeSinceLaunch = currentTime - SecondThrustCompat.GetBoosterStartTime(__instance);
            if (timeSinceLaunch < ap._accelerationTime)
            {
                if (SecondThrustDebug.Enabled)
                {
                    SecondThrustDebug.Trace($"[id={__instance.GetInstanceID()}] boost: tsl={timeSinceLaunch:F2}/{ap._accelerationTime:F2} v={__instance._velocityInKnots:F0} stage={__instance.getFlightStage()}");
                }
                return;
            }
            float added = 0f;
            if (!state.Triggered)
            {
                bool trigger;
                string reason;
                if (config.DefaultImmediate)
                {
                    trigger = true;
                    reason = "immediate";
                }
                else
                {
                    bool bySpeed = config.SpeedThreshold > 0f
                        && __instance._velocityInKnots < config.SpeedThreshold;
                    bool byStage = false;
                    if (config.HasStage)
                    {
                        if (!state.StageEntered && __instance.getFlightStage() == config.Stage)
                        {
                            state.StageEntered = true;
                            state.StageEnterTime = currentTime;
                            if (SecondThrustDebug.Enabled)
                            {
                                SecondThrustDebug.Trace($"[id={__instance.GetInstanceID()}] STAGE-ENTERED {config.Stage} at t={currentTime:F2}");
                            }
                        }
                        if (state.StageEntered)
                        {
                            byStage = currentTime - state.StageEnterTime >= config.StageOffset;
                        }
                    }
                    reason = $"speed({bySpeed})|stage({byStage})";
                    trigger = bySpeed || byStage;
                }
                if (trigger)
                {
                    state.Triggered = true;
                    state.TriggerTime = currentTime;
                    state.EffectInstance = PlayIgnitionEffect(__instance, config.Effect, ap._sustainerBurnTime);
                    SecondThrustDebug.Key($"SECOND-THRUST TRIGGER: id={__instance.GetInstanceID()} file={ap._ammunitionFileName} reason={reason} v={__instance._velocityInKnots:F0} stage={__instance.getFlightStage()} t={currentTime:F2}");
                }
            }
            bool burning = state.Triggered && currentTime - state.TriggerTime < ap._sustainerBurnTime;
            if (burning)
            {
                float delta = ap._sustainerBurnAcceleration * Gravity * MsToKnots * ThrustFactor * GameTime.fixedDeltaTime;
                __instance._velocityInKnots += delta;
                added = delta;
                __instance._velocityInUnity = __instance._velocityInKnots / MsToKnots;
                if (__instance._velocityVecInUnity.sqrMagnitude > 0.0001f)
                {
                    __instance._velocityVecInUnity = __instance._velocityVecInUnity.normalized * __instance._velocityInUnity;
                }
            }
            else if (state.EffectInstance != null)
            {
                // 燃烧结束：照原版 UpdateFlightEffects 的做法主动停止发射，
                // 否则 ParticalAutoDestroy 要等粒子自然消亡才回收，新特效（定长资源）会一直烧下去。
                StopIgnitionEffect(state, "burn end");
            }
            if (SecondThrustDebug.Enabled)
            {
                SecondThrustDebug.Trace($"[id={__instance.GetInstanceID()}] file={ap._ammunitionFileName} tsl={timeSinceLaunch:F2} v={__instance._velocityInKnots:F0} stage={__instance.getFlightStage()} trig={state.Triggered} burning={state.Triggered && currentTime - state.TriggerTime < ap._sustainerBurnTime} +{added:F1}");
            }
        }

        /// <summary>
        /// **这一架的第二段是不是正在烧**（触发过、且还没烧满 `_sustainerBurnTime`）。
        /// `KillOfficialSustainerPatch` 用它决定要不要掐原版续航 —— 只有在"我们自己正在提供推力"时才掐，
        /// 否则导弹会两头都没推力（玩家 2026-10-16 报的"卡在空中"就是这个）。
        /// </summary>
        internal static bool IsBurning(Missile m)
        {
            try
            {
                if (m == null || m._ap == null) return false;
                SecondThrustState st;
                if (!States.TryGetValue(m, out st) || st == null || !st.Triggered) return false;
                return SecondThrustCompat.CurrentTime - st.TriggerTime < m._ap._sustainerBurnTime;
            }
            catch { return false; }
        }

        internal static SecondThrustConfig GetConfig(AmmunitionParameters ap)
        {
            if (SecondThrustConfigs.Table.TryGetValue(ap, out var value))
            {
                return value;
            }
            SecondThrustConfig config = LoadConfig(ap);
            SecondThrustConfigs.Table.Remove(ap);
            SecondThrustConfigs.Table.Add(ap, config);
            return config;
        }

        private static SecondThrustConfig LoadConfig(AmmunitionParameters ap)
        {
            SecondThrustConfig config = new SecondThrustConfig
            {
                DefaultImmediate = true
            };
            try
            {
                TrulyObservableCollection<SearchDirectory> directories = Singleton<FileManager>.Instance.Directories;
                for (int i = ((Collection<SearchDirectory>)directories).Count - 1; i >= 0; i--)
                {
                    SearchDirectory dir = ((Collection<SearchDirectory>)directories)[i];
                    if (!dir.IsChecked)
                    {
                        continue;
                    }
                    string path = Path.Combine(dir.DirectoryInfo.FullName, "ammunition", ap._ammunitionFileName + ".ini");
                    if (!File.Exists(path))
                    {
                        continue;
                    }
                    IniHandler ini = SecondThrustIni.Open(path, false, false);
                    if (ini == null)
                    {
                        continue;
                    }
                    string rawTime = ini.readValue("Guidance", "SecondThrustTime", "", false);
                    string rawEffect = ini.readValue("Particles", "SecondThrustEffect", "", false);
                    if (!string.IsNullOrEmpty(rawTime))
                    {
                        config.DefaultImmediate = false;
                        string[] parts = rawTime.Split('|');
                        if (parts.Length >= 1 && float.TryParse(parts[0].Trim(), out var speed))
                        {
                            config.SpeedThreshold = ((speed >= 0f) ? speed : 0f);
                        }
                        if (parts.Length >= 2)
                        {
                            ParseStage(parts[1], config);
                        }
                    }
                    if (!string.IsNullOrEmpty(rawEffect))
                    {
                        // Effect 会顺带读 SecondThrustEffectPosition / Rotation / Scale
                        config.Effect = new Effect(ini, "Particles", "SecondThrustEffect");
                    }
                    if (!string.IsNullOrEmpty(rawTime) || !string.IsNullOrEmpty(rawEffect))
                    {
                        SecondThrustDebug.Key($"CONFIG file={ap._ammunitionFileName} rawTime='{rawTime}' rawEffect='{rawEffect}' -> DefaultImmediate={config.DefaultImmediate} Speed={config.SpeedThreshold} Stage={(config.HasStage ? (config.Stage.ToString() + "+" + config.StageOffset) : "-")} Effect={config.Effect != null}");
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.LogError("LoadConfig threw: " + ex);
            }
            return config;
        }

        private static void ParseStage(string s, SecondThrustConfig config)
        {
            string text = s.Trim();
            config.HasStage = false;
            config.StageOffset = 0f;
            string name = text;
            int plus = text.IndexOf('+');
            int minus = text.IndexOf('-');
            if (plus >= 0 || minus >= 0)
            {
                int cut = ((plus >= 0) ? plus : minus);
                name = text.Substring(0, cut).Trim();
                float.TryParse(text.Substring(cut).Trim(), out var offset);
                config.StageOffset = offset;
            }
            if (Enum.TryParse<WeaponBase.FlightStage>(name, ignoreCase: true, out var stage))
            {
                config.Stage = stage;
                config.HasStage = true;
            }
        }

        /// <summary>
        /// 播放第二段点火特效。返回实例，交给调用方持有（燃烧结束时 Stop）。
        /// 2026-10-06 修：原先用 spawnEffects(effect, missile.transform.position, ...) 直接摆在导弹原点，
        /// 不读 ini 的 SecondThrustEffectPosition/Rotation/Scale、也不传时长。
        /// 2026-10-08 修：spawnEffect 的 duration 参数只改一次根节点 ParticleSystem.main.duration，
        /// 而真正决定销毁的 ParticleAutoDestroy 是等 !IsAlive() 才回收；原版对续航特效
        /// 另有 Missile.UpdateFlightEffects 到点 Stop(withChildren) 兜底。mod 是额外 spawn 的、
        /// 没有任何原版逻辑管它，所以必须自己保存实例并在燃烧结束时停掉。
        /// </summary>
        private static GameObject PlayIgnitionEffect(Missile missile, Effect effect, float duration)
        {
            if (effect == null)
            {
                return null;
            }
            try
            {
                GameObject go = Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(effect, missile.transform), duration);
                if (go == null)
                {
                    SecondThrustDebug.Key("PlayIgnitionEffect: spawnEffect returned null (effect=" + effect._name + ")");
                    return null;
                }
                go.transform.localPosition = effect._position;
                go.transform.localRotation = Quaternion.identity;
                TrailRenderer trail = go.GetComponent<TrailRenderer>();
                if (trail != null)
                {
                    trail.Clear();
                }
                ParticleSystem root = go.GetComponent<ParticleSystem>();
                ParticleSystem[] all = go.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
                ParticleAutoDestroy autoDestroy = go.GetComponent<ParticleAutoDestroy>();
                SecondThrustDebug.Key($"EFFECT spawn: name={go.name} rootPS={(root != null)} allPS={all.Length} loop={(root != null ? root.main.loop.ToString() : "-")} dur={(root != null ? root.main.duration.ToString("F2") : "-")} playing={(root != null ? root.isPlaying.ToString() : "-")} autoDestroy={(autoDestroy != null)} trail={(trail != null)}");
                if (root == null && autoDestroy != null)
                {
                    // 根节点没有 ParticleSystem 时，ParticleAutoDestroy 走
                    // (missionElapsedTime - _startTime > _destructionTimer) 分支，而两个值都是 0，
                    // 会在生成后第一帧就把整个特效回收掉。用 setTimer 接管计时，让它按燃烧时长存活。
                    autoDestroy.setTimer(duration);
                }
                return go;
            }
            catch (Exception ex)
            {
                SecondThrustDebug.Key("PlayIgnitionEffect threw: " + ex);
                return null;
            }
        }

        /// <summary>
        /// 停止第二段点火特效的发射（withChildren，子粒子系统一并停），
        /// 剩下的粒子自然消亡后由 ParticleAutoDestroy 回收。照原版 Missile.UpdateFlightEffects / destroyObject 的做法。
        /// </summary>
        private static void StopIgnitionEffect(SecondThrustState state, string reason)
        {
            GameObject go = state.EffectInstance;
            state.EffectInstance = null;
            if (go == null)
            {
                return;
            }
            try
            {
                ParticleSystem[] systems = go.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
                int stopped = 0;
                for (int i = 0; i < systems.Length; i++)
                {
                    if (systems[i] != null)
                    {
                        systems[i].Stop(withChildren: true, ParticleSystemStopBehavior.StopEmitting);
                        stopped++;
                    }
                }
                SecondThrustDebug.Key($"EFFECT stop ({reason}): name={go.name} ps={stopped}");
            }
            catch (Exception ex)
            {
                SecondThrustDebug.Key("StopIgnitionEffect threw: " + ex);
            }
        }
    }
}
