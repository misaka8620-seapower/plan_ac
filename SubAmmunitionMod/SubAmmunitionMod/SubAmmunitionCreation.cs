using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

internal static class SubAmmunitionCreation
{
	private static readonly FieldInfo SoundHandlerField = AccessTools.Field(typeof(ObjectBase), "_soundHandler");

	private static readonly HashSet<string> _stackLogged = new HashSet<string>();

	private static readonly FieldInfo RelocationEventField = AccessTools.Field(typeof(WeaponBase), "_relocationEvent");

	private static readonly ConditionalWeakTable<WeaponBase, string> LastMeshState = new ConditionalWeakTable<WeaponBase, string>();

	public static bool HasSoundHandler(WeaponBase wb)
	{
		if ((Object)(object)wb != (Object)null && SoundHandlerField != null)
		{
			return SoundHandlerField.GetValue(wb) != null;
		}
		return false;
	}

	public static void EnsureSoundHandler(WeaponBase wb)
	{
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Expected O, but got Unknown
		if ((Object)(object)wb == (Object)null || SoundHandlerField == null)
		{
			return;
		}
		try
		{
			if (SoundHandlerField.GetValue(wb) == null && wb._ap != null)
			{
				SoundHandlerField.SetValue(wb, (object?)new ObjectSoundHandler((ObjectBase)(object)wb));
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("EnsureSoundHandler threw: " + ex);
		}
	}

	public static bool HasSensorData(WeaponBase wb)
	{
		if ((Object)(object)wb != (Object)null)
		{
			return ((ObjectBase)wb)._sensorData != null;
		}
		return false;
	}

	public static void EnsureSensorData(WeaponBase wb)
	{
		if ((Object)(object)wb == (Object)null || ((ObjectBase)wb)._sensorData != null)
		{
			return;
		}
		try
		{
			WeaponInstance weaponInstance = wb._weaponInstance;
			if (weaponInstance != null && weaponInstance._sensorData != null)
			{
				((ObjectBase)wb)._sensorData = weaponInstance._sensorData;
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("EnsureSensorData threw: " + ex);
		}
	}

	public static void EnsureRelocationEvent(WeaponBase wb)
	{
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Expected O, but got Unknown
		if ((Object)(object)wb == (Object)null || RelocationEventField == null)
		{
			return;
		}
		try
		{
			if (RelocationEventField.GetValue(wb) == null)
			{
				RelocationEventField.SetValue(wb, (object?)new Vector3Event());
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("EnsureRelocationEvent threw: " + ex);
		}
	}

	public static void EnsurePerFrame(WeaponBase wb)
	{
		if (HasHostConfig(wb) && !((Object)(object)wb == (Object)null))
		{
			EnsureSoundHandler(wb);
			EnsureSensorData(wb);
			EnsureRelocationEvent(wb);
			if (wb._weaponInstance != null && (Object)(object)wb._weaponInstance._mainMeshForLaunch == (Object)null && (Object)(object)wb._weaponInstance._mainMesh != (Object)null)
			{
				wb._weaponInstance._mainMeshForLaunch = wb._weaponInstance._mainMesh;
			}
		}
	}

	public static void CheckGroundHit(WeaponBase wb)
	{
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		if ((Object)(object)wb == (Object)null || ((ObjectBase)wb).IsDestroyed || wb._hitLand)
		{
			return;
		}
		try
		{
			float heightAt = TerrainUtils.GetHeightAt(((ObjectBase)wb)._geoPosition, false, false);
			if (((Component)wb).transform.position.y <= heightAt)
			{
				wb._hitLand = true;
				Vector3 position = ((Component)wb).transform.position;
				position.y = heightAt;
				((Component)wb).transform.position = position;
				wb.Destruction(position, ((Component)wb).transform.rotation, (ObjectBase)null, true);
				((ObjectBase)wb).destroyObject(true, false, (TacView.TCEvent)5);
				if (wb._weaponInstance != null && (Object)(object)wb._weaponInstance._object != (Object)null)
				{
					wb._weaponInstance._object.SetActive(false);
				}
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("GroundHit threw: " + ex);
		}
	}

	public static void EnsureWeaponMeshVisible(WeaponBase wb)
	{
		if ((Object)(object)wb == (Object)null || ((ObjectBase)wb).IsDestroyed)
		{
			return;
		}
		try
		{
			if ((Object)(object)wb._debugTrail != (Object)null && ((Renderer)wb._debugTrail).enabled)
			{
				((Renderer)wb._debugTrail).enabled = false;
			}
			GameObject val = wb._weaponInstance?._collidersObject;
			Renderer[] componentsInChildren = ((Component)wb).GetComponentsInChildren<Renderer>(true);
			int num = 0;
			while (componentsInChildren != null && num < componentsInChildren.Length)
			{
				Renderer val2 = componentsInChildren[num];
				if ((!((Object)(object)val != (Object)null) || !((Component)val2).transform.IsChildOf(val.transform)) && ((Object)val2).name.IndexOf("collider", StringComparison.OrdinalIgnoreCase) < 0 && ((Object)val2).name.IndexOf("coll", StringComparison.OrdinalIgnoreCase) < 0 && ((Object)val2).name.IndexOf("hit", StringComparison.OrdinalIgnoreCase) < 0 && ((Object)val2).name.IndexOf("fuse", StringComparison.OrdinalIgnoreCase) < 0)
				{
					if (val2 is TrailRenderer)
					{
						val2.enabled = false;
					}
					else
					{
						if (!((Component)val2).gameObject.activeSelf)
						{
							((Component)val2).gameObject.SetActive(true);
						}
						if (!val2.enabled)
						{
							val2.enabled = true;
						}
					}
				}
				num++;
			}
			if (!SubAmmunitionDebug.Enabled)
			{
				return;
			}
			string text = "";
			int num2 = 0;
			while (componentsInChildren != null && num2 < componentsInChildren.Length)
			{
				Renderer val3 = componentsInChildren[num2];
				int num3 = 0;
				MeshFilter component = ((Component)val3).GetComponent<MeshFilter>();
				if ((Object)(object)component != (Object)null && (Object)(object)component.sharedMesh != (Object)null)
				{
					num3 = component.sharedMesh.vertexCount;
				}
				SkinnedMeshRenderer val4 = (SkinnedMeshRenderer)(object)((val3 is SkinnedMeshRenderer) ? val3 : null);
				if ((Object)(object)val4 != (Object)null && (Object)(object)val4.sharedMesh != (Object)null)
				{
					num3 = val4.sharedMesh.vertexCount;
				}
				text = text + ((num2 > 0) ? "|" : "") + string.Format("{0}=T{1}en{2}go{3}vp{4}", ((Object)val3).name, ((object)val3).GetType().Name, val3.enabled ? "1" : "0", ((Component)val3).gameObject.activeSelf, num3);
				num2++;
			}
			if (!LastMeshState.TryGetValue(wb, out var value) || value != text)
			{
				LastMeshState.Remove(wb);
				LastMeshState.Add(wb, text);
				string text2 = ((wb._ap != null) ? wb._ap._ammunitionFileName : "?");
				SubAmmunitionDebug.Trace($"MESH_VIS {((object)wb).GetType().Name} file={text2} dt={CompatTime.Now - CompatTime.GetLaunchTime(wb):F1} rend[{text}]");
			}
		}
		catch
		{
		}
	}

	public static Exception CatchPerFrameNRE(WeaponBase __instance, Exception __exception)
	{
		if (__exception != null && SubAmmunitionDebug.Enabled)
		{
			Exception ex = __exception;
			while (ex.InnerException != null)
			{
				ex = ex.InnerException;
			}
			string text = ((object)__instance).GetType().Name + ":" + ((__instance._ap != null) ? __instance._ap._ammunitionFileName : "?");
			SubAmmunitionDebug.Key("UEF_EX " + text + " msg=" + ex.Message);
			if (_stackLogged.Add(text))
			{
				SubAmmunitionDebug.Key("UEF_EX_STACK " + text + "\n" + ex.StackTrace);
			}
		}
		return null;
	}

	public static void CreateAll(WeaponInstance actual, SubAmmunitionConfig config)
	{
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_020a: Unknown result type (might be due to invalid IL or missing references)
		//IL_020f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0227: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b2: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Transform transform = actual._object.transform;
			object[] obj = new object[4] { actual._weaponFile, null, null, null };
			GameObject @object = actual._object;
			obj[1] = ((@object != null) ? new int?(((Object)@object).GetInstanceID()) : null);
			obj[2] = transform.position;
			GameObject object2 = actual._object;
			obj[3] = ((object2 != null) ? new bool?(object2.activeSelf) : null);
			SubAmmunitionDebug.Key(string.Format("CREATE host file={0} hostObj={1} pos={2} active={3}", obj));
			foreach (SubAmmunitionConfig.Entry entry in config.Entries)
			{
				GameObject weapon = Singleton<PoolManager>.Instance.getWeapon(entry.FileName, entry.Type, transform, true);
				if ((Object)(object)weapon == (Object)null)
				{
					SubAmmunitionDebug.Key($"getWeapon null, skip sub={entry.FileName} type={entry.Type}");
					continue;
				}
				WeaponBase component = weapon.GetComponent<WeaponBase>();
				if ((Object)(object)component == (Object)null)
				{
					SubAmmunitionDebug.Key("no WeaponBase on " + entry.FileName + ", skip");
					continue;
				}
				object[] obj2 = new object[4]
				{
					entry.FileName,
					((Object)weapon).GetInstanceID(),
					null,
					null
				};
				Transform parent = weapon.transform.parent;
				obj2[2] = ((parent != null) ? ((Object)parent).name : null);
				obj2[3] = ((object)component).GetType().Name;
				SubAmmunitionDebug.Key(string.Format("CREATE ok sub={0} goId={1} parent={2} wb={3}", obj2));
				WeaponInstance weaponInstance = component.getWeaponInstance();
				if (weaponInstance != null && !((Object)(object)weaponInstance._object == (Object)null))
				{
					if (component._ap == null)
					{
						component._ap = weaponInstance._ap;
					}
					if (component.getSeeker() == null && component._ap != null)
					{
						component.initSeeker(component._ap._guidanceType);
					}
					if ((Object)(object)component._launchPlatform == (Object)null)
					{
						component._launchPlatform = (ObjectBase)(object)component;
					}
					EnsureSoundHandler(component);
					EnsureSensorData(component);
					weaponInstance._object.transform.localRotation = Quaternion.Euler(entry.EulerRotation);
					weaponInstance._object.transform.localPosition = entry.Offset;
					if (config.DisplayOnParent)
					{
						weaponInstance._object.SetActive(true);
						DisableColliders(weaponInstance);
					}
					else
					{
						weaponInstance._object.SetActive(false);
					}
					SubAmmunitionController.Register(actual, weaponInstance, component, entry, config);
					SubAmmunitionDebug.Trace($"CREATED sub={entry.FileName} type={((object)component).GetType().Name} ap={component._ap != null} offset={entry.Offset} rot={entry.EulerRotation} displayOnParent={config.DisplayOnParent}");
				}
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("CreateAll threw: " + ex);
		}
	}

	private static void DisableColliders(WeaponInstance subWI)
	{
		try
		{
			Collider[] componentsInChildren = subWI._object.GetComponentsInChildren<Collider>(true);
			foreach (Collider val in componentsInChildren)
			{
				if ((Object)(object)val != (Object)null)
				{
					val.enabled = false;
				}
			}
		}
		catch
		{
		}
	}

	public static void EnableColliders(WeaponInstance subWI)
	{
		try
		{
			Collider[] componentsInChildren = subWI._object.GetComponentsInChildren<Collider>(true);
			foreach (Collider val in componentsInChildren)
			{
				if ((Object)(object)val != (Object)null)
				{
					val.enabled = true;
				}
			}
		}
		catch
		{
		}
	}

	private static bool HasHostConfig(WeaponBase wb)
	{
		if (wb == null)
		{
			return false;
		}
		AmmunitionParameters ap = wb._ap;
		if (ap == null)
		{
			WeaponInstance weaponInstance = wb._weaponInstance;
			if (weaponInstance == null)
			{
				return false;
			}
			ap = weaponInstance._ap;
		}
		if (ap == null)
		{
			return false;
		}
		return SubAmmunitionConfig.Get(ap)?.IsValid ?? false;
	}
}
