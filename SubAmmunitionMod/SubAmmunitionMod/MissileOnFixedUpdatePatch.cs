using System;
using HarmonyLib;
using SeaPower;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(Missile), "OnFixedUpdate")]
internal static class MissileOnFixedUpdatePatch
{
	internal static void Prefix(Missile __instance)
	{
		SubAmmunitionCreation.EnsurePerFrame((WeaponBase)(object)__instance);
	}

	internal static void Postfix(Missile __instance)
	{
		try
		{
			if (((WeaponBase)__instance)._isSubmunition)
			{
				SubAmmunitionCreation.CheckGroundHit((WeaponBase)(object)__instance);
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("MissileOnFixedUpdate Postfix threw: " + ex);
		}
	}

	internal static Exception Finalizer(Missile __instance, Exception __exception)
	{
		return SubAmmunitionCreation.CatchPerFrameNRE((WeaponBase)(object)__instance, __exception);
	}
}
