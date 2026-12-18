using System;
using SeaPower;

namespace SubAmmunitionMod;

internal static class FlightStageRef
{
	public static readonly WeaponBase.FlightStage DropFromAircraft = Get("DropFromAircraft");

	public static readonly WeaponBase.FlightStage TerminalApproach = Get("TerminalApproach");

	public static readonly WeaponBase.FlightStage Deployed = Get("Deployed");

	private static WeaponBase.FlightStage Get(string name)
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		return (WeaponBase.FlightStage)Enum.Parse(typeof(WeaponBase.FlightStage), name);
	}
}
