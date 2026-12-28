using UnityEngine;

namespace ModBombPhysicsMod
{
    internal static class BpLog
    {
        private const string Prefix = "[炸弹物理] ";
        private static double _nextDebugTime;

        public static void Info(string msg) { Debug.Log(Prefix + msg); }
        public static void Warn(string msg) { Debug.LogWarning(Prefix + msg); }
        public static void Error(string msg) { Debug.LogError(Prefix + msg); }

        /// <summary>高频诊断日志节流（默认每 0.5 秒最多一条，避免刷爆日志）。</summary>
        public static void Diag(string msg)
        {
            double now = Time.realtimeSinceStartup;
            if (now < _nextDebugTime) return;
            _nextDebugTime = now + 1.0;
            Debug.Log(Prefix + "[诊断] " + msg);
        }
    }
}
