using HarmonyLib;
using SeaPower;

namespace SubAmmunitionMod;

internal static class CreationPatches
{
	[HarmonyPatch(typeof(WeaponInstance), "clone")]
	internal static class ClonePatch
	{
		internal static void Prefix(WeaponInstance __instance)
		{
			SubAmmunitionConfig subAmmunitionConfig = SubAmmunitionConfig.Get(__instance._ap);
			if (subAmmunitionConfig != null && subAmmunitionConfig.IsValid)
			{
				__instance._hasSubmunition = true;
			}
		}
	}

	[HarmonyPatch(typeof(WeaponInstance), "initializeSubmunition")]
	internal static class InitSubPatch
	{
		internal static bool Prefix(WeaponInstance __instance, WeaponInstance wiCopy, ref bool __result)
		{
			SubAmmunitionConfig subAmmunitionConfig = SubAmmunitionConfig.Get(wiCopy._ap);
			if (subAmmunitionConfig == null || !subAmmunitionConfig.IsValid)
			{
				return true;
			}
			SubAmmunitionController.RegisterSet(wiCopy, subAmmunitionConfig);
			// 0.8.4 起 initializeSubmunition 由 void 改成返回 bool，调用方拿它当"子弹药是否装好"：
			//   WeaponInstance.clone   —— 返回 false 会销毁刚克隆出来的实例并 return null
			//                              （表现就是挂弹时刷屏 "Could not instantiate weapon"）
			//   Missile.Launch 构造函数 —— 返回 false 会直接 return，导弹不进发射状态
			// Prefix 返回 false 跳过原实现时，Harmony 用返回类型默认值 false 兜底，
			// 所以这里必须显式把 __result 置 true。
			__result = true;
			return false;
		}
	}
}
