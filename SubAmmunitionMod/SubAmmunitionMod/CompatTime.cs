using System;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

internal static class CompatTime
{
	private static readonly PropertyInfo TimeProp;

	private static readonly PropertyInfo MissionTimeProp;

	private static readonly FieldInfo LaunchTimeField;

	public static float Now
	{
		get
		{
			if (TimeProp != null)
			{
				return Convert.ToSingle(TimeProp.GetValue(null));
			}
			if (MissionTimeProp != null)
			{
				return Convert.ToSingle(MissionTimeProp.GetValue(null));
			}
			return 0f;
		}
	}

	static CompatTime()
	{
		TimeProp = typeof(GameTime).GetProperty("time", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		MissionTimeProp = typeof(GameTime).GetProperty("missionElapsedTime", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		LaunchTimeField = AccessTools.Field(typeof(WeaponBase), "_launchTime");
	}

	public static float GetLaunchTime(WeaponBase wb)
	{
		if ((Object)(object)wb == (Object)null || LaunchTimeField == null)
		{
			return 0f;
		}
		try
		{
			return Convert.ToSingle(LaunchTimeField.GetValue(wb));
		}
		catch
		{
			return 0f;
		}
	}
}
