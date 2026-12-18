using System;
using HarmonyLib;
using SeaPower;

namespace SubAmmunitionMod;

[HarmonyPatch(typeof(Torpedo), "OnUpdateEveryFrame")]
internal static class TorpedoOnUpdateEveryFramePatch
{
	internal static void Prefix(Torpedo __instance)
	{
		SubAmmunitionCreation.EnsurePerFrame((WeaponBase)(object)__instance);
	}

	internal static Exception Finalizer(Torpedo __instance, Exception __exception)
	{
		return SubAmmunitionCreation.CatchPerFrameNRE((WeaponBase)(object)__instance, __exception);
	}
}
