using System;
using AnchorChain;
using HarmonyLib;
using UnityEngine;

namespace SubAmmunitionMod;

[ACPlugin("io.github.yourname.sub-ammunition", "Sub Ammunition", "1.0.0", null, null)]
public class SubAmmunitionMod : IAnchorChainMod
{
	private static Harmony _harmony;

	public static SubAmmunitionMod Instance { get; private set; }

	public void TriggerEntryPoint()
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Expected O, but got Unknown
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Expected O, but got Unknown
		Instance = this;
		SubAmmunitionDebug.Init();
		_harmony = new Harmony("io.github.yourname.sub-ammunition");
		_harmony.PatchAll();
		SubAmmunitionPatches.Apply(_harmony);
		EsmDeadObjectPatch.ApplyAll(_harmony);
		SubAmmunitionDebug.Diag("PatchAll + Apply done");
		try
		{
			GameObject val = new GameObject("SubAmmunitionDriver");
			Object.DontDestroyOnLoad((Object)val);
			val.AddComponent<SubAmmunitionDriver>();
			SubAmmunitionDebug.Diag("Driver GameObject created");
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("Driver create threw: " + ex);
		}
	}
}
