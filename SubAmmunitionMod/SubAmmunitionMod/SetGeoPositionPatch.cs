using System;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(ObjectBase), "set__geoPosition")]
internal static class SetGeoPositionPatch
{
	internal static void Prefix(ObjectBase __instance, GeoPosition value)
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Invalid comparison between Unknown and I4
		try
		{
			Bomb val = (Bomb)(object)((__instance is Bomb) ? __instance : null);
			if (val != null && ((WeaponBase)val)._ap != null && (int)((WeaponBase)val)._ap._subType == 11 && SubAmmunitionDebug.Enabled && Time.frameCount % 30 == 0)
			{
				SubAmmunitionDebug.Key($"SETGEO bomb -> lat={value.Latitude:F4} lon={value.Longitude:F4}\n{System.Environment.StackTrace}");
			}
		}
		catch
		{
		}
	}
}
