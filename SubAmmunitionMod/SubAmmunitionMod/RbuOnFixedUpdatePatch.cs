using System;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(RBU), "OnFixedUpdate")]
internal static class RbuOnFixedUpdatePatch
{
	internal static void Prefix(RBU __instance)
	{
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (((WeaponBase)__instance)._isSubmunition)
			{
				SubAmmunitionCreation.EnsurePerFrame((WeaponBase)(object)__instance);
				WeaponInstance weaponInstance = ((WeaponBase)__instance)._weaponInstance;
				SubAmmunitionDebug.TraceOnce($"RBU diag ap={((WeaponBase)__instance)._ap != null} lp={(Object)(object)((WeaponBase)__instance)._launchPlatform != (Object)null} wi={weaponInstance != null} main={weaponInstance != null && (Object)(object)weaponInstance._mainMesh != (Object)null} mfl={weaponInstance != null && (Object)(object)weaponInstance._mainMeshForLaunch != (Object)null} coll={weaponInstance != null && (Object)(object)weaponInstance._collidersObject != (Object)null} seeker={((WeaponBase)__instance).getSeeker() != null} pos={((Component)__instance).transform.position}");
			}
		}
		catch
		{
		}
	}

	internal static Exception Finalizer(RBU __instance, Exception __exception)
	{
		try
		{
			if (__exception != null && ((WeaponBase)__instance)._isSubmunition && SubAmmunitionDebug.Enabled)
			{
				string message = __exception.Message;
				string? stackTrace = __exception.StackTrace;
				SubAmmunitionDebug.Key("RBU UEF_EX " + message + " | " + ((stackTrace != null) ? stackTrace.Split('\n')[0] : null));
			}
		}
		catch
		{
		}
		return __exception;
	}
}
