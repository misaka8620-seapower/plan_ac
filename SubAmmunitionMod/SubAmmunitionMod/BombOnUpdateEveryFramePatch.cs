using System;
using HarmonyLib;
using SeaPower;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(Bomb), "OnUpdateEveryFrame")]
internal static class BombOnUpdateEveryFramePatch
{
	internal static void Prefix(Bomb __instance)
	{
		SubAmmunitionCreation.EnsurePerFrame((WeaponBase)(object)__instance);
	}

	internal static Exception Finalizer(Bomb __instance, Exception __exception)
	{
		return SubAmmunitionCreation.CatchPerFrameNRE((WeaponBase)(object)__instance, __exception);
	}
}
