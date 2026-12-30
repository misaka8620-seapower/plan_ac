using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using PlanAcShared;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

internal sealed class SubAmmunitionConfig
{
	internal sealed class Entry
	{
		public string FileName;

		public Ammunition.Type Type;

		public SubLaunchType LaunchType;

		public Vector3 Offset;

		public Vector3 EulerRotation;

		public Vector3 EjectVelocityVector;

		public bool IsAirDepthCharge;
	}

	public bool IsValid;

	public List<Entry> Entries = new List<Entry>();

	public float DelayBetween;

	public float TriggerDistance;

	public bool TriggerDistSet;

	public float TriggerTime;

	public bool TriggerTimeSet;

	public float TriggerMinTime;

	public float Spread;

	public float SpreadAngle;

	public float CEP;

	public float DropDistance;

	public float DropRatio = 1f;

	public float TriggerHeight;

	public float EjectVelocityMin;

	public float EjectVelocityMax;

	public bool EjectVelocityEnabled;

	public float ParachuteSpeed = 150f;

	public bool InheritTarget = true;

	public string MainMesh;

	public bool Disappear = true;

	public bool DisplayOnParent = true;

	public bool ForceLevelFlight;

	public bool IgnoreSubAmmoHeightDifferenceForTargetDist;

	private static readonly ConcurrentDictionary<string, SubAmmunitionConfig> NameTable = new ConcurrentDictionary<string, SubAmmunitionConfig>();

	public static SubAmmunitionConfig Get(AmmunitionParameters ap)
	{
		// PLAN AC 功能管理器总开关（实时读取）：关闭时全部走原版
		if (!PlanAcGate.IsEnabled(PlanAcGate.SubAmmunition))
		{
			return null;
		}
		if (ap == null || string.IsNullOrEmpty(ap._ammunitionFileName))
		{
			return null;
		}
		return NameTable.GetOrAdd(ap._ammunitionFileName, (string _) => Load(ap));
	}

	public static void InvalidateCache()
	{
		NameTable.Clear();
		SubAmmunitionDebug.Key("CONFIG CACHE invalidated (game ini cache reload)");
	}

	private static SubAmmunitionConfig Load(AmmunitionParameters ap)
	{
		//IL_020d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0213: Invalid comparison between Unknown and I4
		//IL_0216: Unknown result type (might be due to invalid IL or missing references)
		//IL_021c: Invalid comparison between Unknown and I4
		//IL_0279: Unknown result type (might be due to invalid IL or missing references)
		//IL_0287: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0347: Unknown result type (might be due to invalid IL or missing references)
		//IL_034c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0311: Unknown result type (might be due to invalid IL or missing references)
		//IL_0313: Unknown result type (might be due to invalid IL or missing references)
		//IL_033c: Unknown result type (might be due to invalid IL or missing references)
		//IL_033e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0723: Unknown result type (might be due to invalid IL or missing references)
		//IL_0728: Unknown result type (might be due to invalid IL or missing references)
		SubAmmunitionConfig subAmmunitionConfig = new SubAmmunitionConfig();
		try
		{
			TrulyObservableCollection<SearchDirectory> directories = Singleton<FileManager>.Instance.Directories;
			for (int num = ((Collection<SearchDirectory>)(object)directories).Count - 1; num >= 0; num--)
			{
				SearchDirectory val = ((Collection<SearchDirectory>)(object)directories)[num];
				if (val.IsChecked)
				{
					string text = Path.Combine(val.DirectoryInfo.FullName, "ammunition", ap._ammunitionFileName + ".ini");
					if (File.Exists(text))
					{
						IniHandler val2 = SubAmmunitionIni.Open(text, false, false);
						if (val2 != null && val2.doesSectionExist("SubAmmunition"))
						{
							string text2 = val2.readValue("SubAmmunition", "SubAmmunitionName", "", false);
							if (string.IsNullOrWhiteSpace(text2))
							{
								return subAmmunitionConfig;
							}
							if (text2.Trim().Equals(ap._ammunitionFileName, StringComparison.OrdinalIgnoreCase))
							{
								SubAmmunitionDebug.Key("REJECT [SubAmmunition] 子弹药 " + text2 + " 与母弹药 " + ap._ammunitionFileName + " 相同 —— 拒绝生成，走原版行为");
								return subAmmunitionConfig;
							}
							string text3 = val2.readValue("SubAmmunition", "SubAmmunitionPosition", "", false);
							if (string.IsNullOrWhiteSpace(text3))
							{
								return subAmmunitionConfig;
							}
							string[] array = text3.Split('|');
							string[] array2 = val2.readValue("SubAmmunition", "SubAmmunitionRotation", "", false).Split('|');
							string[] array3 = val2.readValue("SubAmmunition", "SubAmmunitionEjectVelocityVector", "", false).Split('|');
							string text4 = val2.readValue("SubAmmunition", "SubAmmunitionType", "", false);
							string text5 = ReadTypeString(text2);
							if (!string.IsNullOrWhiteSpace(text4))
							{
								string text6 = TypeMismatchReason(text4, text5);
								if (text6 != null)
								{
									SubAmmunitionDebug.Key("REJECT [SubAmmunition] SubAmmunitionType=" + text4 + " 与弹药 " + text2 + " 实际类型(" + text5 + ")不一致：" + text6 + " —— 拒绝执行脚本，走原版行为");
									return subAmmunitionConfig;
								}
							}
							bool num2 = (int)ap._targetType == 1 || (int)ap._secondaryTargetType == 1;
							string text7 = ReadGeneralValue(text2, "TargetType");
							string text8 = ReadGeneralValue(text2, "SecondaryTargetType");
							bool flag = text7.Equals("aaw", StringComparison.OrdinalIgnoreCase) || text8.Equals("aaw", StringComparison.OrdinalIgnoreCase);
							if (num2 != flag)
							{
								SubAmmunitionDebug.Key($"REJECT [SubAmmunition] 主弹药 {ap._ammunitionFileName} 目标类型({ap._targetType}/{ap._secondaryTargetType}) 与子弹药 {text2} 目标类型({text7}/{text8}) 的 AAW 属性不一致 —— 拒绝执行脚本，走原版行为");
								return subAmmunitionConfig;
							}
							for (int i = 0; i < array.Length; i++)
							{
								if (!TryParseVector3(array[i], out var v))
								{
									return subAmmunitionConfig;
								}
								Entry entry = new Entry
								{
									FileName = text2.Trim(),
									Offset = v
								};
								if (i < array2.Length && !string.IsNullOrWhiteSpace(array2[i]) && TryParseVector3(array2[i], out var v2))
								{
									entry.EulerRotation = v2;
								}
								if (i < array3.Length && !string.IsNullOrWhiteSpace(array3[i]) && TryParseVector3(array3[i], out var v3))
								{
									entry.EjectVelocityVector = v3;
								}
								entry.Type = ResolveWeaponType(text5);
								entry.LaunchType = ResolveLaunchType(text4, text5);
								entry.IsAirDepthCharge = text5.Equals("airdepthcharge", StringComparison.OrdinalIgnoreCase);
								subAmmunitionConfig.Entries.Add(entry);
							}
							subAmmunitionConfig.DelayBetween = val2.readValue("SubAmmunition", "SubAmmunitionDelayBetweenLaunches", 0f, false);
							subAmmunitionConfig.TriggerDistance = val2.readValue("SubAmmunition", "SubAmmunitionTriggerDist", 0f, false);
							subAmmunitionConfig.TriggerDistSet = val2.Data != null && val2.Data.ContainsKey("SubAmmunition") && val2.Data["SubAmmunition"].ContainsKey("SubAmmunitionTriggerDist");
							subAmmunitionConfig.TriggerTime = val2.readValue("SubAmmunition", "SubAmmunitionTriggerTime", 0f, false);
							subAmmunitionConfig.TriggerTimeSet = val2.Data != null && val2.Data.ContainsKey("SubAmmunition") && val2.Data["SubAmmunition"].ContainsKey("SubAmmunitionTriggerTime");
							if (subAmmunitionConfig.TriggerTimeSet && subAmmunitionConfig.TriggerTime < 0f)
							{
								subAmmunitionConfig.TriggerTime = 0f;
							}
							subAmmunitionConfig.TriggerMinTime = val2.readValue("SubAmmunition", "SubAmmunitionTriggerMinTime", 0.01f, false);
							if (subAmmunitionConfig.TriggerMinTime < 0f)
							{
								subAmmunitionConfig.TriggerMinTime = 0.01f;
							}
							subAmmunitionConfig.Spread = val2.readValue("SubAmmunition", "SubAmmunitionSpread", 0f, false);
							subAmmunitionConfig.SpreadAngle = val2.readValue("SubAmmunition", "SubAmmunitionSpreadAngle", 0f, false);
							subAmmunitionConfig.CEP = val2.readValue("SubAmmunition", "SubAmmunitionCEP", 0f, false);
							subAmmunitionConfig.DropDistance = val2.readValue("SubAmmunition", "SubAmmunitionDropDistance", 0f, false);
							subAmmunitionConfig.DropRatio = val2.readValue("SubAmmunition", "SubAmmunitionDropRatio", 1f, false);
							subAmmunitionConfig.TriggerHeight = val2.readValue("SubAmmunition", "SubAmmunitionTriggerHeight", 0f, false);
							string text9 = val2.readValue("SubAmmunition", "SubAmmunitionEjectVelocity", "", false).Trim();
							if (!string.IsNullOrEmpty(text9))
							{
								string[] array4 = text9.Split(',');
								float result2;
								float result3;
								if (array4.Length == 1 && float.TryParse(array4[0].Trim(), out var result) && result > 0f)
								{
									subAmmunitionConfig.EjectVelocityMin = result;
									subAmmunitionConfig.EjectVelocityMax = result;
									subAmmunitionConfig.EjectVelocityEnabled = true;
								}
								else if (array4.Length == 2 && float.TryParse(array4[0].Trim(), out result2) && float.TryParse(array4[1].Trim(), out result3) && result3 >= result2 && result2 >= 0f && result3 > 0f)
								{
									subAmmunitionConfig.EjectVelocityMin = result2;
									subAmmunitionConfig.EjectVelocityMax = result3;
									subAmmunitionConfig.EjectVelocityEnabled = true;
								}
							}
							subAmmunitionConfig.ParachuteSpeed = val2.readValue("SubAmmunition", "SubAmmunitionParachuteSpeed", 150f, false);
							if (subAmmunitionConfig.ParachuteSpeed <= 0f)
							{
								subAmmunitionConfig.ParachuteSpeed = 150f;
							}
							subAmmunitionConfig.InheritTarget = val2.readValue("SubAmmunition", "SubAmmunitionInheritTarget", true, false);
							subAmmunitionConfig.MainMesh = val2.readValue("SubAmmunition", "MainAmmunitionMesh", "", false);
							subAmmunitionConfig.Disappear = val2.readValue("SubAmmunition", "MainAmmunitionDisappear", true, false);
							subAmmunitionConfig.DisplayOnParent = val2.readValue("SubAmmunition", "SubAmmunitionDisplayOnParent", true, false);
							subAmmunitionConfig.IgnoreSubAmmoHeightDifferenceForTargetDist = val2.readValue("SubAmmunition", "SubAmmunitionIgnoreHeightDifferenceForTargetDist", false, false);
							subAmmunitionConfig.ForceLevelFlight = val2.readValue("SubAmmunition", "MainAmmunitionForceLevelFlight", false, false);
							subAmmunitionConfig.IsValid = true;
							int num3 = 0;
							for (int j = 0; j < subAmmunitionConfig.Entries.Count; j++)
							{
								if (subAmmunitionConfig.Entries[j].EjectVelocityVector != Vector3.zero)
								{
									num3++;
								}
							}
							SubAmmunitionDebug.Key($"CONFIG host={ap._ammunitionFileName} count={subAmmunitionConfig.Entries.Count} delay={subAmmunitionConfig.DelayBetween} " + $"triggerDist={subAmmunitionConfig.TriggerDistance} triggerMinTime={subAmmunitionConfig.TriggerMinTime} triggerTime={subAmmunitionConfig.TriggerTime} triggerHeight={subAmmunitionConfig.TriggerHeight} inherit={subAmmunitionConfig.InheritTarget} " + $"mesh={subAmmunitionConfig.MainMesh} disappear={subAmmunitionConfig.Disappear} displayOnParent={subAmmunitionConfig.DisplayOnParent} " + $"spread={subAmmunitionConfig.Spread} spreadAngle={subAmmunitionConfig.SpreadAngle} cep={subAmmunitionConfig.CEP} " + "ejectVel=" + (subAmmunitionConfig.EjectVelocityEnabled ? $"{subAmmunitionConfig.EjectVelocityMin}-{subAmmunitionConfig.EjectVelocityMax}" : "off") + " " + $"ejectVec={num3} parachuteSpeed={subAmmunitionConfig.ParachuteSpeed:F0} " + $"ignoreHeight={subAmmunitionConfig.IgnoreSubAmmoHeightDifferenceForTargetDist} " + $"forceLevelFlight={subAmmunitionConfig.ForceLevelFlight}");
							break;
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("LoadConfig threw: " + ex);
		}
		return subAmmunitionConfig;
	}

	private static Ammunition.Type ResolveWeaponType(string t)
	{
		switch (t)
		{
		case "missile":
			return (Ammunition.Type)2;
		case "rbu":
			return (Ammunition.Type)3;
		case "asroc":
			return (Ammunition.Type)4;
		case "torpedo":
			return (Ammunition.Type)5;
		case "noisemaker":
			return (Ammunition.Type)6;
		case "chaff":
			return (Ammunition.Type)7;
		case "bomb":
			return (Ammunition.Type)8;
		case "unguidedrocket":
		case "aerialrocket":
			return (Ammunition.Type)9;
		case "sonobuoy":
			return (Ammunition.Type)8;
		case "moss":
			return (Ammunition.Type)5;
		case "airdepthcharge":
			return (Ammunition.Type)8;
		default:
			return (Ammunition.Type)1;
		}
	}

	private static SubLaunchType ResolveLaunchType(string explicitType, string physicalType)
	{
		if (!string.IsNullOrWhiteSpace(explicitType))
		{
			return ParseLaunchType(explicitType);
		}
		return InferLaunchType(physicalType);
	}

	private static string TypeMismatchReason(string subType, string physicalType)
	{
		switch (subType.Trim().ToLowerInvariant())
		{
		case "missile":
			if (!(physicalType == "missile"))
			{
				return "期望 missile，实际 " + physicalType;
			}
			return null;
		case "torpedo":
			if (!(physicalType == "torpedo"))
			{
				return "期望 torpedo，实际 " + physicalType;
			}
			return null;
		case "sonobuoy":
			if (!(physicalType == "sonobuoy"))
			{
				return "期望 sonobuoy，实际 " + physicalType;
			}
			return null;
		case "bomb":
			if (!(physicalType == "bomb"))
			{
				return "期望 bomb，实际 " + physicalType;
			}
			return null;
		case "parachutebomb":
			if (!(physicalType == "bomb"))
			{
				return "期望 bomb（伞降炸弹），实际 " + physicalType;
			}
			return null;
		case "unguidedrocket":
		case "aerialrocket":
			return "空射火箭（AerialRocket/UnguidedRocket）已禁用（不可作为子弹药）";
		case "rbu":
			return "RBU 已禁用（不可作为子弹药）";
		case "asroc":
			return "ASROC 已禁用（不可作为子弹药）";
		case "noisemaker":
			return "Noisemaker 已禁用（不可作为子弹药）";
		case "cluster":
			if (!(physicalType == "cluster"))
			{
				return "期望 cluster，实际 " + physicalType;
			}
			return null;
		case "moss":
			if (!(physicalType == "moss"))
			{
				return "期望 moss，实际 " + physicalType;
			}
			return null;
		case "paratrooper":
			if (!(physicalType == "paratrooper"))
			{
				return "期望 paratrooper，实际 " + physicalType;
			}
			return null;
		case "airdepthcharge":
			if (!(physicalType == "airdepthcharge"))
			{
				return "期望 airdepthcharge，实际 " + physicalType;
			}
			return null;
		case "chaff":
			return "Chaff 由独立 mod（ChaffReleaseMod）处理，SubAmmunitionMod 不支持作为子弹药";
		case "mlrs":
			return "MLRS 已禁用（不可作为子弹药）";
		case "projectile":
			return "Projectile 已禁用（不可作为子弹药）";
		case "fueltank":
			return "Fueltank 已禁用（不可作为子弹药）";
		default:
			return null;
		}
	}

	private static SubLaunchType ParseLaunchType(string s)
	{
		switch ((s ?? "").Trim().ToLowerInvariant())
		{
		case "missile":
			return SubLaunchType.Missile;
		case "unguidedrocket":
		case "aerialrocket":
		case "rbu":
		case "asroc":
		case "noisemaker":
			return SubLaunchType.Rocket;
		case "sonobuoy":
			return SubLaunchType.Sonobuoy;
		case "torpedo":
			return SubLaunchType.Torpedo;
		case "moss":
			return SubLaunchType.Torpedo;
		case "parachutebomb":
			return SubLaunchType.ParachuteBomb;
		case "airdepthcharge":
			return SubLaunchType.Bomb;
		default:
			return SubLaunchType.Bomb;
		}
	}

	private static SubLaunchType InferLaunchType(string typeStr)
	{
		switch (typeStr)
		{
		case "missile":
			return SubLaunchType.Missile;
		case "torpedo":
		case "moss":
			return SubLaunchType.Torpedo;
		case "sonobuoy":
			return SubLaunchType.Sonobuoy;
		case "parachutebomb":
			return SubLaunchType.ParachuteBomb;
		case "airdepthcharge":
			return SubLaunchType.Bomb;
		case "unguidedrocket":
		case "aerialrocket":
		case "rbu":
		case "asroc":
		case "noisemaker":
			return SubLaunchType.Rocket;
		default:
			return SubLaunchType.Bomb;
		}
	}

	internal static string ReadGeneralValue(string ammoName, string key)
	{
		return ReadAmmoIniValue(ammoName, "General", key, "").ToLowerInvariant();
	}

	private static string ReadAmmoIniValue(string ammoName, string section, string key, string def)
	{
		try
		{
			FileManager instance = Singleton<FileManager>.Instance;
			if ((Object)(object)instance != (Object)null && instance.Directories != null)
			{
				string file = instance.GetFile("ammunition/" + ammoName + ".ini", LayerKind.All);
				if (!string.IsNullOrEmpty(file) && File.Exists(file))
				{
					IniHandler val = SubAmmunitionIni.Open(file, false, false);
					if (val != null)
					{
						string text = val.readValue(section, key, def, false);
						if (text != null && !string.Equals(text, def, StringComparison.Ordinal))
						{
							return text.Trim();
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("ReadAmmoIniValue(main) threw (" + ammoName + "): " + ex);
		}
		try
		{
			TrulyObservableCollection<SearchDirectory> directories = Singleton<FileManager>.Instance.Directories;
			for (int num = ((Collection<SearchDirectory>)(object)directories).Count - 1; num >= 0; num--)
			{
				SearchDirectory val2 = ((Collection<SearchDirectory>)(object)directories)[num];
				if (val2.IsChecked)
				{
					string text2 = Path.Combine(val2.DirectoryInfo.FullName, "ammunition", ammoName + ".ini");
					if (File.Exists(text2))
					{
						IniHandler val3 = SubAmmunitionIni.Open(text2, false, false);
						if (val3 != null)
						{
							return (val3.readValue(section, key, def, false) ?? def).Trim();
						}
					}
				}
			}
		}
		catch (Exception ex2)
		{
			SubAmmunitionDebug.Key("ReadAmmoIniValue threw (" + ammoName + "): " + ex2);
		}
		return def;
	}

	private static int ReadAmmoIniInt(string ammoName, string section, string key, int def)
	{
		if (!int.TryParse(ReadAmmoIniValue(ammoName, section, key, def.ToString()), out var result))
		{
			return def;
		}
		return result;
	}

	private static float ReadAmmoIniFloat(string ammoName, string section, string key, float def)
	{
		if (!float.TryParse(ReadAmmoIniValue(ammoName, section, key, def.ToString(CultureInfo.InvariantCulture)), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return def;
		}
		return result;
	}

	private static string ReadTypeString(string ammoName)
	{
		return ReadGeneralValue(ammoName, "Type");
	}

	private static bool TryParseVector3(string s, out Vector3 v)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		v = Vector3.zero;
		if (string.IsNullOrWhiteSpace(s))
		{
			return false;
		}
		string[] array = s.Split(',');
		if (array.Length != 3)
		{
			return false;
		}
		if (!float.TryParse(array[0].Trim(), out var result))
		{
			return false;
		}
		if (!float.TryParse(array[1].Trim(), out var result2))
		{
			return false;
		}
		if (!float.TryParse(array[2].Trim(), out var result3))
		{
			return false;
		}
		v = new Vector3(result, result2, result3);
		return true;
	}
}
