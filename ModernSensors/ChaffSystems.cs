using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PlanAcShared;
using SeaPower;
using UnityEngine;

namespace ModernSensorsMod
{
    /// <summary>
    /// 让 Type=Chaff 的 ChaffCloud 支持弹药 ini 的 [OnBoardSystems] 与 [Models]：
    /// 原版 ChaffCloud.init 没有调用 WeaponBase.init，loadChaffCloudResource 也丢弃了 Models 段；
    /// 这里在 ChaffCloud.init 后补齐传感器挂载和模型实例化，并在每次抛撒时启用、每帧更新。
    /// </summary>
    internal sealed class ChaffExtras : MonoBehaviour
    {
        internal readonly List<SensorSystem> Sensors = new List<SensorSystem>();
        internal readonly List<GameObject> Mounts = new List<GameObject>();
        internal GameObject Model;
    }

    internal static class ChaffSystems
    {
        private static readonly FieldInfo LaunchedField =
            AccessTools.Field(typeof(WeaponBase), "_isLaunched");

        internal static void OnInit(ChaffCloud __instance)
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsChaff)) return;
                var state = __instance.GetComponent<ChaffExtras>();
                if (state == null) state = __instance.gameObject.AddComponent<ChaffExtras>();
                Cleanup(__instance, state);
                if (__instance._ap == null) return;
                BuildSensors(__instance, state);
                BuildModel(__instance, state);
                Diag.Log("Chaff 扩展初始化 " + __instance._ap._ammunitionFileName
                    + "：传感器=" + state.Sensors.Count + "，模型=" + (state.Model != null ? "有" : "无"));
            }
            catch (Exception e)
            {
                Diag.Log("错误：Chaff init 扩展异常：" + e);
            }
        }

        internal static void OnLaunch(ChaffCloud __instance)
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsChaff)) return;
                var state = __instance.GetComponent<ChaffExtras>();
                if (state == null) return;
                if (state.Model != null) state.Model.SetActive(true);
                foreach (var s in state.Sensors)
                {
                    if (s == null) continue;
                    try { s.Enable(false); }
                    catch (Exception e) { Diag.Log("警告：Chaff 传感器 Enable 失败：" + e.Message); }
                }
            }
            catch (Exception e)
            {
                Diag.Log("错误：Chaff launch 扩展异常：" + e);
            }
        }

        internal static void OnUpdateEveryFrame(ChaffCloud __instance)
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.ModernSensorsChaff)) return;
                if (__instance == null) return;
                if (LaunchedField != null && !(bool)LaunchedField.GetValue(__instance)) return;
                var state = __instance.GetComponent<ChaffExtras>();
                if (state == null || state.Sensors.Count == 0) return;
                foreach (var s in state.Sensors)
                {
                    if (s == null) continue;
                    try { s.OnUpdate(); }
                    catch (Exception e) { Diag.Log("警告：Chaff 传感器 OnUpdate 异常：" + e.Message); }
                }
            }
            catch (Exception e)
            {
                Diag.Log("错误：Chaff 更新扩展异常：" + e);
            }
        }

        private static void Cleanup(ChaffCloud chaff, ChaffExtras state)
        {
            try { chaff._sensors.Clear(); } catch { /* 忽略 */ }
            state.Sensors.Clear();
            foreach (var go in state.Mounts)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
            }
            state.Mounts.Clear();
            if (state.Model != null)
            {
                UnityEngine.Object.Destroy(state.Model);
                state.Model = null;
            }
        }

        private static void BuildSensors(ChaffCloud chaff, ChaffExtras state)
        {
            var ap = chaff._ap;
            if (ap == null) return;
            int index = 1;

            if (!string.IsNullOrEmpty(ap._radarList))
            {
                var mount = NewMount(chaff, state, new Vector3(0f, 0f - ap._sensorHeight, 0f));
                foreach (var raw in ap._radarList.Split(','))
                {
                    string name = raw.Trim();
                    if (string.IsNullOrEmpty(name)) continue;
                    try
                    {
                        var s = new SensorSystemRadar(chaff, name, mount);
                        s._transmitterRange = ap._transmitterRange;
                        s.Disable();
                        chaff._sensors.Add(s);
                        state.Sensors.Add(s);
                    }
                    catch (Exception e) { Diag.Log("警告：Chaff Radar=" + name + " 创建失败：" + e.Message); }
                }
            }

            if (!string.IsNullOrEmpty(ap._ecmList))
            {
                var mount = NewMount(chaff, state, new Vector3(0f, 0f - ap._sensorHeight, 0f));
                foreach (var raw in ap._ecmList.Split(','))
                {
                    string name = raw.Trim();
                    if (string.IsNullOrEmpty(name)) continue;
                    try
                    {
                        var s = new SensorSystemECM(chaff, name, mount);
                        s._sectionName = "Sensor_" + index++;
                        s.Disable();
                        chaff._sensors.Add(s);
                        state.Sensors.Add(s);
                    }
                    catch (Exception e) { Diag.Log("警告：Chaff ECM=" + name + " 创建失败：" + e.Message); }
                }
            }

            if (!string.IsNullOrEmpty(ap._sonarList))
            {
                var mount = NewMount(chaff, state, new Vector3(0f, ap._sonarDepth, 0f));
                foreach (var raw in ap._sonarList.Split(','))
                {
                    string name = raw.Trim();
                    if (string.IsNullOrEmpty(name)) continue;
                    try
                    {
                        var s = new SensorSystemSonar(chaff, name, mount);
                        s._transmitterRange = ap._transmitterRange;
                        s.Disable();
                        chaff._sensors.Add(s);
                        state.Sensors.Add(s);
                    }
                    catch (Exception e) { Diag.Log("警告：Chaff Sonar=" + name + " 创建失败：" + e.Message); }
                }
            }
        }

        private static GameObject NewMount(ChaffCloud chaff, ChaffExtras state, Vector3 localPos)
        {
            var go = new GameObject("Dummy Sensor Mount");
            go.transform.SetParent(chaff.transform, false);
            go.transform.localPosition = localPos;
            state.Mounts.Add(go);
            return go;
        }

        private static void BuildModel(ChaffCloud chaff, ChaffExtras state)
        {
            var ap = chaff._ap;
            if (ap == null) return;
            try
            {
                var ini = Utils.openIniFile("/ammunition", "/" + ap._ammunitionFileName + ".ini", false, true);
                if (ini == null || !ini.doesSectionExist("Models")) return;

                string folder = ini.readValue("Models", "ResourcesFolder", "", performLogging: false);
                string root = ini.readValue("Models", "ResourcesRoot", "", performLogging: false);
                if (string.IsNullOrEmpty(root)) return;
                string matFolder = ini.readValue("Models", "ResourcesMaterialFolder", folder, performLogging: false);
                string matName = ini.readValue("Models", "ResourcesMaterial", "", performLogging: false);
                string meshName = ini.readValue("Models", "ResourcesMesh", "", performLogging: false);

                var loader = Singleton<ResourceLoader>.Instance;
                if (loader == null) return;
                var prefab = loader.getGameObjectResource(folder + root, suppressError: true);
                if (prefab == null)
                {
                    Diag.Log("警告：Chaff Models 未找到资源 '" + folder + root + "'，跳过模型");
                    return;
                }
                Material mat = null;
                if (!string.IsNullOrEmpty(matName))
                    mat = loader.getMaterialResource(System.IO.Path.Join(matFolder, matName), suppressError: true);

                var model = UnityEngine.Object.Instantiate(prefab, chaff.transform);
                model.name = "ChaffModel";
                model.transform.localPosition = Vector3.zero;
                model.transform.localEulerAngles = Vector3.zero;

                Transform meshT = null;
                if (!string.IsNullOrEmpty(meshName))
                {
                    meshT = FindDeep(model.transform, meshName);
                }
                Transform target = meshT != null ? meshT : model.transform;
                if (mat != null)
                {
                    var mr = target.GetComponent<MeshRenderer>();
                    if (mr == null) mr = model.GetComponentInChildren<MeshRenderer>(true);
                    if (mr != null) mr.material = mat;
                }
                if (ini.doesKeyExist("Models", "ResourcesMeshPosition"))
                    target.localPosition = ini.readValue("Models", "ResourcesMeshPosition", Vector3.zero, performLogging: false);
                if (ini.doesKeyExist("Models", "ResourcesMeshRotation"))
                    target.localEulerAngles = ini.readValue("Models", "ResourcesMeshRotation", Vector3.zero, performLogging: false);
                if (ini.doesKeyExist("Models", "ResourcesMeshScale"))
                    target.localScale = ini.readValue("Models", "ResourcesMeshScale", Vector3.one, performLogging: false);

                // 模型只做外观/诱饵，不参与物理碰撞
                foreach (var col in model.GetComponentsInChildren<Collider>(true))
                {
                    try { col.enabled = false; } catch { /* 忽略 */ }
                }
                state.Model = model;
            }
            catch (Exception e)
            {
                Diag.Log("错误：Chaff Models 加载异常：" + e.Message);
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = FindDeep(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
