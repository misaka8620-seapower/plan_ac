using System;
using System.Linq;
using System.Reflection;
using AnchorChain;
using HarmonyLib;
using UnityEngine;

namespace ModBombPhysicsMod
{
    /// <summary>
    /// ModBombPhysics：Keel / AnchorChain 兼容插件。
    /// 通过弹药 ini 的 [ModBombPhysics] 段注册自定义炸弹物理：
    ///   Type=JDAM / JDAM-ER / JDAM-LR、Glide、ModGuidance、MITL、PowerType(Rocket/Jet) 等。
    /// </summary>
    [ACPlugin("io.github.yourname.mod-bomb-physics", "Mod Bomb Physics", "1.0.0")]
    public class ModBombPhysicsMod : IAnchorChainMod
    {
        public static ModBombPhysicsMod Instance { get; private set; }
        private static Harmony _harmony;

        public void TriggerEntryPoint()
        {
            Instance = this;
            try { BpUiText.Load(); } catch (Exception e) { BpLog.Warn("UI 文案预载异常: " + e.Message); }

            _harmony = new Harmony("io.github.yourname.mod-bomb-physics");
            try
            {
                int ok = 0, bad = 0;
                var names = new System.Text.StringBuilder();
                foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
                {
                    if (type.GetCustomAttributes(typeof(HarmonyPatch), true).Length == 0) continue;
                    try
                    {
                        _harmony.CreateClassProcessor(type).Patch();
                        ok++;
                        names.Append(type.Name).Append(' ');
                    }
                    catch (Exception e)
                    {
                        bad++;
                        BpLog.Warn("补丁类 " + type.Name + " 应用失败（其余补丁不受影响）: " + e.Message);
                    }
                }
                BpLog.Info("补丁应用完成 ok=" + ok + " 失败=" + bad
                    + "，patched methods=" + _harmony.GetPatchedMethods().Count() + "｜" + names.ToString().Trim());
            }
            catch (Exception e) { BpLog.Warn("补丁应用异常: " + e); }
            BpLog.Info("Mod Bomb Physics 已加载");
        }
    }
}
