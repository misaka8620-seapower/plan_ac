using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(Bomb), "OnFixedUpdate")]
internal static class BombFixedUpdatePatch
{
	internal static void Postfix(Bomb __instance)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Invalid comparison between Unknown and I4
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			AmmunitionParameters ap = ((WeaponBase)__instance)._ap;
			if (ap != null && (int)ap._subType == 11 && ((WeaponBase)__instance)._flightStage == FlightStageRef.Deployed && SubAmmunitionDebug.Enabled && Time.frameCount % 60 == 0)
			{
				SubAmmunitionDebug.Key($"SONO pos={((Component)__instance).transform.position} geo={SubAmmunitionController.GeoPosDbg((WeaponBase)(object)__instance)}");
			}
		}
		catch
		{
		}
	}
}
