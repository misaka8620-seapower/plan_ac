using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Windows.Input;
using HarmonyLib;
using SeaPower;
using SeapowerUI.ViewModels;
using UniRx;
using UnityEngine;

namespace SubAmmunitionMod;

internal static class SubAmmunitionPatches
{
	private static readonly MethodInfo AsrocBallistic = AccessTools.Method(typeof(ASROC), "performBallisticFlight", (Type[])null, (Type[])null);

	private static readonly FieldInfo MissileStateField = AccessTools.Field(typeof(Missile), "<state>k__BackingField");

	public static void Apply(Harmony harmony)
	{
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Expected O, but got Unknown
		//IL_00d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00de: Expected O, but got Unknown
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_009d: Expected O, but got Unknown
		//IL_0123: Unknown result type (might be due to invalid IL or missing references)
		//IL_0131: Expected O, but got Unknown
		//IL_0179: Unknown result type (might be due to invalid IL or missing references)
		//IL_0187: Expected O, but got Unknown
		//IL_01f7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0204: Expected O, but got Unknown
		//IL_023b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0248: Expected O, but got Unknown
		try
		{
			Type type = AccessTools.TypeByName("SeaPower.ASROC+ASROCFlight");
			if (type != null)
			{
				MethodInfo methodInfo = AccessTools.Method(type, "takeAction", (Type[])null, (Type[])null);
				if (methodInfo != null)
				{
					harmony.Patch((MethodBase)methodInfo, new HarmonyMethod(typeof(SubAmmunitionPatches), "AsrocFlightPrefix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
				}
			}
			Type type2 = AccessTools.TypeByName("SeaPower.ASROC+ASROCSeparation");
			if (type2 != null)
			{
				MethodInfo methodInfo2 = AccessTools.Method(type2, "takeAction", (Type[])null, (Type[])null);
				if (methodInfo2 != null)
				{
					harmony.Patch((MethodBase)methodInfo2, new HarmonyMethod(typeof(SubAmmunitionPatches), "AsrocSeparationPrefix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
				}
			}
			MethodInfo methodInfo3 = AccessTools.Method(typeof(Missile), "DropTorpedo", (Type[])null, (Type[])null);
			if (methodInfo3 != null)
			{
				harmony.Patch((MethodBase)methodInfo3, new HarmonyMethod(typeof(SubAmmunitionPatches), "DropTorpedoPrefix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
			}
			MethodInfo methodInfo4 = AccessTools.Method(typeof(Missile), "changeState", new Type[1] { AccessTools.TypeByName("SeaPower.Missile+State") }, (Type[])null);
			if (methodInfo4 != null)
			{
				harmony.Patch((MethodBase)methodInfo4, new HarmonyMethod(typeof(SubAmmunitionPatches), "ChangeStatePrefix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
			}
			MethodInfo methodInfo5 = AccessTools.Method(typeof(Missile), "PerformMoveForward", new Type[1] { typeof(Vector3) }, (Type[])null);
			if (methodInfo5 != null)
			{
				harmony.Patch((MethodBase)methodInfo5, new HarmonyMethod(typeof(SubAmmunitionPatches), "MoveForwardPrefix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
			}
			MethodInfo methodInfo6 = AccessTools.Method(typeof(WeaponEntry), "GetSalvoCommands", new Type[4]
			{
				typeof(ObjectBase),
				typeof(AmmunitionParameters),
				typeof(ReactiveProperty<string>),
				typeof(bool)
			}, (Type[])null);
			if (methodInfo6 != null)
			{
				harmony.Patch((MethodBase)methodInfo6, (HarmonyMethod)null, new HarmonyMethod(typeof(SubAmmunitionPatches), "GetSalvoCommandsPostfix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
			}
			MethodInfo methodInfo7 = AccessTools.Method(typeof(IniHandler), "invalidateCache", (Type[])null, (Type[])null);
			if (methodInfo7 != null)
			{
				harmony.Patch((MethodBase)methodInfo7, (HarmonyMethod)null, new HarmonyMethod(typeof(SubAmmunitionPatches), "InvalidateCachePostfix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
			}
			SubAmmunitionDebug.Diag("SubAmmunitionPatches applied");
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("SubAmmunitionPatches.Apply threw: " + ex);
		}
	}

	private static bool ModActive(WeaponBase weapon)
	{
		AmmunitionParameters val = weapon?._ap;
		if (val == null)
		{
			return false;
		}
		return SubAmmunitionConfig.Get(val)?.IsValid ?? false;
	}

	private static void InvalidateCachePostfix()
	{
		try
		{
			SubAmmunitionConfig.InvalidateCache();
		}
		catch
		{
		}
	}

	private static void PerformBallisticFlight(ASROC asroc)
	{
		try
		{
			AsrocBallistic?.Invoke(asroc, null);
		}
		catch
		{
		}
	}

	private static bool AsrocFlightPrefix(ASROC asroc)
	{
		if (!ModActive((WeaponBase)(object)asroc))
		{
			return true;
		}
		PerformBallisticFlight(asroc);
		return false;
	}

	private static bool AsrocSeparationPrefix(ASROC asroc)
	{
		if (!ModActive((WeaponBase)(object)asroc))
		{
			return true;
		}
		return false;
	}

	private static bool DropTorpedoPrefix(Missile __instance)
	{
		if (!ModActive((WeaponBase)(object)__instance))
		{
			return true;
		}
		return false;
	}

	private static bool ChangeStatePrefix(Missile __instance, object state)
	{
		if (state != null && state.GetType().Name == "TerminalApproach" && SubAmmunitionController.ShouldHoldLevelFlight((WeaponBase)(object)__instance))
		{
			return false;
		}
		return true;
	}

	private static void MoveForwardPrefix(Missile __instance)
	{
		if (!SubAmmunitionController.ShouldHoldLevelFlight((WeaponBase)(object)__instance))
		{
			return;
		}
		try
		{
			object obj = MissileStateField?.GetValue(__instance);
			if (obj != null && obj.GetType().Name == "TerminalApproach")
			{
				((WeaponBase)__instance)._maintainingHeight = true;
			}
		}
		catch
		{
		}
	}

	private static void GetSalvoCommandsPostfix(ref TrulyObservableCollection<ContextMenuItem> __result, ObjectBase obj, AmmunitionParameters ap)
	{
		//IL_0177: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Expected O, but got Unknown
		//IL_0113: Unknown result type (might be due to invalid IL or missing references)
		//IL_011d: Expected O, but got Unknown
		try
		{
			if (__result == null || (Object)(object)obj == (Object)null || ap == null)
			{
				return;
			}
			SubAmmunitionConfig subAmmunitionConfig = SubAmmunitionConfig.Get(ap);
			if (subAmmunitionConfig == null || !subAmmunitionConfig.IsValid)
			{
				return;
			}
			bool flag = false;
			bool flag2 = false;
			string text = null;
			foreach (SubAmmunitionConfig.Entry entry in subAmmunitionConfig.Entries)
			{
				if (entry.LaunchType == SubLaunchType.Torpedo)
				{
					flag = true;
					if (text == null)
					{
						text = entry.FileName;
					}
				}
				if (entry.LaunchType == SubLaunchType.Sonobuoy)
				{
					flag2 = true;
				}
			}
			if (flag && text != null)
			{
				TrulyObservableCollection<ContextMenuItem> val = new TrulyObservableCollection<ContextMenuItem>();
				AddTorpedoDepthItem(val, obj, text, (AmmunitionParameters.SearchDepth)0, "Generic", "Default");
				AddTorpedoDepthItem(val, obj, text, (AmmunitionParameters.SearchDepth)1, "ContextMenu", "SetDepth_Shallow");
				AddTorpedoDepthItem(val, obj, text, (AmmunitionParameters.SearchDepth)2, "ContextMenu", "SetDepth_AboveLayer");
				AddTorpedoDepthItem(val, obj, text, (AmmunitionParameters.SearchDepth)3, "ContextMenu", "SetDepth_BelowLayer");
				AddTorpedoDepthItem(val, obj, text, (AmmunitionParameters.SearchDepth)4, "ContextMenu", "SetDepth_Deep");
				((Collection<ContextMenuItem>)(object)__result).Add(new ContextMenuItem("ContextMenu", "SearchDepth", val, (ICommand)null, (ReadOnlyReactiveProperty<bool>)null, (ReadOnlyReactiveProperty<bool>)null, (string)null, (string)null, (string)null, (string)null, (string)null));
			}
			if (flag2)
			{
				TrulyObservableCollection<ContextMenuItem> val2 = new TrulyObservableCollection<ContextMenuItem>();
				AddSonobuoyModeItem(val2, obj, (Bomb.SonobuoyDeployState)2, "AboveLayer");
				AddSonobuoyModeItem(val2, obj, (Bomb.SonobuoyDeployState)1, "BelowLayer");
				AddSonobuoyModeItem(val2, obj, (Bomb.SonobuoyDeployState)0, "Intermittent");
				string text2 = Singleton<LanguageResourceHandler>.Instance.getText("ContextMenu", "Mode", true, true);
				((Collection<ContextMenuItem>)(object)__result).Add(new ContextMenuItem(text2, val2, (ICommand)null, (ReadOnlyReactiveProperty<bool>)null, (ReadOnlyReactiveProperty<bool>)null, (string)null, (string)null, (string)null, (string)null, (string)null));
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("GetSalvoCommandsPostfix threw: " + ex);
		}
	}

	private static void AddTorpedoDepthItem(TrulyObservableCollection<ContextMenuItem> items, ObjectBase obj, string torpedoAmmo, AmmunitionParameters.SearchDepth depth, string labelSection, string labelKey)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Expected O, but got Unknown
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Expected O, but got Unknown
		if (!obj._searchDepthSettings.ContainsKey(torpedoAmmo))
		{
			obj._searchDepthSettings[torpedoAmmo] = new ReactiveProperty<AmmunitionParameters.SearchDepth>((AmmunitionParameters.SearchDepth)0, (IEqualityComparer<AmmunitionParameters.SearchDepth>)null);
		}
		ReadOnlyReactiveProperty<bool> val = ReactivePropertyExtensions.ToReadOnlyReactiveProperty<bool>(ObserveExtensions.ObserveEveryValueChanged<ReactiveProperty<AmmunitionParameters.SearchDepth>, bool>(obj._searchDepthSettings[torpedoAmmo], (Func<ReactiveProperty<AmmunitionParameters.SearchDepth>, bool>)((ReactiveProperty<AmmunitionParameters.SearchDepth> p) => p.Value == depth), (FrameCountType)0, false));
		DelegateCommand val2 = new DelegateCommand((Action<object>)delegate
		{
			//IL_004c: Unknown result type (might be due to invalid IL or missing references)
			if (!obj._searchDepthSettings.ContainsKey(torpedoAmmo))
			{
				obj._searchDepthSettings[torpedoAmmo] = new ReactiveProperty<AmmunitionParameters.SearchDepth>((AmmunitionParameters.SearchDepth)0, (IEqualityComparer<AmmunitionParameters.SearchDepth>)null);
			}
			obj._searchDepthSettings[torpedoAmmo].Value = depth;
		});
		((Collection<ContextMenuItem>)(object)items).Add(new ContextMenuItem(labelSection, labelKey, (TrulyObservableCollection<ContextMenuItem>)null, (ICommand)val2, (ReadOnlyReactiveProperty<bool>)null, val, (string)null, (string)null, (string)null, (string)null, (string)null));
	}

	private static void AddSonobuoyModeItem(TrulyObservableCollection<ContextMenuItem> items, ObjectBase obj, Bomb.SonobuoyDeployState state, string labelKey)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Expected O, but got Unknown
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Expected O, but got Unknown
		string text = Singleton<LanguageResourceHandler>.Instance.getText("ContextMenu", labelKey, true, true);
		ReadOnlyReactiveProperty<bool> val = ReactivePropertyExtensions.ToReadOnlyReactiveProperty<bool>(ObserveExtensions.ObserveEveryValueChanged<ReactiveProperty<Bomb.SonobuoyDeployState>, bool>(obj.SonoDeployState, (Func<ReactiveProperty<Bomb.SonobuoyDeployState>, bool>)((ReactiveProperty<Bomb.SonobuoyDeployState> s) => s.Value == state), (FrameCountType)0, false));
		DelegateCommand val2 = new DelegateCommand((Action<object>)delegate
		{
			//IL_000c: Unknown result type (might be due to invalid IL or missing references)
			obj.SonoDeployState.Value = state;
		});
		((Collection<ContextMenuItem>)(object)items).Add(new ContextMenuItem(text, (TrulyObservableCollection<ContextMenuItem>)null, (ICommand)val2, (ReadOnlyReactiveProperty<bool>)null, val, (string)null, (string)null, (string)null, (string)null, (string)null));
	}
}
