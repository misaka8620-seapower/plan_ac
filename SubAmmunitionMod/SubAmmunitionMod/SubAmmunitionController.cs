using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

internal static class SubAmmunitionController
{
	private static readonly ConditionalWeakTable<WeaponInstance, SubAmmunitionSet> Sets = new ConditionalWeakTable<WeaponInstance, SubAmmunitionSet>();

	private static readonly ConditionalWeakTable<WeaponInstance, DropPointData> DropPoints = new ConditionalWeakTable<WeaponInstance, DropPointData>();

	private static readonly MethodInfo MissileChangeState = AccessTools.Method(typeof(Missile), "changeState", new Type[1] { AccessTools.TypeByName("SeaPower.Missile+State") }, (Type[])null);

	private static readonly MethodInfo BombInitParams = AccessTools.Method(typeof(Bomb), "initParams", (Type[])null, (Type[])null);

	private static readonly FieldInfo BombGravityVec = AccessTools.Field(typeof(Bomb), "_gravityVec");

	private static readonly FieldInfo ObjectNationField = AccessTools.Field(typeof(ObjectBase), "_nation");

	private static readonly FieldInfo ObjectIniNameField = AccessTools.Field(typeof(ObjectBase), "_objectIniName");

	private static readonly PropertyInfo ObjectNameProp = AccessTools.Property(typeof(ObjectBase), "Name");

	private static readonly PropertyInfo ObjectNationProp = AccessTools.Property(typeof(ObjectBase), "Nation");

	private static readonly PropertyInfo GeoPosProp = AccessTools.Property(typeof(ObjectBase), "_geoPosition");

	private static readonly System.Random SpreadRng = new System.Random();

	private static readonly PropertyInfo TaskforceProp = AccessTools.Property(typeof(ObjectBase), "_taskforce");

	private static float _lastCleanupTime;

	private static readonly List<WeaponInstance> _cleanup = new List<WeaponInstance>();

	public static void RegisterSet(WeaponInstance hostWI, SubAmmunitionConfig config)
	{
		if (hostWI != null)
		{
			SubAmmunitionSet orCreateValue = Sets.GetOrCreateValue(hostWI);
			if (orCreateValue.HostWI == null)
			{
				orCreateValue.HostWI = hostWI;
				orCreateValue.Config = config;
			}
		}
	}

	public static void Register(WeaponInstance hostWI, WeaponInstance subWI, WeaponBase subWB, SubAmmunitionConfig.Entry cfg, SubAmmunitionConfig config)
	{
		if (hostWI != null && subWI != null && !((Object)(object)subWB == (Object)null))
		{
			SubAmmunitionSet orCreateValue = Sets.GetOrCreateValue(hostWI);
			if (orCreateValue.HostWI == null)
			{
				orCreateValue.HostWI = hostWI;
				orCreateValue.Config = config;
			}
			orCreateValue.Entries.Add(new SubAmmunitionEntry
			{
				WI = subWI,
				WB = subWB,
				Cfg = cfg
			});
		}
	}

	public static bool ShouldHoldLevelFlight(WeaponBase wb)
	{
		if ((Object)(object)wb == (Object)null || wb._weaponInstance == null)
		{
			return false;
		}
		if (!Sets.TryGetValue(wb._weaponInstance, out var value))
		{
			return false;
		}
		if (value.Config == null || !value.Config.ForceLevelFlight)
		{
			return false;
		}
		// 只在"已触发释放"（State 1）之后才保持高度。
		// State 0 覆盖整段飞行（发射→爬升→终端高度→进入终端段），此时必须放行，
		// 否则从出膛起就拦住 changeState(TerminalApproach)：导弹进不了终端段、
		// 到不了 ini 里的终端高度，只会卡着爬升姿态一路平飞。
		return value.State == 1;
	}

	public static SubAmmunitionSet GetSet(WeaponInstance hostWI)
	{
		if (hostWI == null)
		{
			return null;
		}
		if (!Sets.TryGetValue(hostWI, out var value))
		{
			return null;
		}
		return value;
	}

	public static void TickAll()
	{
		float now = CompatTime.Now;
		// 间隔必须大于 Tick 里的延迟清理时限（release+20s），否则 PendingCleanup 的 set
		// 会在超时前就被回收，那个 "CLEANUP timeout" 分支就永远跑不到（原来的 15s 就是这样）。
		if (now - _lastCleanupTime > 30f)
		{
			_lastCleanupTime = now;
			_cleanup.Clear();
			foreach (KeyValuePair<WeaponInstance, SubAmmunitionSet> item in (IEnumerable<KeyValuePair<WeaponInstance, SubAmmunitionSet>>)Sets)
			{
				// PendingCleanup 的 set 必须留着，交给 Tick 去等到超时/触海；
				// 只回收"已结束且不需要延迟清理"的。
				if (item.Value.Finished && !item.Value.PendingCleanup)
				{
					_cleanup.Add(item.Key);
				}
			}
			foreach (WeaponInstance item2 in _cleanup)
			{
				Sets.Remove(item2);
			}
		}
		foreach (KeyValuePair<WeaponInstance, SubAmmunitionSet> item3 in (IEnumerable<KeyValuePair<WeaponInstance, SubAmmunitionSet>>)Sets)
		{
			try
			{
				Tick(item3.Key, item3.Value);
			}
			catch (Exception ex)
			{
				SubAmmunitionDebug.Key("Tick threw: " + ex);
			}
		}
	}

	private static void Tick(WeaponInstance hostWI, SubAmmunitionSet set)
	{
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_035d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0399: Unknown result type (might be due to invalid IL or missing references)
		//IL_0255: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bd: Unknown result type (might be due to invalid IL or missing references)
		if (set.Finished)
		{
			if (!set.PendingCleanup || !set.Config.Disappear)
			{
				return;
			}
			// 宿主已销毁（假 null，游戏自己清掉了）→ 收尾，让 TickAll 能回收这个 set。
			// 原实现把这个分支并在上面那个 return 条件里，结果 set 会永远卡在 Sets 里。
			if ((Object)(object)set.HostWB == (Object)null)
			{
				set.PendingCleanup = false;
				return;
			}
			try
			{
				if (((Component)set.HostWB).transform.position.y <= 0f)
				{
					set.PendingCleanup = false;
					((ObjectBase)set.HostWB).destroyObject(true, false, (TacView.TCEvent)5);
					SubAmmunitionDebug.Key("CLEANUP hit sea host=" + ((object)set.HostWB).GetType().Name);
				}
				else if (CompatTime.Now - set.DoneTime > 20f)
				{
					set.PendingCleanup = false;
					((ObjectBase)set.HostWB).destroyObject(true, false, (TacView.TCEvent)5);
					SubAmmunitionDebug.Key("CLEANUP timeout host=" + ((object)set.HostWB).GetType().Name + " disappear=True (release+20s)");
				}
				return;
			}
			catch (Exception ex)
			{
				SubAmmunitionDebug.Key("Cleanup threw: " + ex);
				return;
			}
		}
		if (!set.HostWBResolved)
		{
			set.HostWB = (((Object)(object)hostWI._object != (Object)null) ? hostWI._object.GetComponent<WeaponBase>() : null);
			if ((Object)(object)set.HostWB == (Object)null)
			{
				return;
			}
			set.HostWBResolved = true;
			foreach (SubAmmunitionEntry entry in set.Entries)
			{
				if (!((Object)(object)entry.WB == (Object)null))
				{
					entry.WB._launchPlatform = (ObjectBase)(((Object)(object)set.HostWB._launchPlatform != (Object)null) ? ((object)set.HostWB._launchPlatform) : ((object)set.HostWB));
					if (entry.WB.getSeeker() == null && entry.WB._ap != null)
					{
						entry.WB.initSeeker(entry.WB._ap._guidanceType);
					}
					SubAmmunitionCreation.EnsureSoundHandler(entry.WB);
					SubAmmunitionCreation.EnsureSensorData(entry.WB);
				}
			}
			object[] obj = new object[5]
			{
				((object)set.HostWB).GetType().Name,
				hostWI._weaponFile,
				null,
				null,
				null
			};
			GameObject @object = hostWI._object;
			obj[2] = ((@object != null) ? new int?(((Object)@object).GetInstanceID()) : null);
			obj[3] = ((Component)set.HostWB).transform.position;
			obj[4] = set.HostWB.isLaunched();
			SubAmmunitionDebug.Key(string.Format("HOST resolved type={0} file={1} obj={2} pos={3} launched={4}", obj));
		}
		WeaponBase hostWB = set.HostWB;
		if (!set.HostTypeResolved)
		{
			set.HostTypeResolved = true;
			set.HostIsSubmarineCapable = hostWB is Torpedo || IsAirDepthChargeHost(hostWB);
			if (set.HostIsSubmarineCapable)
			{
				SubAmmunitionDebug.Key("HOST submarine-capable type=" + ((object)hostWB).GetType().Name + " —— 水下可投放 torpedo");
			}
		}
		ApplyForceLevelFlight(hostWB, set);
		if ((Object)(object)hostWB == (Object)null || ((ObjectBase)hostWB).IsDestroyed)
		{
			float num = (((Object)(object)hostWB != (Object)null) ? ((Component)hostWB).transform.position.y : 0f);
			set.Finished = true;
			SubAmmunitionDebug.Key($"ABORT host gone/destroyed file={hostWI._weaponFile} y={num:F2} state={set.State} launched={set.Launched}");
			return;
		}
		if (((Component)hostWB).transform.position.y < 0f && !set.HostIsSubmarineCapable)
		{
			set.Finished = true;
			SubAmmunitionDebug.Key($"ABORT host underwater file={hostWI._weaponFile} y={((Component)hostWB).transform.position.y:F2} state={set.State} launched={set.Launched}");
			return;
		}
		switch (set.State)
		{
		case 0:
			TickPending(hostWB, set);
			break;
		case 1:
			TickReleasing(hostWB, set);
			break;
		case 2:
			Finish(hostWB, set);
			break;
		}
	}

	private static bool IsAirDepthChargeHost(WeaponBase host)
	{
		try
		{
			if ((Object)(object)host == (Object)null || host._ap == null || string.IsNullOrEmpty(host._ap._ammunitionFileName))
			{
				return false;
			}
			return SubAmmunitionConfig.ReadGeneralValue(host._ap._ammunitionFileName, "Type").Equals("airdepthcharge", StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static void ApplyForceLevelFlight(WeaponBase host, SubAmmunitionSet set)
	{
		if (set.DiveSuppressed || set.Config == null || !set.Config.ForceLevelFlight || (set.State != 0 && set.State != 1))
		{
			return;
		}
		Missile val = (Missile)(object)((host is Missile) ? host : null);
		if (val == null || ((WeaponBase)val)._ap == null)
		{
			return;
		}
		// 母弹还挂在挂架上（set.State 在挂弹时就已是 0）时绝不能动航路点：
		// 未发射状态下 CreateWaypoints() 会按"还没有航路"重建，出膛后模型姿态与实际
		// 轨迹就脱节了（表现为模型保持爬升抬头、实际却平飞）。
		if (!host.isLaunched())
		{
			return;
		}
		float originalDiveDistance = ((WeaponBase)val)._ap._terminalDiveDistance;
		set.OriginalDiveDistance = originalDiveDistance;
		if (originalDiveDistance <= 0f)
		{
			// 本来就是 0（ini 里 TerminalDiveDistance=0，母弹本来就不俯冲）：
			// 改 0 等于没改，却会白白触发一次航路点重建，所以这里直接标记完成、不碰航路。
			set.DiveSuppressed = true;
			return;
		}
		((WeaponBase)val)._ap._terminalDiveDistance = 0f;
		set.DiveSuppressed = true;
		try
		{
			val.CreateWaypoints();
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("ApplyForceLevelFlight CreateWaypoints threw: " + ex);
		}
		SubAmmunitionDebug.Key($"FORCE_LEVEL host={((object)host).GetType().Name} diveDist={set.OriginalDiveDistance:F2}->0");
	}

	private static void RestoreForceLevelFlight(WeaponBase host, SubAmmunitionSet set)
	{
		if (set.DiveSuppressed)
		{
			Missile val = (Missile)(object)((host is Missile) ? host : null);
			if (val != null && ((WeaponBase)val)._ap != null)
			{
				((WeaponBase)val)._ap._terminalDiveDistance = set.OriginalDiveDistance;
			}
			set.DiveSuppressed = false;
		}
	}

	private static void TickPending(WeaponBase host, SubAmmunitionSet set)
	{
		//IL_083c: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_026a: Unknown result type (might be due to invalid IL or missing references)
		//IL_051e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0309: Unknown result type (might be due to invalid IL or missing references)
		//IL_055d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0562: Unknown result type (might be due to invalid IL or missing references)
		//IL_0571: Unknown result type (might be due to invalid IL or missing references)
		//IL_0576: Unknown result type (might be due to invalid IL or missing references)
		//IL_05dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_05e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0613: Unknown result type (might be due to invalid IL or missing references)
		//IL_0615: Unknown result type (might be due to invalid IL or missing references)
		//IL_0604: Unknown result type (might be due to invalid IL or missing references)
		//IL_0609: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_05c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_05cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_05d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_06e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_06e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_06e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_076e: Unknown result type (might be due to invalid IL or missing references)
		if (!host.isLaunched())
		{
			set.WasLaunched = false;
			return;
		}
		if (!set.WasLaunched)
		{
			set.WasLaunched = true;
			SubAmmunitionDebug.Key(string.Format("LAUNCHED host={0} file={1} pos={2} y={3:F2} t={4:F1}", ((object)host).GetType().Name, (host._ap != null) ? host._ap._ammunitionFileName : "?", ((Component)host).transform.position, ((Component)host).transform.position.y, CompatTime.Now));
		}
		if (CompatTime.Now - set.LastDistanceCheck < 0.2f)
		{
			return;
		}
		set.LastDistanceCheck = CompatTime.Now;
		float triggerDistance = set.Config.TriggerDistance;
		float triggerTime = set.Config.TriggerTime;
		bool triggerTimeSet = set.Config.TriggerTimeSet;
		bool flag = !triggerTimeSet && set.Config.TriggerDistSet;
		bool flag2 = !triggerTimeSet && !flag && set.Config.TriggerHeight > 0f;
		bool flag3 = !triggerTimeSet && !flag && !flag2;
		float num = Utils.heightInFeetToUnity(set.Config.TriggerHeight);
		float altitudeOverSurface = ((ObjectBase)host).AltitudeOverSurface;
		float num2 = DistanceToAimNm(host, set.Config.IgnoreSubAmmoHeightDifferenceForTargetDist);
		float num3 = CompatTime.Now - Math.Max(CompatTime.GetLaunchTime(host), 0f);
		float triggerMinTime = set.Config.TriggerMinTime;
		bool flag4 = flag && num2 <= triggerDistance;
		bool flag5 = triggerTimeSet && num3 >= triggerTime;
		bool flag6 = flag2 && altitudeOverSurface <= num;
		bool flag7 = num3 >= triggerMinTime && (flag3 || flag5 || flag4 || flag6);
		SubAmmunitionDebug.Trace(string.Format("PEND host={0} pos={1} dist={2:F3}nm ft={3:F2}s minT={4:F2} tSet={5} dSet={6} hSet={7} imm={8} agl={9:F0}ft release={10}", (host._ap != null) ? host._ap._ammunitionFileName : "?", ((Component)host).transform.position, num2, num3, triggerMinTime, triggerTimeSet, flag, flag2, flag3, altitudeOverSurface * 220.4726f, flag7));
		if (set.HostIsSubmarineCapable && ((Component)host).transform.position.y < 0f && (set.Config.Entries.Count <= 0 || set.Config.Entries[0].LaunchType != SubLaunchType.Torpedo))
		{
			string arg = ((set.Config.Entries.Count > 0) ? set.Config.Entries[0].LaunchType.ToString() : "empty");
			set.Finished = true;
			SubAmmunitionDebug.Key($"BLOCK_UNDERWATER host={((object)host).GetType().Name} y={((Component)host).transform.position.y:F2} subType={arg} —— 水下只放行 torpedo，放弃投放");
			return;
		}
		if (!set.Created)
		{
			if (!flag7)
			{
				return;
			}
			SubAmmunitionCreation.CreateAll(set.HostWI, set.Config);
			set.Created = true;
			foreach (SubAmmunitionEntry entry in set.Entries)
			{
				if (!((Object)(object)entry.WB == (Object)null))
				{
					entry.WB._launchPlatform = (ObjectBase)(((Object)(object)host._launchPlatform != (Object)null) ? ((object)host._launchPlatform) : ((object)host));
					if (entry.WB.getSeeker() == null && entry.WB._ap != null)
					{
						entry.WB.initSeeker(entry.WB._ap._guidanceType);
					}
					SubAmmunitionCreation.EnsureSoundHandler(entry.WB);
					SubAmmunitionCreation.EnsureSensorData(entry.WB);
				}
			}
		}
		if (!flag7)
		{
			return;
		}
		if (triggerTimeSet && flag5)
		{
			SubAmmunitionDebug.Key($"TRIGGER_TIME host={((object)host).GetType().Name} t={num3:F1}s >= {triggerTime:F1}s dist={num2:F2}nm");
		}
		else if (flag && flag4)
		{
			SubAmmunitionDebug.Key($"TRIGGER_DIST host={((object)host).GetType().Name} dist={num2:F2}nm <= {triggerDistance:F2}nm t={num3:F1}s >= minTriggerTime={triggerMinTime:F2}s");
		}
		else if (flag2 && flag6)
		{
			SubAmmunitionDebug.Key($"TRIGGER_HEIGHT host={((object)host).GetType().Name} agl={altitudeOverSurface * 220.4726f:F0}ft <= {set.Config.TriggerHeight:F0}ft");
		}
		set.State = 1;
		set.Launched = 0;
		set.NextLaunchTime = CompatTime.Now;
		set.CapturedTarget = (set.Config.InheritTarget ? host.CurrentIntendedTargetObject : null);
		set.CapturedAim = host.AimPointGeoPosition;
		set.CapturedVelocity = ((ObjectBase)host)._velocityInKnots;
		if (!string.IsNullOrEmpty(set.Config.MainMesh))
		{
			SwitchHostMesh(host, set.Config.MainMesh);
		}
		GeoPosition aimPointGeoPosition = host.AimPointGeoPosition;
		set.CircleCenter = null;
		set.CircleHeading = Vector3.zero;
		if (set.Config.Spread > 0f)
		{
			try
			{
				if ((Object)(object)set.CapturedTarget != (Object)null && GeoPosProp != null && GeoPosProp.GetValue(set.CapturedTarget) is GeoPosition value)
				{
					set.CircleCenter = value;
				}
				Vector3 val = ((ObjectBase)host)._velocityVecInUnity;
				val.y = 0f;
				if (val.sqrMagnitude < 1E-06f)
				{
					val = ((Component)host).transform.forward;
				}
				val.Normalize();
				set.CircleHeading = val;
				float num4 = 0f;
				if (set.Entries.Count > 0 && set.Entries[0].WI != null && set.Entries[0].WI._ap != null)
				{
					num4 = set.Entries[0].WI._ap._seekerFOV;
				}
				float num5 = ((set.Config.SpreadAngle > 0f) ? (set.Config.SpreadAngle * 0.5f) : 0f);
				float num6 = ((num4 > 0f) ? Math.Min(num5, num4 * 0.5f) : num5);
				if (set.Config.SpreadAngle >= 360f)
				{
					num6 = 180f;
				}
				GeoPosition valueOrDefault = set.CircleCenter.GetValueOrDefault(aimPointGeoPosition);
				SubAmmunitionDebug.Key($"SPREAD_CENTER target={(Object)(object)set.CapturedTarget != (Object)null} centerLat={valueOrDefault.Latitude:F4} centerLon={valueOrDefault.Longitude:F4} aimLat={aimPointGeoPosition.Latitude:F4} aimLon={aimPointGeoPosition.Longitude:F4} angle={set.Config.SpreadAngle} seekerFOV={num4} effHalf={num6} heading={val}");
			}
			catch (Exception ex)
			{
				SubAmmunitionDebug.Key("SPREAD_CENTER threw: " + ex);
			}
		}
		SubAmmunitionDebug.Key($"RELEASE host={((object)host).GetType().Name} file={set.HostWI._weaponFile} dist={num2:F2}nm distTrigger={triggerDistance:F2}nm minTriggerTime={triggerMinTime:F2}s time={num3:F1}s timeTrigger={triggerTime:F1}s height={altitudeOverSurface * 220.4726f:F0}ft heightTrigger={set.Config.TriggerHeight:F0}ft target={(Object)(object)set.CapturedTarget != (Object)null} hostPos={((Component)host).transform.position} aimLat={aimPointGeoPosition.Latitude:F4} aimLon={aimPointGeoPosition.Longitude:F4}");
	}

	private static void TickReleasing(WeaponBase host, SubAmmunitionSet set)
	{
		float now = CompatTime.Now;
		while (set.Launched < set.Entries.Count && now >= set.NextLaunchTime)
		{
			SubAmmunitionEntry entry = set.Entries[set.Launched];
			LaunchOne(host, set, entry);
			set.Launched++;
			set.NextLaunchTime = now + set.Config.DelayBetween;
		}
		if (set.Launched >= set.Entries.Count)
		{
			set.State = 2;
		}
	}

	private static void LaunchOne(WeaponBase host, SubAmmunitionSet set, SubAmmunitionEntry entry)
	{
		//IL_0a28: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a2a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a49: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a4e: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a56: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b0c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0aaf: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bb6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bc3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bd3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c0a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c0f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c22: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c27: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ee: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c4f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0217: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c63: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c8d: Unknown result type (might be due to invalid IL or missing references)
		//IL_026a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0261: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ccc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cdf: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cf2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cfd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d02: Unknown result type (might be due to invalid IL or missing references)
		//IL_026f: Unknown result type (might be due to invalid IL or missing references)
		//IL_029e: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0541: Unknown result type (might be due to invalid IL or missing references)
		//IL_0546: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_05e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_05e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0310: Unknown result type (might be due to invalid IL or missing references)
		//IL_0312: Unknown result type (might be due to invalid IL or missing references)
		//IL_0317: Unknown result type (might be due to invalid IL or missing references)
		//IL_0319: Unknown result type (might be due to invalid IL or missing references)
		//IL_031e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0323: Unknown result type (might be due to invalid IL or missing references)
		//IL_0328: Unknown result type (might be due to invalid IL or missing references)
		//IL_032d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0331: Unknown result type (might be due to invalid IL or missing references)
		//IL_0336: Unknown result type (might be due to invalid IL or missing references)
		//IL_033e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0340: Unknown result type (might be due to invalid IL or missing references)
		//IL_035a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0361: Unknown result type (might be due to invalid IL or missing references)
		//IL_0309: Unknown result type (might be due to invalid IL or missing references)
		//IL_030e: Unknown result type (might be due to invalid IL or missing references)
		//IL_05fc: Unknown result type (might be due to invalid IL or missing references)
		//IL_05fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0600: Unknown result type (might be due to invalid IL or missing references)
		//IL_0605: Unknown result type (might be due to invalid IL or missing references)
		//IL_0536: Unknown result type (might be due to invalid IL or missing references)
		//IL_053b: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f0: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_05f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_05f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_05f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_05b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_05b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0420: Unknown result type (might be due to invalid IL or missing references)
		//IL_0417: Unknown result type (might be due to invalid IL or missing references)
		//IL_059f: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_043a: Unknown result type (might be due to invalid IL or missing references)
		//IL_043f: Unknown result type (might be due to invalid IL or missing references)
		//IL_076a: Unknown result type (might be due to invalid IL or missing references)
		//IL_076f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0776: Unknown result type (might be due to invalid IL or missing references)
		//IL_077b: Unknown result type (might be due to invalid IL or missing references)
		//IL_045d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0465: Unknown result type (might be due to invalid IL or missing references)
		//IL_0472: Unknown result type (might be due to invalid IL or missing references)
		//IL_0477: Unknown result type (might be due to invalid IL or missing references)
		//IL_047c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0484: Unknown result type (might be due to invalid IL or missing references)
		//IL_0489: Unknown result type (might be due to invalid IL or missing references)
		//IL_078c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0791: Unknown result type (might be due to invalid IL or missing references)
		//IL_0799: Unknown result type (might be due to invalid IL or missing references)
		//IL_079e: Unknown result type (might be due to invalid IL or missing references)
		//IL_07b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_07ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_07da: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_04c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_04f7: Unknown result type (might be due to invalid IL or missing references)
		//IL_06f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0703: Unknown result type (might be due to invalid IL or missing references)
		//IL_09d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_09d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_09dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_09e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_09e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_09f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_09fb: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			WeaponBase val = entry.WB;
			GameObject val2 = ((entry.WI != null) ? entry.WI._object : null);
			SubLaunchType subLaunchType = ((entry.Cfg != null) ? entry.Cfg.LaunchType : SubLaunchType.Bomb);
			bool flag = ((Component)host).transform.position.y < 0f;
			if ((Object)(object)val == (Object)null || (Object)(object)val2 == (Object)null)
			{
				SubAmmunitionDebug.Key($"LAUNCH recreate launched={set.Launched} wbNull={(Object)(object)val == (Object)null} wiNull={entry.WI == null} wbId={(((Object)(object)val != (Object)null) ? ((Object)val).GetInstanceID() : (-1))} wiId={((entry.WI != null && (Object)(object)entry.WI._object != (Object)null) ? ((Object)entry.WI._object).GetInstanceID() : (-1))}");
				val = RecreateSub(entry.Cfg, host);
				if ((Object)(object)val == (Object)null)
				{
					SubAmmunitionDebug.Key($"LAUNCH recreate FAILED launched={set.Launched} cfg={entry.Cfg?.FileName}");
					return;
				}
				entry.WB = val;
				entry.WI = val.getWeaponInstance();
				val2 = ((entry.WI != null) ? entry.WI._object : null);
				if ((Object)(object)val2 == (Object)null)
				{
					return;
				}
			}
			if (val._ap == null && entry.WI != null)
			{
				val._ap = entry.WI._ap;
			}
			if (val.getSeeker() == null && val._ap != null)
			{
				val.initSeeker(val._ap._guidanceType);
			}
			val2.transform.SetParent((Transform)null, true);
			Vector3 val3 = ((entry.Cfg != null) ? ((Component)host).transform.TransformPoint(entry.Cfg.Offset) : ((Component)host).transform.position);
			if (val3.y < 0f && (!flag || subLaunchType != SubLaunchType.Torpedo))
			{
				val3.y = 0f;
			}
			val2.transform.position = val3;
			val2.SetActive(true);
			ObjectBase val4 = null;
			switch (subLaunchType)
			{
			case SubLaunchType.Torpedo:
				val4 = set.CapturedTarget;
				break;
			default:
				if (set.Config.InheritTarget)
				{
					val4 = set.CapturedTarget;
				}
				break;
			case SubLaunchType.Sonobuoy:
				break;
			}
			GeoPosition val5 = (GeoPosition)(((GeoPosition?)set.CapturedAim) ?? host.AimPointGeoPosition);
			Vector3? val6 = null;
			Vector3 val7;
			Vector3 val10;
			switch (subLaunchType)
			{
			case SubLaunchType.Sonobuoy:
				val7 = ComputeBallisticImpact(host, val, set.Config.DropRatio);
				break;
			case SubLaunchType.Bomb:
			case SubLaunchType.ParachuteBomb:
			{
				Vector3 val8 = ((entry.Cfg != null) ? entry.Cfg.EjectVelocityVector : Vector3.zero);
				if (val8.sqrMagnitude > 1E-06f)
				{
					Vector3 val9 = ((ObjectBase)host)._velocityVecInUnity;
					val9.y = 0f;
					if (val9.sqrMagnitude < 1E-06f)
					{
						val9 = ((Component)host).transform.forward;
					}
					val10 = Quaternion.LookRotation(val9) * Quaternion.Euler(val8) * Vector3.forward;
					Vector3 normalized = val10.normalized;
					((Component)val).transform.rotation = Quaternion.LookRotation(normalized);
					SubAmmunitionDebug.Key($"EJECT_ROTATE bomb #{set.Launched} euler={val8} dir={normalized}");
				}
				if (set.Config.EjectVelocityEnabled && val._ap != null)
				{
					float num = (float)((double)set.Config.EjectVelocityMin + SpreadRng.NextDouble() * (double)(set.Config.EjectVelocityMax - set.Config.EjectVelocityMin));
					val._ap._ejectVelocity = num;
					SubAmmunitionDebug.Key($"EJECT_SPEED bomb #{set.Launched} speed={num:F1}kt");
				}
				if (subLaunchType == SubLaunchType.ParachuteBomb)
				{
					Vector3 velocityVecInUnity = ((ObjectBase)host)._velocityVecInUnity;
					velocityVecInUnity.y = 0f;
					Vector3 val11 = ((velocityVecInUnity.sqrMagnitude > 1E-06f) ? velocityVecInUnity.normalized : ((Component)host).transform.forward);
					float parachuteSpeed = set.Config.ParachuteSpeed;
					Vector3 val12 = val11 * (parachuteSpeed * 0.0076554087f);
					float num2 = ((val._ap != null) ? val._ap._ejectVelocity : 0f);
					Vector3 val13 = val12 + ((Component)val).transform.forward * (num2 * 0.0076554087f);
					Vector3 val14 = default(Vector3);
					float num3 = default(float);
					val7 = ((!Ballistics.GetEstimatedBombImpactPoint(((Component)host).transform.position, val13, 0.1458332f, 0f, out val14, out num3)) ? ((Component)host).transform.position : val14);
					val7.y = 0f;
					val6 = val12;
					SubAmmunitionDebug.Key($"PARACHUTE_IMPACT launched={set.Launched} bearing={val7} ejectKt={num2:F1} vImp={val13} knots={parachuteSpeed}");
				}
				else
				{
					val7 = ComputeBallisticImpact(host, val, set.Config.DropRatio);
				}
				break;
			}
			default:
				val7 = val5.ToUnity();
				break;
			}
			if (set.Config.Spread > 0f && (subLaunchType == SubLaunchType.Missile || subLaunchType == SubLaunchType.Torpedo || subLaunchType == SubLaunchType.Rocket))
			{
				val4 = null;
				float seekerFOV = ((entry.WI != null && entry.WI._ap != null) ? entry.WI._ap._seekerFOV : 0f);
				if (subLaunchType == SubLaunchType.Torpedo && !flag)
				{
					val5 = ComputeTorpedoSpreadAim(set, val5, seekerFOV);
				}
				else
				{
					val7 = ComputeMissileSpreadBearing(set, val5, seekerFOV);
				}
			}
			if (set.Config.CEP > 0f && subLaunchType != SubLaunchType.Sonobuoy)
			{
				val4 = null;
				Vector3 val15 = Utils.calculateDeviationVector(MetersToUnity(set.Config.CEP));
				if (subLaunchType == SubLaunchType.Torpedo && !flag)
				{
					// 0.8.7：OffsetVector→OffsetByGridVector；旧 x=纬度/新 z=北，需交换 x/z
					val5 = val5.OffsetByGridVector(new Vector3(val15.z, val15.y, val15.x));
				}
				else
				{
					val7 += val15;
				}
			}
			if ((subLaunchType == SubLaunchType.Torpedo || val is Torpedo) && !flag)
			{
				if (host._weaponInstance != null && host._weaponInstance._submunition == null && val.getWeaponInstance() != null)
				{
					host._weaponInstance._submunition = val.getWeaponInstance();
				}
				val._launchPlatform = (ObjectBase)(((Object)(object)host._launchPlatform != (Object)null) ? ((object)host._launchPlatform) : ((object)host));
				ObjectBase obj = (ObjectBase)(((Object)(object)host._launchPlatform != (Object)null) ? ((object)host._launchPlatform) : ((object)host));
				if (TaskforceProp != null)
				{
					object value = TaskforceProp.GetValue(obj);
					if (value != null)
					{
						TaskforceProp.SetValue(val, value);
					}
				}
				AmmunitionParameters val16 = ((entry.WI != null) ? entry.WI._ap : null) ?? val._ap;
				if (val16 == null)
				{
					SubAmmunitionDebug.Key("LAUNCH torpedo skip: _ap null file=" + entry.Cfg?.FileName);
					return;
				}
				((Torpedo)val).ASROC_Launch(host, val16, val4, val5, set.CapturedVelocity, false);
			}
			else
			{
				bool flag2 = (subLaunchType == SubLaunchType.Torpedo || val is Torpedo) && flag;
				val._launchPlatform = (ObjectBase)(flag2 ? host : (((Object)(object)host._launchPlatform != (Object)null) ? ((object)host._launchPlatform) : ((object)host)));
				val._isSubmunition = true;
				val._parentWeapon = host;
				((ObjectBase)val)._velocityInKnots = ((ObjectBase)host)._velocityInKnots;
				((ObjectBase)val)._velocityVecInUnity = ((ObjectBase)host)._velocityVecInUnity;
				val._moveOfLaunchPlatform = ((ObjectBase)host)._velocityVecInUnity;
				if (val6.HasValue)
				{
					((ObjectBase)val)._velocityVecInUnity = val6.Value;
					WeaponBase obj2 = val;
					val10 = val6.Value;
					((ObjectBase)obj2)._velocityInKnots = val10.magnitude / 0.0076554087f;
					WeaponBase obj3 = val;
					val10 = val6.Value;
					((ObjectBase)obj3)._velocityInUnity = val10.magnitude;
					SubAmmunitionDebug.Key($"INJECT_VEL launched={set.Launched} vel={val6.Value} knots={((ObjectBase)val)._velocityInKnots:F1}");
				}
				if (TaskforceProp != null)
				{
					object value2 = TaskforceProp.GetValue(host);
					if (value2 != null)
					{
						TaskforceProp.SetValue(val, value2);
					}
				}
				ObjectBase val17 = (ObjectBase)(((Object)(object)host._launchPlatform != (Object)null) ? ((object)host._launchPlatform) : ((object)host));
				string text = null;
				if (ObjectNationField != null)
				{
					text = ObjectNationField.GetValue(val17) as string;
				}
				if (string.IsNullOrEmpty(text))
				{
					text = val17.getNation();
				}
				if (!string.IsNullOrEmpty(text))
				{
					if (ObjectNationField != null && string.IsNullOrEmpty(ObjectNationField.GetValue(val) as string))
					{
						ObjectNationField.SetValue(val, text);
					}
					((ObjectBase)val).setNation(text);
					SubAmmunitionDebug.Key("NATION host=" + ((ObjectBase)host).getNation() + " src=" + (((Object)(object)val17 != (Object)null) ? val17.getNation() : "null") + " set=" + text + " wb=" + ((ObjectBase)val).getNation());
				}
				if (ObjectIniNameField != null && string.IsNullOrEmpty(ObjectIniNameField.GetValue(val) as string))
				{
					ObjectIniNameField.SetValue(val, entry.Cfg?.FileName);
				}
				if (ObjectNameProp != null)
				{
					string name = ((!string.IsNullOrEmpty(val._ap?._displayedName)) ? val._ap._displayedName : (entry.Cfg?.FileName ?? ""));
					SetObjectName((ObjectBase)(object)val, name);
				}
				if (subLaunchType == SubLaunchType.Sonobuoy)
				{
					Bomb val18 = (Bomb)(object)((val is Bomb) ? val : null);
					if (val18 != null)
					{
						val18._mountObject = ((Component)host).gameObject;
					}
				}
				EnsureBombGravity(val);
				try
				{
					GeoPosition val19 = Utils.worldPositionFromUnityToLongLat(val7, Globals._currentCenterTile);
					((ObjectBase)val).setGeoPosition(val19);
					if (entry.WI != null)
					{
						RecordDropPoint(entry.WI, val7, val19);
					}
				}
				catch (Exception ex)
				{
					SubAmmunitionDebug.Key("setGeoPosition threw: " + ex);
				}
				val.Container_Launch(val4, val7, Vector3.zero, host._weaponSystem);
				val._isSubmunition = true;
				val._parentWeapon = host;
				if (val._flightStage != FlightStageRef.TerminalApproach)
				{
					val._flightStage = FlightStageRef.DropFromAircraft;
				}
				if (val._ap == null)
				{
					val._ap = ((entry.WI != null) ? entry.WI._ap : null);
				}
				if (val._weaponInstance == null)
				{
					val._weaponInstance = entry.WI;
				}
				if (val.getSeeker() == null && val._ap != null)
				{
					val.initSeeker(val._ap._guidanceType);
				}
				if ((Object)(object)val._launchPlatform == (Object)null)
				{
					val._launchPlatform = (ObjectBase)(((Object)(object)host._launchPlatform != (Object)null) ? ((object)host._launchPlatform) : ((object)host));
				}
				SubAmmunitionCreation.EnsureSoundHandler(val);
				SubAmmunitionCreation.EnsureSensorData(val);
				SubAmmunitionDebug.Key($"LAUNCH post launched={set.Launched} fs={val._flightStage} ap={val._ap != null} wi={val._weaponInstance != null} lp={(Object)(object)val._launchPlatform != (Object)null}");
			}
			SubAmmunitionCreation.EnableColliders(entry.WI);
			SubAmmunitionCreation.EnsureWeaponMeshVisible(val);
			object[] obj4 = new object[15]
			{
				set.Launched,
				entry.WI._weaponFile,
				((object)val).GetType().Name,
				(Object)(object)val4 != (Object)null,
				((Component)host).transform.position,
				val7,
				val2.transform.position,
				GeoPosDbg(val),
				val5.Latitude,
				val5.Longitude,
				null,
				null,
				null,
				null,
				null
			};
			GeoPosition aimPointGeoPosition = val.AimPointGeoPosition;
			obj4[10] = aimPointGeoPosition.Latitude;
			aimPointGeoPosition = val.AimPointGeoPosition;
			obj4[11] = aimPointGeoPosition.Longitude;
			obj4[12] = (object)(AmmunitionParameters.SearchDepth)((val._ap == null) ? (-1) : ((int)val._ap.SearchDepthSetting.Value));
			obj4[13] = ((ObjectBase)val).SonoDeployState.Value;
			obj4[14] = (object)(Bomb.SonobuoyDeployState)((!((Object)(object)host._launchPlatform != (Object)null)) ? (-1) : ((int)host._launchPlatform.SonoDeployState.Value));
			SubAmmunitionDebug.Key(string.Format("LAUNCH #{0} file={1} type={2} target={3} hostPos={4} bearing={5} at={6} geo={7} aimLat={8:F4} aimLon={9:F4} navLat={10:F4} navLon={11:F4} depth={12} sono={13} platSono={14}", obj4));
			MeshRenderer componentInChildren = val2.GetComponentInChildren<MeshRenderer>(true);
			SubAmmunitionDebug.Key($"SPAWN #{set.Launched} pos={val2.transform.position} host={((Component)host).transform.position} rel={val2.transform.position - ((Component)host).transform.position} objActive={val2.activeSelf} rend={(Object)(object)componentInChildren != (Object)null && ((Renderer)componentInChildren).enabled}");
		}
		catch (Exception ex2)
		{
			SubAmmunitionDebug.Key("LaunchOne threw: " + ex2);
		}
	}

	private static GeoPosition ComputeTorpedoSpreadAim(SubAmmunitionSet set, GeoPosition fallbackAim, float seekerFOV)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_006f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_008e: Unknown result type (might be due to invalid IL or missing references)
		GeoPosition valueOrDefault = set.CircleCenter.GetValueOrDefault(fallbackAim);
		if (set.Config.SpreadAngle <= 0f)
		{
			return fallbackAim;
		}
		float num = ComputeSpreadTheta(set, seekerFOV);
		Vector3 val = ((set.CircleHeading.sqrMagnitude > 1E-06f) ? set.CircleHeading : Vector3.forward);
		Vector3 val2 = Quaternion.Euler(0f, num, 0f) * val * MetersToUnity(set.Config.Spread);
		return valueOrDefault.OffsetByGridVector(val2);
	}

	private static float ComputeSpreadTheta(SubAmmunitionSet set, float seekerFOV)
	{
		float spreadAngle = set.Config.SpreadAngle;
		int num = Math.Max(set.Entries.Count, 1);
		int num2 = Math.Min(set.Launched, num - 1);
		if (spreadAngle <= 0f)
		{
			return float.NaN;
		}
		if (spreadAngle >= 360f)
		{
			float num3 = 360f / (float)num;
			return ((float)num2 + 0.5f) * num3 + (float)((SpreadRng.NextDouble() - 0.5) * (double)num3 * 0.2);
		}
		float num4 = spreadAngle * 0.5f;
		if (seekerFOV > 0f)
		{
			num4 = Math.Min(num4, seekerFOV * 0.5f);
		}
		float num5 = num4 * 2f / (float)num;
		return 0f - num4 + ((float)num2 + 0.5f) * num5 + (float)((SpreadRng.NextDouble() - 0.5) * (double)num5 * 0.2);
	}

	private static Vector3 ComputeMissileSpreadBearing(SubAmmunitionSet set, GeoPosition fallbackAim, float seekerFOV)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		GeoPosition valueOrDefault = set.CircleCenter.GetValueOrDefault(fallbackAim);
		if (set.Config.SpreadAngle <= 0f)
		{
			return fallbackAim.ToUnity();
		}
		float num = ComputeSpreadTheta(set, seekerFOV);
		Vector3 val = ((set.CircleHeading.sqrMagnitude > 1E-06f) ? set.CircleHeading : Vector3.forward);
		Vector3 val2 = Quaternion.Euler(0f, num, 0f) * val * MetersToUnity(set.Config.Spread);
		return valueOrDefault.ToUnity() + val2;
	}

	private static Vector3 ComputeBallisticImpact(WeaponBase host, WeaponBase wb, float dropRatio, Vector3? velOverride = null, float? gravityOverride = null)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		Vector3 position = ((Component)host).transform.position;
		Vector3 val = (Vector3)(((Vector3?)velOverride) ?? ((ObjectBase)host)._velocityVecInUnity);
		float valueOrDefault = gravityOverride.GetValueOrDefault(0.1458332f);
		Vector3 val2 = default(Vector3);
		float num = default(float);
		if (Ballistics.GetEstimatedBombImpactPoint(position, val, valueOrDefault, 0f, out val2, out num))
		{
			if (dropRatio > 0f && dropRatio < 1f)
			{
				val2.x = position.x + (val2.x - position.x) * dropRatio;
				val2.z = position.z + (val2.z - position.z) * dropRatio;
			}
			return val2;
		}
		return new Vector3(position.x, 0f, position.z);
	}

	private static WeaponBase RecreateSub(SubAmmunitionConfig.Entry cfg, WeaponBase host)
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		if (cfg == null)
		{
			return null;
		}
		try
		{
			GameObject weapon = Singleton<PoolManager>.Instance.getWeapon(cfg.FileName, cfg.Type, (Transform)null, true);
			if ((Object)(object)weapon == (Object)null)
			{
				SubAmmunitionDebug.Key("Recreate getWeapon null: " + cfg.FileName);
				return null;
			}
			WeaponBase component = weapon.GetComponent<WeaponBase>();
			if ((Object)(object)component == (Object)null)
			{
				return null;
			}
			WeaponInstance weaponInstance = component.getWeaponInstance();
			if (weaponInstance == null || (Object)(object)weaponInstance._object == (Object)null)
			{
				return null;
			}
			if (component._ap == null)
			{
				component._ap = weaponInstance._ap;
			}
			if (component.getSeeker() == null && component._ap != null)
			{
				component.initSeeker(component._ap._guidanceType);
			}
			component._launchPlatform = (ObjectBase)(((Object)(object)host._launchPlatform != (Object)null) ? ((object)host._launchPlatform) : ((object)host));
			SubAmmunitionCreation.EnsureSoundHandler(component);
			SubAmmunitionCreation.EnsureSensorData(component);
			SubAmmunitionDebug.Key($"Recreated sub={cfg.FileName} goId={((Object)weapon).GetInstanceID()}");
			return component;
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("RecreateSub threw: " + ex);
			return null;
		}
	}

	private static void EnsureBombGravity(WeaponBase wb)
	{
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		Bomb val = (Bomb)(object)((wb is Bomb) ? wb : null);
		if (val == null)
		{
			return;
		}
		try
		{
			BombInitParams?.Invoke(val, null);
			if ((Vector3)(BombGravityVec?.GetValue(val) ?? ((object)Vector3.zero)) == Vector3.zero)
			{
				BombGravityVec?.SetValue(val, Vector3.down * 0.145982f);
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("EnsureBombGravity threw: " + ex);
		}
	}

	public static void RecordDropPoint(WeaponInstance wi, Vector3 pos, GeoPosition geo)
	{
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		if (wi != null)
		{
			DropPoints.Remove(wi);
			DropPoints.Add(wi, new DropPointData
			{
				Pos = pos,
				Geo = geo
			});
		}
	}

	public static void RestoreDropPoint(Bomb bomb)
	{
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (!((Object)(object)bomb == (Object)null))
			{
				WeaponInstance weaponInstance = ((WeaponBase)bomb).getWeaponInstance();
				if (weaponInstance != null && DropPoints.TryGetValue(weaponInstance, out var value))
				{
					Vector3 position = ((Component)bomb).transform.position;
					((Component)bomb).transform.position = new Vector3(value.Pos.x, position.y, value.Pos.z);
					((ObjectBase)bomb).setGeoPosition(value.Geo);
				}
			}
		}
		catch
		{
		}
	}

	public static string GeoPosDbg(WeaponBase wb)
	{
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (GeoPosProp != null && GeoPosProp.GetValue(wb) is GeoPosition val)
			{
				return $"lat={val.Latitude:F4} lon={val.Longitude:F4}";
			}
		}
		catch
		{
		}
		return "?";
	}

	private static void SetObjectName(ObjectBase obj, string name)
	{
		if ((Object)(object)obj == (Object)null || string.IsNullOrEmpty(name))
		{
			return;
		}
		try
		{
			object obj2 = ObjectNameProp?.GetValue(obj);
			obj2?.GetType().GetProperty("Value")?.SetValue(obj2, name);
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("SetObjectName threw: " + ex);
		}
	}

	private static void Finish(WeaponBase host, SubAmmunitionSet set)
	{
		set.Finished = true;
		RestoreForceLevelFlight(host, set);
		bool flag = !string.IsNullOrEmpty(set.Config.MainMesh);
		try
		{
			if (host is Missile)
			{
				if (set.Config.Disappear)
				{
					set.PendingCleanup = true;
					set.DoneTime = CompatTime.Now;
					SubAmmunitionDebug.Key("DONE missile host -> Disappear=True, keep flying until release+20s");
				}
				else
				{
					SubAmmunitionDebug.Key("DONE missile host -> Disappear=False, keep flying");
				}
			}
			else if (host is ASROC)
			{
				if (flag)
				{
					((ObjectBase)host).destroyObject(true, false, (TacView.TCEvent)5);
					if (host._weaponInstance != null && (Object)(object)host._weaponInstance._object != (Object)null)
					{
						host._weaponInstance._object.SetActive(false);
					}
					SubAmmunitionDebug.Key("DONE asroc host -> destroyObject");
				}
				else
				{
					set.PendingCleanup = true;
					set.DoneTime = CompatTime.Now;
					SubAmmunitionDebug.Key("DONE asroc host -> keep main mesh, ballistic to sea");
				}
			}
			else if (flag)
			{
				((ObjectBase)host).destroyObject(true, false, (TacView.TCEvent)5);
				SubAmmunitionDebug.Key("DONE " + ((object)host).GetType().Name + " host -> destroyObject");
			}
			else
			{
				set.PendingCleanup = true;
				set.DoneTime = CompatTime.Now;
				SubAmmunitionDebug.Key("DONE " + ((object)host).GetType().Name + " host -> keep main mesh");
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("Finish threw: " + ex);
		}
	}

	private static void InvokeMissileSelfDestruct(Missile missile)
	{
		try
		{
			object obj = (AccessTools.TypeByName("SeaPower.Missile+SelfDestruct")?.GetConstructor(new Type[1] { typeof(Missile) }))?.Invoke(new object[1] { missile });
			if (obj != null)
			{
				MissileChangeState?.Invoke(missile, new object[1] { obj });
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("InvokeMissileSelfDestruct threw: " + ex);
		}
	}

	private static float NmToUnity(float nm)
	{
		return Utils.heightInMeterToUnity(nm * 1852f);
	}

	private static float MetersToUnity(float m)
	{
		return Utils.heightInMeterToUnity(m);
	}

	private static float DistanceToAimNm(WeaponBase host, bool ignoreHeight)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			return (float)(GeoPosition.GetDistanceInDeg(((ObjectBase)host)._geoPosition, host.AimPointGeoPosition, ignoreHeight) * 60.0);
		}
		catch
		{
			return float.MaxValue;
		}
	}

	private static void SwitchHostMesh(WeaponBase host, string meshName)
	{
		//IL_01ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bf: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			WeaponInstance weaponInstance = host._weaponInstance;
			if (weaponInstance == null)
			{
				return;
			}
			if ((Object)(object)weaponInstance._mainMesh != (Object)null)
			{
				weaponInstance._mainMesh.SetActive(false);
			}
			GameObject val = null;
			string text = meshName;
			string text2 = ReadHostMainObjPath((host._ap != null) ? host._ap._ammunitionFileName : null);
			if (!string.IsNullOrEmpty(text2))
			{
				GameObject gameObjectResource = Singleton<ResourceLoader>.Instance.getGameObjectResource(text2, true);
				if ((Object)(object)gameObjectResource != (Object)null)
				{
					Transform val2 = gameObjectResource.transform.Find(meshName);
					if ((Object)(object)val2 != (Object)null)
					{
						val = ((Component)val2).gameObject;
						text = text2 + " -> " + meshName;
					}
				}
			}
			if ((Object)(object)val == (Object)null)
			{
				val = Singleton<ResourceLoader>.Instance.getGameObjectResource(meshName, true);
			}
			if ((Object)(object)val == (Object)null)
			{
				string text3 = ReadHostModelsFolder((host._ap != null) ? host._ap._ammunitionFileName : null);
				if (!string.IsNullOrEmpty(text3))
				{
					string[] array = new string[2]
					{
						text3 + meshName,
						text3 + meshName + ".obj"
					};
					foreach (string text4 in array)
					{
						val = Singleton<ResourceLoader>.Instance.getGameObjectResource(text4, true);
						if ((Object)(object)val != (Object)null)
						{
							text = text4;
							break;
						}
					}
				}
				if ((Object)(object)val == (Object)null)
				{
					SubAmmunitionDebug.Key("MainAmmunitionMesh resource not found: " + meshName + ((text2 != null) ? (" (in main obj " + text2 + ")") : "") + ((text3 != null) ? (" (folder " + text3 + ")") : ""));
					return;
				}
			}
			GameObject val3 = Object.Instantiate<GameObject>(val);
			val3.transform.SetParent(((Component)host).transform, false);
			val3.transform.localPosition = Vector3.zero;
			val3.transform.localRotation = Quaternion.identity;
			val3.SetActive(true);
			ApplyMainMeshMaterial(weaponInstance, val3);
			SubAmmunitionDebug.Key("HOST MESH swapped to " + text);
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("SwitchHostMesh threw: " + ex);
		}
	}

	private static void ApplyMainMeshMaterial(WeaponInstance wi, GameObject go)
	{
		try
		{
			Material val = null;
			Renderer[] componentsInChildren;
			if (wi != null && (Object)(object)wi._mainMesh != (Object)null)
			{
				componentsInChildren = wi._mainMesh.GetComponentsInChildren<Renderer>(true);
				foreach (Renderer val2 in componentsInChildren)
				{
					if ((Object)(object)val2 != (Object)null && (Object)(object)val2.sharedMaterial != (Object)null)
					{
						val = val2.sharedMaterial;
						break;
					}
				}
			}
			if ((Object)(object)val == (Object)null)
			{
				return;
			}
			componentsInChildren = go.GetComponentsInChildren<Renderer>(true);
			foreach (Renderer val3 in componentsInChildren)
			{
				if (!((Object)(object)val3 == (Object)null))
				{
					int num = ((val3.sharedMaterials == null || val3.sharedMaterials.Length == 0) ? 1 : val3.sharedMaterials.Length);
					Material[] array = (Material[])(object)new Material[num];
					for (int j = 0; j < num; j++)
					{
						array[j] = val;
					}
					val3.sharedMaterials = array;
				}
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("ApplyMainMeshMaterial threw: " + ex);
		}
	}

	private static string ReadHostModelsFolder(string ammoName)
	{
		if (string.IsNullOrEmpty(ammoName))
		{
			return null;
		}
		try
		{
			TrulyObservableCollection<SearchDirectory> directories = Singleton<FileManager>.Instance.Directories;
			for (int num = ((Collection<SearchDirectory>)(object)directories).Count - 1; num >= 0; num--)
			{
				SearchDirectory val = ((Collection<SearchDirectory>)(object)directories)[num];
				if (val.IsChecked)
				{
					string text = Path.Combine(val.DirectoryInfo.FullName, "ammunition", ammoName + ".ini");
					if (File.Exists(text))
					{
						IniHandler val2 = SubAmmunitionIni.Open(text, false, false);
						if (val2 != null)
						{
							string text2 = val2.readValue("Models", "ResourcesFolder", "", false);
							if (!string.IsNullOrWhiteSpace(text2))
							{
								return text2.Trim();
							}
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("ReadHostModelsFolder threw: " + ex);
		}
		return null;
	}

	private static string ReadHostMainObjPath(string ammoName)
	{
		if (string.IsNullOrEmpty(ammoName))
		{
			return null;
		}
		try
		{
			TrulyObservableCollection<SearchDirectory> directories = Singleton<FileManager>.Instance.Directories;
			for (int num = ((Collection<SearchDirectory>)(object)directories).Count - 1; num >= 0; num--)
			{
				SearchDirectory val = ((Collection<SearchDirectory>)(object)directories)[num];
				if (val.IsChecked)
				{
					string text = Path.Combine(val.DirectoryInfo.FullName, "ammunition", ammoName + ".ini");
					if (File.Exists(text))
					{
						IniHandler val2 = SubAmmunitionIni.Open(text, false, false);
						if (val2 != null)
						{
							string text2 = val2.readValue("Models", "ResourcesFolder", "", false);
							string text3 = val2.readValue("Models", "ResourcesRoot", "", false);
							if (!string.IsNullOrEmpty(text2) && !string.IsNullOrEmpty(text3))
							{
								return text2.Trim() + text3.Trim();
							}
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("ReadHostMainObjPath threw: " + ex);
		}
		return null;
	}
}
