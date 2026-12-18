using System;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(WeaponBase), "OnUpdateEveryFrame")]
internal static class WeaponBaseOnUpdatePatch
{
	internal static void Prefix(WeaponBase __instance)
	{
		SubAmmunitionCreation.EnsurePerFrame(__instance);
		if (__instance._ap == null && __instance._weaponInstance != null && __instance._weaponInstance._ap != null)
		{
			__instance._ap = __instance._weaponInstance._ap;
			if (SubAmmunitionDebug.Enabled)
			{
				SubAmmunitionDebug.Key("RESTORE_AP " + ((object)__instance).GetType().Name);
			}
		}
		if (SubAmmunitionDebug.Enabled && __instance is Missile)
		{
			SubAmmunitionDebug.Trace(string.Format("UEF {0} file={1} ap={2} wi={3} seeker={4} lp={5} sound={6} sd={7} onWire={8} launched={9} sub={10} parent={11} frame={12}", ((object)__instance).GetType().Name, (__instance._ap != null) ? __instance._ap._ammunitionFileName : "?", __instance._ap != null, __instance._weaponInstance != null, __instance.getSeeker() != null, (Object)(object)__instance._launchPlatform != (Object)null, SubAmmunitionCreation.HasSoundHandler(__instance), SubAmmunitionCreation.HasSensorData(__instance), __instance._onWire, __instance.isLaunched(), __instance._isSubmunition, (Object)(object)__instance._parentWeapon != (Object)null, Time.frameCount));
		}
	}

	internal static Exception Finalizer(WeaponBase __instance, Exception __exception)
	{
		return SubAmmunitionCreation.CatchPerFrameNRE(__instance, __exception);
	}
}
