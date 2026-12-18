using System;
using System.IO;
using System.Reflection;
using AnchorChain;
using UnityEngine;

namespace ModernSensorsMod
{
    /// <summary>
    /// 现代传感器插件（AnchorChain 框架 mod，DLL 放在 plan_ac）。
    ///
    /// 四个功能，均为“缺键 = 原版”：
    ///   1) 导弹导引头 LPI：弹药 ini [Guidance] SeekerLPI=True
    ///      主动雷达导引头开机时不产生可被 ESM 截获的辐射。
    ///      只影响导引头辐射，不碰 2 NM 默认规避、也不碰 AI 的全知来袭路径。
    ///   2) 雷达 LPI：systems/sensors.ini 的雷达节 LPI=True
    ///      只让 ESM 看不见这部雷达；雷达自身探测/跟踪/制导完全不变。
    ///   3) MAWS 导弹逼近告警：单位 ini [MAWS] Range=<海里>
    ///      导弹进入该距离即“被发现”，所有单位生效；
    ///      玩家单位额外画紫色逼近扇区（与 RWR 红扇区同几何、同锚点）。
    ///      V2：MAWS 发现的导弹同时进入 _dangerousMissiles，参与
    ///      ThreateningMissile / 来袭语音 / AI 高级规避。
    ///   4) DIRCM 定向红外对抗：单位 ini [DIRCM]
    ///      在距离/角度内的 IR 导引导弹按概率偏离瞄准点；
    ///      成功占用通道并冷却 3 秒，失败按重试间隔再次照射。
    /// </summary>
    [ACPlugin("io.github.yourname.modern-sensors", "Modern Sensors", "1.0.0")]
    public sealed class ModernSensorsMod : IAnchorChainMod
    {
        private static bool _initialized;

        public void TriggerEntryPoint()
        {
            if (_initialized) return;
            _initialized = true;

            Diag.Init();
            Diag.Log("ModernSensors 载入");

            try
            {
                Patches.Apply();
            }
            catch (Exception e)
            {
                Diag.Log("错误：补丁应用异常：" + e);
                Debug.LogError("[ModernSensors] 补丁应用异常: " + e);
            }

            try
            {
                var go = new GameObject("ModernSensorsDriver");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<MawsDriver>();
                go.AddComponent<DircmDriver>();
                Diag.Log("MawsDriver / DircmDriver 已创建");
            }
            catch (Exception e)
            {
                Diag.Log("错误：Driver 创建失败：" + e);
                Debug.LogError("[ModernSensors] Driver 创建失败: " + e);
            }
        }
    }

    /// <summary>
    /// 诊断日志：写到 DLL 同目录的 ModernSensors_debug.log，每次启动覆盖。
    /// 本机 Unity 日志写入器有时不可用，所以不依赖 BepInEx/Unity 日志。
    /// </summary>
    internal static class Diag
    {
        private static readonly object Sync = new object();
        private static string _file;

        internal static void Init()
        {
            try
            {
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                _file = Path.Combine(dir ?? "", "ModernSensors_debug.log");
                File.WriteAllText(_file,
                    "=== ModernSensors " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===\n");
            }
            catch
            {
                _file = null;
            }
        }

        internal static void Log(string msg)
        {
            if (_file == null || msg == null) return;
            lock (Sync)
            {
                try
                {
                    File.AppendAllText(_file, "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + msg + "\n");
                }
                catch
                {
                    // 忽略写文件失败
                }
            }
        }
    }
}
