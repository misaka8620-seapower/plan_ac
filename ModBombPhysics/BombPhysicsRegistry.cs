using System;
using System.Collections.Generic;
using PlanAcShared;
using SeaPower;
using UnityEngine;

namespace ModBombPhysicsMod
{
    internal enum BombKind { Jdam, JdamEr, JdamLr }
    internal enum BombPowerKind { Rocket, Jet }

    internal sealed class BombPhysicsParams
    {
        public string AmmoName;
        public BombKind Kind;
        public float GlideRatio;
        public float DragK;
        public float SteerG = 3.0f;
        public int ModGuidance;
        public bool Mitl;
        public BombPowerKind Power = BombPowerKind.Rocket;
        public float MotorThrust;
        public float MotorBurnTime;
        public float JetAcceleration = 15f;
        public float JetMaxSpeed = 300f;
        public float JetThrustGain = 0.5f;
        public float TerminalRangeM = 1200f;
        public float TerminalSteerG = 8f;
        public float ReleaseToleranceM = 60f;
        public float ClusterEjectDistM = 300f; // 集束抛撒附加条件：距瞄准点水平距离（米）≤ 此值也抛撒；0=只用高度
        public AmmunitionParameters Ap;
    }

    internal sealed class BombRuntimeState
    {
        public bool Initialized;
        public bool SeekerReady;
        public Vector3 LastMitlAimU;
        public bool HasMitlAim;
        // 导引头目标记忆：最后一次锁定时目标位置/速度/时间（失去目标后按速度外推提前量）
        public bool HasSeekerMemory;
        public Vector3 MemPosU;
        public Vector3 MemVelU;
        public double MemTime;
        public ObjectBase MemSource;
        // 投放时是否有有效单位目标；false=地面/海面点攻击，激光/红外直接瞄地面，不启动导引头搜索
        public bool SeekerEnabled;
    }

    internal static class BombPhysicsRegistry
    {
        private static readonly Dictionary<string, BombPhysicsParams> ByAmmo =
            new Dictionary<string, BombPhysicsParams>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, BombRuntimeState> Runtimes =
            new Dictionary<int, BombRuntimeState>();
        private static readonly Dictionary<string, int> SalvoPrefs =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public static void SetSalvo(ObjectBase obj, string ammo, int shots)
        {
            if (obj == null || string.IsNullOrEmpty(ammo)) return;
            SalvoPrefs[obj.UniqueID + "|" + ammo] = Mathf.Max(1, shots);
        }

        public static int GetSalvo(ObjectBase obj, string ammo)
        {
            if (obj == null || string.IsNullOrEmpty(ammo)) return 1;
            int n;
            return SalvoPrefs.TryGetValue(obj.UniqueID + "|" + ammo, out n) && n > 0 ? n : 1;
        }

        public static BombPhysicsParams Get(AmmunitionParameters ap)
        {
            // PLAN AC 功能管理器总开关（实时读取）
            if (!PlanAcGate.IsEnabled(PlanAcGate.BombPhysics)) return null;
            if (ap == null || string.IsNullOrEmpty(ap._ammunitionFileName)) return null;
            BombPhysicsParams p;
            return ByAmmo.TryGetValue(ap._ammunitionFileName, out p) ? p : null;
        }

        public static bool IsMitl(AmmunitionParameters ap)
        {
            var p = Get(ap);
            return p != null && p.Mitl;
        }

        public static BombRuntimeState Runtime(ObjectBase weapon)
        {
            if (weapon == null) return null;
            BombRuntimeState st;
            if (!Runtimes.TryGetValue(weapon.UniqueID, out st))
            {
                st = new BombRuntimeState();
                Runtimes[weapon.UniqueID] = st;
            }
            return st;
        }

        private static void ApplyGuidance(AmmunitionParameters ap, BombPhysicsParams p)
        {
            try
            {
                // 原版地图显示/威胁判定要求 Bomb 的 _guidanceType != 0；ModGuidance/MITL 由本 mod 自己记录处理，
                // 这里统一把原版 guidanceType 设为 LaserHoming 以便：地图可见、加入威胁表/可被 CIWS 与战机拦截。
                ap._guidanceType = AmmunitionParameters.GuidanceType.LaserHoming;
                ap._landAttackGuidanceType = AmmunitionParameters.GuidanceType.LaserHoming;
                ap._vesselAttackGuidanceType = AmmunitionParameters.GuidanceType.LaserHoming;
                ap._requiresGuidance = false; // 不用原版传感器门限/激光照射门控
                ap._isInterceptable = true;
                // 原版 CheckRange 对 guidanceType!=0 的炸弹会检查目标是否在导引头 FOV 内，放大避免误拦截投放
                ap._narrowSeekerFOV = 360f;
                ap._wideSeekerFOV = 360f;
                ap._seekerFOV = 360f;
                if (p.Mitl)
                {
                    ap._isRetargetable = true;
                    ap._autoRetarget = true;
                }
            }
            catch (Exception e)
            {
                BpLog.Warn(p.AmmoName + ": 应用制导字段异常 " + e.Message);
            }
        }

        /// <summary>在 AmmunitionParameters 构造完成后解析 [ModBombPhysics]。</summary>
        public static void ParseAndRegister(AmmunitionParameters ap)
        {
            // PLAN AC 功能管理器总开关（关闭时不改弹药参数、不注册）
            if (!PlanAcGate.IsEnabled(PlanAcGate.BombPhysics)) return;
            if (ap == null || ap._type != Ammunition.Type.Bomb || string.IsNullOrEmpty(ap._ammunitionFileName)) return;
            string name = ap._ammunitionFileName;
            try
            {
                var ini = Utils.openIniFile("/ammunition", "/" + name + ".ini", false, true);
                if (ini == null) return;
                string typeStr = ini.readValue("ModBombPhysics", "Type", "", performLogging: false);
                if (string.IsNullOrEmpty(typeStr) || !ini.doesKeyExist("ModBombPhysics", "Type")) return;
                if (!ini.readValue("ModBombPhysics", "Enabled", true, performLogging: false)) return;

                BombKind kind;
                string ts = typeStr.Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "");
                if (ts == "JDAM") kind = BombKind.Jdam;
                else if (ts == "JDAMER") kind = BombKind.JdamEr;
                else if (ts == "JDAMLR") kind = BombKind.JdamLr;
                else { BpLog.Warn(name + ": 未知 Type=" + typeStr + "，忽略"); return; }

                var p = new BombPhysicsParams { AmmoName = name, Kind = kind };
                // 默认气动（可按 Glide 粗调）
                switch (kind)
                {
                    case BombKind.Jdam: p.GlideRatio = 1.5f; p.DragK = 1.4e-4f; p.SteerG = 3.0f; break;
                    case BombKind.JdamEr: p.GlideRatio = 5.0f; p.DragK = 5.0e-5f; p.SteerG = 3.0f; break;
                    default: p.GlideRatio = 4.5f; p.DragK = 4.0e-5f; p.SteerG = 3.0f; break;
                }
                string glideStr = ini.readValue("ModBombPhysics", "Glide", "Default", performLogging: false).Trim();
                ApplyGlide(p, glideStr);

                p.ModGuidance = Mathf.Clamp(ini.readValue("ModBombPhysics", "ModGuidance", 0, performLogging: false), 0, 2);
                p.Mitl = ini.readValue("ModBombPhysics", "MITL", false, performLogging: false);
                string powerStr = ini.readValue("ModBombPhysics", "PowerType", "Rocket", performLogging: false).Trim().ToUpperInvariant();
                p.Power = powerStr.StartsWith("JET") ? BombPowerKind.Jet : BombPowerKind.Rocket;
                if (kind == BombKind.JdamLr)
                {
                    p.MotorBurnTime = ini.readValue("ModBombPhysics", "MotorBurnTime", p.Power == BombPowerKind.Jet ? 120f : 8f, performLogging: false);
                    if (p.Power == BombPowerKind.Jet)
                    {
                        // 喷气动力：JetAcceleration 单位为 G（与游戏 Acceleration 一致），JetMaxSpeed 单位为节(kn)
                        float jetAccelG = ini.readValue("ModBombPhysics", "JetAcceleration", 1.5f, performLogging: false);
                        if (jetAccelG <= 0f) jetAccelG = 15f / 9.81f;
                        p.JetAcceleration = jetAccelG * 9.81f;
                        float jetMaxKn = ini.readValue("ModBombPhysics", "JetMaxSpeed", 580f, performLogging: false);
                        if (jetMaxKn < 40f) jetMaxKn = 40f;
                        p.JetMaxSpeed = jetMaxKn * 0.514444f;
                    }
                    else
                    {
                        // 火箭动力：MotorThrust 单位为 G（与游戏 Acceleration 一致）
                        float thrustG = ini.readValue("ModBombPhysics", "MotorThrust", 2.2f, performLogging: false);
                        if (thrustG <= 0f) thrustG = 2.2f;
                        p.MotorThrust = thrustG * 9.81f;
                    }
                }
                p.SteerG = ini.readValue("ModBombPhysics", "SteerG", p.SteerG, performLogging: false);
                if (p.SteerG < 0.5f) p.SteerG = 0.5f;
                p.ReleaseToleranceM = ini.readValue("ModBombPhysics", "MissTolerance", 60f, performLogging: false);
                if (p.ReleaseToleranceM < 5f) p.ReleaseToleranceM = 5f;
                p.TerminalRangeM = ini.readValue("ModBombPhysics", "TerminalRange", 1200f, performLogging: false);
                if (p.TerminalRangeM < 100f) p.TerminalRangeM = 100f;
                p.ClusterEjectDistM = ini.readValue("ModBombPhysics", "ClusterEjectDist", 300f, performLogging: false);
                if (p.ClusterEjectDistM < 0f) p.ClusterEjectDistM = 0f;
                p.TerminalSteerG = ini.readValue("ModBombPhysics", "TerminalSteerG", 8f, performLogging: false);
                if (p.TerminalSteerG < p.SteerG) p.TerminalSteerG = p.SteerG;

                p.Ap = ap;
                ByAmmo[name] = p;
                ApplyGuidance(ap, p);
                BpLog.Info("已注册 " + name + ": Type=" + kind + " Glide=" + glideStr + " GR=" + p.GlideRatio.ToString("0.##")
                    + " DragK=" + p.DragK.ToString("0.####") + " ModGuidance=" + p.ModGuidance
                    + " MITL=" + p.Mitl + (kind == BombKind.JdamLr
                        ? " Power=" + p.Power + (p.Power == BombPowerKind.Jet
                            ? " JetAccel(" + (p.JetAcceleration / 9.81f).ToString("0.##") + "G) JetMax(" + (p.JetMaxSpeed / 0.514444f).ToString("0") + "kn)"
                            : " Thrust(" + (p.MotorThrust / 9.81f).ToString("0.##") + "G)") + " Burn=" + p.MotorBurnTime
                        : ""));
            }
            catch (Exception e)
            {
                BpLog.Warn(name + ": 解析 [ModBombPhysics] 异常 " + e.Message);
            }
        }

        private static void ApplyGlide(BombPhysicsParams p, string glideStr)
        {
            string g = (glideStr ?? "").Trim().ToLowerInvariant();
            if (g.Length == 0 || g == "default" || g == "auto") return;
            if (g == "low") { p.GlideRatio = 1.5f; p.DragK = 1.4e-4f; return; }
            if (g == "medium" || g == "med") { p.GlideRatio = 5.0f; p.DragK = 5.0e-5f; return; }
            if (g == "high") { p.GlideRatio = 8.0f; p.DragK = 4.0e-5f; return; }
            float scale;
            if (float.TryParse(g, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out scale))
            {
                scale = Mathf.Clamp(scale, 0.2f, 6f);
                p.GlideRatio *= scale;
                p.DragK /= Mathf.Sqrt(scale);
                return;
            }
            BpLog.Warn(p.AmmoName + ": Glide=" + glideStr + " 无法识别，使用 Default");
        }
    }
}
