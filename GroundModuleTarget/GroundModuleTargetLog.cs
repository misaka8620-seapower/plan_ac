using UnityEngine;

namespace GroundModuleTargetMod
{
    /// <summary>日志前缀统一为 [地面模块打击]，方便在 BepInEx / Keel 日志里筛查。</summary>
    internal static class GmtLog
    {
        private const string Prefix = "[地面模块打击] ";

        public static void Info(string msg) { Debug.Log(Prefix + msg); }
        public static void Warn(string msg) { Debug.LogWarning(Prefix + msg); }
        public static void Error(string msg) { Debug.LogError(Prefix + msg); }
    }
}
