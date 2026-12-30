using PlanAcShared;
using UnityEngine;

namespace GroundModuleTargetMod
{
    /// <summary>定时清理模块指定绑定（目标被毁、模块全毁、玩家已不再攻击该目标）。</summary>
    internal sealed class GroundModuleTargetDriver : MonoBehaviour
    {
        private float _nextCleanup;

        private void Update()
        {
            if (!PlanAcGate.IsEnabled(PlanAcGate.GroundModuleTarget)) return;
            float now = Time.realtimeSinceStartup;
            if (now < _nextCleanup) return;
            _nextCleanup = now + 0.5f;
            try { GmtForcedTargets.TickCleanup(); }
            catch { /* 忽略 */ }
        }
    }
}
