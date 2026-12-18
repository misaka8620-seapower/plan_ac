using System;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(Bomb), "DeploySonobuoy")]
internal static class DeploySonobuoyPatch
{
	internal static void Postfix(Bomb __instance)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			SubAmmunitionDebug.Key($"DEPLOY bomb pos={((Component)__instance).transform.position} geo={SubAmmunitionController.GeoPosDbg((WeaponBase)(object)__instance)}");
			SubAmmunitionController.RestoreDropPoint(__instance);
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("DeployPatch threw: " + ex);
		}
	}
}
