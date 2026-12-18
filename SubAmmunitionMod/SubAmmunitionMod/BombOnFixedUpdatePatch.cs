using System;
using HarmonyLib;
using SeaPower;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(Bomb), "OnFixedUpdate")]
internal static class BombOnFixedUpdatePatch
{
	internal static void Prefix(Bomb __instance)
	{
		SubAmmunitionCreation.EnsurePerFrame((WeaponBase)(object)__instance);
	}

	internal static void Postfix(Bomb __instance)
	{
		if (((WeaponBase)__instance)._isSubmunition)
		{
			SubAmmunitionCreation.EnsureWeaponMeshVisible((WeaponBase)(object)__instance);
			SubAmmunitionCreation.CheckGroundHit((WeaponBase)(object)__instance);
		}
	}

	internal static Exception Finalizer(Bomb __instance, Exception __exception)
	{
		return SubAmmunitionCreation.CatchPerFrameNRE((WeaponBase)(object)__instance, __exception);
	}
}
