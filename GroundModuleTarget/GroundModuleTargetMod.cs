using System;
using System.Linq;
using System.Reflection;
using AnchorChain;
using HarmonyLib;
using UnityEngine;

namespace GroundModuleTargetMod
{
    /// <summary>
    /// 地面模块打击 mod 入口（Keel / AnchorChain 兼容插件）。
    /// 地图上 Ctrl+右键有多个模块的固定地面单位时，在原版右键菜单里加入
    /// “自动攻击 / 各模块名”，点模块名则强制攻击该 TargetPoint。
    /// </summary>
    [ACPlugin("io.github.yourname.ground-module-target", "Ground Module Target", "1.0.0")]
    public class GroundModuleTargetMod : IAnchorChainMod
    {
        public static GroundModuleTargetMod Instance { get; private set; }
        private static Harmony _harmony;

        public void TriggerEntryPoint()
        {
            Instance = this;
            try { GmtUiText.Load(); }
            catch (Exception e) { GmtLog.Warn("UI 文案预载异常: " + e.Message); }

            _harmony = new Harmony("io.github.yourname.ground-module-target");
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
                        GmtLog.Warn("补丁类 " + type.Name + " 应用失败（其余补丁不受影响）: " + e.Message);
                    }
                }
                GmtLog.Info("补丁应用完成 ok=" + ok + " 失败=" + bad
                    + "，patched methods=" + _harmony.GetPatchedMethods().Count() + "｜" + names.ToString().Trim());
            }
            catch (Exception e)
            {
                GmtLog.Warn("补丁应用异常: " + e);
            }

            try
            {
                var go = new GameObject("GroundModuleTargetDriver");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<GroundModuleTargetDriver>();
                GmtLog.Info("Ground Module Target 已加载");
            }
            catch (Exception e)
            {
                GmtLog.Error("创建 Driver 失败: " + e);
            }
        }
    }
}
