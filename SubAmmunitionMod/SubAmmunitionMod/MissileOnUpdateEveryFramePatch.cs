using System;
using HarmonyLib;
using SeaPower;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(Missile), "OnUpdateEveryFrame")]
internal static class MissileOnUpdateEveryFramePatch
{
	internal static void Prefix(Missile __instance)
	{
		SubAmmunitionCreation.EnsurePerFrame((WeaponBase)(object)__instance);
	}

	internal static Exception Finalizer(Missile __instance, Exception __exception)
	{
		return SubAmmunitionCreation.CatchPerFrameNRE((WeaponBase)(object)__instance, __exception);
	}
}
