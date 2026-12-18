using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SubAmmunitionMod;

/// <summary>
/// 原版对象表残留防抖（大量单位 + 子母弹密集投放时必现每帧刷屏 NRE）。
///
/// 【根因】0.8.4 的 WeaponBase.destroyObject 尾部有这么一段（约 2484 行）：
///     if (_isSubmunition &amp;&amp; _parentWeapon != null)
///         Singleton&lt;PoolManager&gt;.Instance.freeObject(..., _parentWeapon.gameObject, _parentWeapon);
/// 而 PoolManager.freeObject 只做 Object.Destroy(gameObject)，**从不调用
/// ObjectsManager.removeObject**。本 mod 在 LAUNCH 时会设置
/// `_isSubmunition = true; _parentWeapon = host;`（模拟原生子弹药），于是子弹药销毁时
/// 游戏会"顺手回收母弹"——直接 Destroy 母弹的 GameObject，却把它留在
/// ObjectsManager._listOfAllObjects 里，留下一个 Unity 假 null。
///
/// 母弹（akf-98 / rdcw_main）在发射时已被 AddObjectToItsTaskforce 登记，而 AKF-98 又是
/// Disappear=True（走 PendingCleanup 不自行销毁），所以销毁前一直躺在表里 → 每次子母弹
/// 销毁漏一个引用。累积到传感器扫描遍历到它时，就有：
///     UnitSensorCache.UnitsHaveRadarlLOS(...)  → (unit.transform)  → NullReferenceException
///     SensorSystemVisual.CheckObjectDetection(...) → (target.transform) → 同一个 NRE
/// 然后每帧刷屏。
///
/// 【处理】
///   ① 【治本】PoolManager.freeObject 前置 removeObject(obj)：Destroy 之前先摘表，
///      这样被残留的母弹会被正确清理。
///   ② 【保险】SensorSystemsLink.OnUpdate 前每帧清一次全场对象表 —— 覆盖所有传感器
///      (ESM / Visual / MAD) 的遍历，把任何其它来源的残留也摘掉。
///   ③ 【保险】UnitSensorCache 三个 LOS 查询：参数含死对象直接返回"无效/无视线"。
///
/// 安全兜底：反射不到就跳过该层，绝不误杀原版功能。
/// </summary>
internal static class EsmDeadObjectPatch
{
    private static FieldInfo _homeField;
    private static FieldInfo _contactsField;
    private static int _lastScanFrame = -1;
    private static int _lastScanCount = -1;
    private static int _totalRemoved;
    private static int _freeFixed;

    internal static void ApplyAll(Harmony harmony)
    {
        // ── ① 治本：对象池回收前先摘表 ──
        try
        {
            MethodInfo m = AccessTools.Method(typeof(PoolManager), "freeObject");
            if (m != null)
            {
                harmony.Patch(m, prefix: new HarmonyMethod(typeof(EsmDeadObjectPatch), nameof(FreeObjectPrefix)));
                SubAmmunitionDebug.Key("对象池修复：已挂 PoolManager.freeObject（回收前先 removeObject）");
            }
            else
            {
                SubAmmunitionDebug.Key("对象池修复：未找到 PoolManager.freeObject，跳过");
            }
        }
        catch (Exception e)
        {
            SubAmmunitionDebug.Key("对象池修复：挂载异常 " + e.Message);
        }

        // ── ② 保险：传感器扫描前清表 ──
        try
        {
            MethodInfo m = AccessTools.Method(typeof(SensorSystemsLink), "OnUpdate");
            if (m != null)
            {
                harmony.Patch(m, prefix: new HarmonyMethod(typeof(EsmDeadObjectPatch), nameof(SensorUpdatePrefix)));
                SubAmmunitionDebug.Key("对象表清理：已挂 SensorSystemsLink.OnUpdate");
            }
            else
            {
                SubAmmunitionDebug.Key("对象表清理：未找到 SensorSystemsLink.OnUpdate，跳过");
            }
        }
        catch (Exception e)
        {
            SubAmmunitionDebug.Key("对象表清理：挂载异常 " + e.Message);
        }

        // ── ③ 保险：LOS 查询参数防抖 ──
        PatchLoS(harmony, "UnitsHaveRadarlLOS");
        PatchLoS(harmony, "UnitsHaveVisualLOS");
        PatchBoolLoS(harmony, "UnitsHaveDirectlLOS");

        // ── ④ 保险：ESM 宿主已销毁时跳过（原崩点） ──
        try
        {
            MethodInfo m = AccessTools.Method(typeof(ESM), "createListOfPotentialContacts");
            if (m == null)
            {
                SubAmmunitionDebug.Key("ESM 死对象清理：未找到 ESM.createListOfPotentialContacts，跳过");
                return;
            }
            _homeField = AccessTools.Field(typeof(ESM), "_homeObject");
            _contactsField = AccessTools.Field(typeof(ESM), "_potentialContacts");
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(EsmDeadObjectPatch), nameof(CreateListPrefix)));
            SubAmmunitionDebug.Key("ESM 死对象清理：已挂 createListOfPotentialContacts（_homeObject="
                + (_homeField != null ? "ok" : "缺失") + "）");
        }
        catch (Exception e)
        {
            SubAmmunitionDebug.Key("ESM 死对象清理：挂载异常 " + e.Message);
        }
    }

    /// <summary>① freeObject 前置：Destroy GameObject 之前先把对象从全场对象表摘掉。</summary>
    private static void FreeObjectPrefix(GameObject mInstance, ObjectBase obj)
    {
        try
        {
            if (obj == null) return;
            ObjectsManager om = Singleton<ObjectsManager>.Instance;
            if (om == null) return;
            om.removeObject(obj);
            _freeFixed++;
            if (_freeFixed <= 5 || _freeFixed % 20 == 0)
            {
                SubAmmunitionDebug.Key("对象池修复：freeObject 前摘表 " + obj.GetType().Name
                    + "（累计 " + _freeFixed + "）");
            }
        }
        catch (Exception e)
        {
            SubAmmunitionDebug.Key("对象池修复：freeObject Prefix 异常 " + e.Message);
        }
    }

    /// <summary>② 所有传感器扫描之前清一次表（每帧一次）。</summary>
    private static void SensorUpdatePrefix()
    {
        try
        {
            if (Time.frameCount != _lastScanFrame)
            {
                _lastScanFrame = Time.frameCount;
                ScanOnce();
            }
        }
        catch (Exception e)
        {
            SubAmmunitionDebug.Key("对象表清理：Prefix 异常 " + e.Message);
        }
    }

    private static void PatchLoS(Harmony harmony, string name)
    {
        try
        {
            MethodInfo m = AccessTools.Method(typeof(UnitSensorCache), name);
            if (m == null) { SubAmmunitionDebug.Key("LoS 防抖：未找到 UnitSensorCache." + name + "，跳过"); return; }
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(EsmDeadObjectPatch), nameof(LoSStructPrefix)));
            SubAmmunitionDebug.Key("LoS 防抖：已挂 " + name);
        }
        catch (Exception e)
        {
            SubAmmunitionDebug.Key("LoS 防抖：挂 " + name + " 异常 " + e.Message);
        }
    }

    private static void PatchBoolLoS(Harmony harmony, string name)
    {
        try
        {
            MethodInfo m = AccessTools.Method(typeof(UnitSensorCache), name);
            if (m == null) { SubAmmunitionDebug.Key("LoS 防抖：未找到 UnitSensorCache." + name + "，跳过"); return; }
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(EsmDeadObjectPatch), nameof(LoSBoolPrefix)));
            SubAmmunitionDebug.Key("LoS 防抖：已挂 " + name);
        }
        catch (Exception e)
        {
            SubAmmunitionDebug.Key("LoS 防抖：挂 " + name + " 异常 " + e.Message);
        }
    }

    private static bool LoSStructPrefix(ObjectBase unit1, ObjectBase unit2, ref LineOfSightResult __result)
    {
        if (IsDead(unit1) || IsDead(unit2)) { __result = default; return false; }
        return true;
    }

    private static bool LoSBoolPrefix(ObjectBase unit1, ObjectBase unit2, ref bool __result)
    {
        if (IsDead(unit1) || IsDead(unit2)) { __result = false; return false; }
        return true;
    }

    private static bool CreateListPrefix(ESM __instance)
    {
        try
        {
            if (__instance == null) return false;
            if (_homeField != null)
            {
                ObjectBase home = _homeField.GetValue(__instance) as ObjectBase;
                if (IsDead(home))
                {
                    try { (_contactsField != null ? _contactsField.GetValue(__instance) as IList : null)?.Clear(); }
                    catch { }
                    return false;
                }
            }
        }
        catch (Exception e)
        {
            SubAmmunitionDebug.Key("ESM 死对象清理：Prefix 异常 " + e.Message);
        }
        return true;
    }

    /// <summary>Unity 假 null 判定。不碰 transform —— 对已销毁对象访问 .transform 本身就会抛。</summary>
    private static bool IsDead(ObjectBase o)
    {
        try { return o == null || o.IsDestroyed; }
        catch { return true; }
    }

    /// <summary>扫描全场对象表，剔除 GameObject 已销毁的残留项。每帧最多一次。</summary>
    private static void ScanOnce()
    {
        ObjectsManager om = Singleton<ObjectsManager>.Instance;
        if (om == null) return;
        List<ObjectBase> list = om._listOfAllObjects;
        if (list == null) return;

        int removed = 0;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            ObjectBase o = list[i];
            if (!IsDead(o)) continue;

            try
            {
                om.removeObject(o); // 顺带清掉 _listOfAllUnits / _listOfAllWeapons 等其它表
            }
            catch
            {
                try { list.RemoveAt(i); } catch { }
            }
            removed++;
        }

        if (removed > 0)
        {
            _totalRemoved += removed;
            if (removed != _lastScanCount) // 数量变化才报，避免刷屏
            {
                _lastScanCount = removed;
                SubAmmunitionDebug.Key("对象表清理：剔除已销毁对象 " + removed
                    + " 个（累计 " + _totalRemoved + "）");
            }
        }
        else
        {
            _lastScanCount = 0;
        }
    }
}
