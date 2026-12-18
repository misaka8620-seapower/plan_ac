using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

internal sealed class SubAmmunitionSet
{
	public WeaponInstance HostWI;

	public WeaponBase HostWB;

	public bool HostWBResolved;

	public SubAmmunitionConfig Config;

	public List<SubAmmunitionEntry> Entries = new List<SubAmmunitionEntry>();

	public int State;

	public int Launched;

	public float NextLaunchTime;

	public bool WasLaunched;

	public bool Finished;

	public bool Created;

	public float LastDistanceCheck;

	public bool HostTypeResolved;

	public bool HostIsSubmarineCapable;

	public bool PendingCleanup;

	public float DoneTime;

	public bool DiveSuppressed;

	public float OriginalDiveDistance;

	public ObjectBase CapturedTarget;

	public GeoPosition? CapturedAim;

	public float CapturedVelocity;

	public GeoPosition? CircleCenter;

	public Vector3 CircleHeading;
}
