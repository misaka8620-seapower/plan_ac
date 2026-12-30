using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Noesis;
using PlanAcShared;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UniRx;
using UnityEngine;

namespace GroundModuleTargetMod
{
    /// <summary>菜单里的一项攻击选择。</summary>
    internal sealed class GmtAttackSpec
    {
        public string Label;
        public bool Enabled = true;
        public bool Forced;
        public LandUnitParameters.TargetPoint Point;
        public SensorSystemRadar Radar;
    }

    /// <summary>
    /// 右键菜单“自动攻击 / 指定模块”的核心：
    ///  · 2D 地图选中武器（AttackingState.MouseAction）
    ///  · 3D 场景选中武器（InputHandler.handleMouseInputs）
    ///  · 选中地面单位（UnitSelectedState，地面发射的火箭弹/导弹走原版 AI 自动攻击）
    /// </summary>
    internal static class GmtMenu
    {
        private const BindingFlags Priv = BindingFlags.Instance | BindingFlags.NonPublic;
        private static Type _attackingType;
        private static PropertyInfo _sourceProp, _ammoStrProp, _ammoProp;
        private static FieldInfo _salvoField, _waypointEditField, _managerField;
        private static MethodInfo _normalAttack, _seekerMatch, _checkCeaseFire;
        private static bool _reflected;

        private static readonly Dictionary<Type, MethodInfo> _unitAutoAttackCache = new Dictionary<Type, MethodInfo>();
        private static readonly Dictionary<Type, PropertyInfo> _selectedCache = new Dictionary<Type, PropertyInfo>();

        private static void EnsureReflection()
        {
            if (_reflected) return;
            _reflected = true;
            try
            {
                _attackingType = AccessTools.TypeByName("SeapowerUI.ViewModels.AttackingState");
                if (_attackingType == null) return;
                _sourceProp = _attackingType.GetProperty("Source", BindingFlags.Public | BindingFlags.Instance);
                _ammoStrProp = _attackingType.GetProperty("Ammunition", BindingFlags.Public | BindingFlags.Instance);
                _ammoProp = _attackingType.GetProperty("Ammo", BindingFlags.Public | BindingFlags.Instance);
                _salvoField = _attackingType.GetField("_salvoSize", Priv);
                _waypointEditField = _attackingType.GetField("_isWaypointEdit", Priv);
                _managerField = _attackingType.GetField("_manager", Priv);
                _normalAttack = _attackingType.GetMethod("NormalAttack", Priv, null,
                    new[] { typeof(object), typeof(GeoPosition), typeof(int) }, null);
                _seekerMatch = _attackingType.GetMethod("DoesCurrentLaunchSeekerMatchTarget", Priv, null,
                    new[] { typeof(AmmunitionParameters), typeof(ObjectBase) }, null);
                _checkCeaseFire = _attackingType.GetMethod("CheckCeaseFire", Priv, null,
                    new[] { typeof(ObjectBase), typeof(bool) }, null);
            }
            catch (Exception e)
            {
                GmtLog.Warn("反射 AttackingState 失败: " + e.Message);
            }
        }

        public static bool IsCtrlDown()
        {
            // 原版 Ctrl+右键 = 齐射2、Alt+右键 = 齐射4、Shift+右键 = 不退出攻击状态/编队，都已被占用；
            // U 键在原版 controls.ini 和代码里都未占用，用作菜单键（U + 右键）。
            return Input.GetKey(KeyCode.U);
        }

        public static bool TryGetAttackingContext(object state, out ObjectBase source, out string ammoStr, out Ammunition ammo)
        {
            source = null; ammoStr = null; ammo = null;
            EnsureReflection();
            if (state == null || _sourceProp == null || _ammoStrProp == null || _ammoProp == null) return false;
            try
            {
                source = _sourceProp.GetValue(state) as ObjectBase;
                ammoStr = _ammoStrProp.GetValue(state) as string;
                ammo = _ammoProp.GetValue(state) as Ammunition;
            }
            catch { return false; }
            return source != null && ammo != null && ammo._ap != null && !string.IsNullOrEmpty(ammoStr);
        }

        // ───────────────────────── 2D 地图：AttackingState.MouseAction ─────────────────────────

        public static bool TryHandleRightClick(object state, object v, RoutedEventArgs args, GeoPosition mousePosition, ref bool handled, ref HitTestResultBehavior result)
        {
            if (!PlanAcGate.IsEnabled(PlanAcGate.GroundModuleTarget)) return true;
            if (!(args is MouseButtonEventArgs mbea) || mbea.RightButton != MouseButtonState.Pressed) return true;
            if (!IsCtrlDown())
            {
                // 非 U 的普通右键攻击 = 原版自动攻击：清掉该目标上残留的模块指定
                if (v is MapUnitViewModel mv)
                {
                    var t = mv.Unit != null ? mv.Unit.BaseObject : null;
                    if (t is LandUnit l) GmtForcedTargets.Clear(l);
                }
                return true;
            }
            if (!(v is MapUnitViewModel mvm))
            {
                GmtLog.Info("[AttackingState U右键] v=" + (v != null ? v.GetType().FullName : "null") + "，不是 MapUnitViewModel");
                return true;
            }
            var target = mvm.Unit != null ? mvm.Unit.BaseObject : null;
            var land = target as LandUnit;
            if (land == null)
            {
                GmtLog.Info("[AttackingState U右键] 目标不是 LandUnit: " + (target != null ? target.GetType().Name + "/" + target.getUIDAndName() : "null"));
                return true;
            }

            if (!TryGetAttackingContext(state, out var source, out var ammoStr, out var ammo)) return true;
            var ap = ammo._ap;
            string tag = "[AttackingState U右键] ";
            if (!source.isUnit() || source.IsDestroyed) return true;
            if (ReferenceEquals(source, land)) return true;
            if (!(land._isMobile == false)) return true;
            var pts = land.LandUnitParams != null ? land.LandUnitParams._targetPoints : null;
            if (pts == null || pts.Count <= 1) return true;
            if (!IsStrikeType(ap)) return true;

            bool isArm;
            try { isArm = ap.GuidanceTypeForTarget(land) == AmmunitionParameters.GuidanceType.AntiRadiationHoming; }
            catch { return true; }

            try
            {
                if (_seekerMatch != null)
                {
                    bool sm = (bool)_seekerMatch.Invoke(state, new object[] { ap, land });
                    if (!sm) return true;
                }
            }
            catch { return true; }

            GmtLog.Info(tag + "目标=" + land.getUIDAndName() + " 模块数=" + pts.Count
                + " 攻击方=" + source.getUIDAndName() + " 选中弹药=" + ammoStr + " apType=" + ap._type + " 子类型=" + ap._subType);

            var specs = BuildSpecs(source, ammoStr, ammo, land, isArm || IsWaypointEdit(state));
            if (specs == null) return true;
            int salvo = ComputeSalvo(state);
            bool shown = ShowAttackMenu(specs, spec =>
            {
                Execute2DAttack(state, v, mousePosition, salvo, land, spec);
            });
            if (!shown) return true;
            GmtLog.Info(tag + "已弹出菜单，项数=" + (specs.Count + 1));
            handled = true;
            result = HitTestResultBehavior.Stop;
            return false;
        }

        private static bool IsWaypointEdit(object state)
        {
            try { return _waypointEditField != null && (bool)_waypointEditField.GetValue(state); }
            catch { return false; }
        }

        private static int ComputeSalvo(object state)
        {
            try
            {
                if (_salvoField != null)
                {
                    int stored = (int)_salvoField.GetValue(state);
                    if (stored > 0) return stored;
                }
            }
            catch { /* 忽略 */ }
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) return 4;
            return 1;
        }

        private static void Execute2DAttack(object state, object v, GeoPosition mousePosition, int salvo, LandUnit land, GmtAttackSpec spec)
        {
            RunWithBinding(land, spec, () =>
            {
                try
                {
                    if (_normalAttack == null) { GmtLog.Warn("未找到原版 NormalAttack，下单失败"); return; }
                    _normalAttack.Invoke(state, new object[] { v, mousePosition, salvo });
                }
                catch (Exception e)
                {
                    GmtLog.Warn("原版 NormalAttack 反射调用失败: " + (e.InnerException != null ? e.InnerException.Message : e.Message));
                    return;
                }
                FinishVanillaAttack(state);
            });
        }

        /// <summary>复刻原版 AttackingState 右键攻击成功后的收尾：非 Shift 时停火 + 弹出 AttackingState。</summary>
        private static void FinishVanillaAttack(object state)
        {
            try
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) return;
                var source = _sourceProp.GetValue(state) as ObjectBase;
                bool waypointEdit = IsWaypointEdit(state);
                if (!waypointEdit && source != null && source.IsAirUnit)
                {
                    if (_checkCeaseFire != null)
                    {
                        if (source.IsFormationLeader && source.Formation != null && source.Formation.Stations != null)
                        {
                            for (int i = 0; i < source.Formation.Stations.Count; i++)
                            {
                                var u = source.Formation.Stations[i].UnitObject;
                                if (u != null && u.FollowingFormation)
                                    _checkCeaseFire.Invoke(state, new object[] { u, u != source });
                            }
                        }
                        else
                        {
                            _checkCeaseFire.Invoke(state, new object[] { source, false });
                        }
                    }
                }
                if (_managerField != null)
                {
                    var manager = _managerField.GetValue(state) as InteractionStateManager;
                    if (manager != null) manager.PopState();
                }
            }
            catch (Exception e)
            {
                GmtLog.Warn("原版攻击收尾异常: " + e.Message);
            }
        }

        // ───────────────────────── 3D 场景：InputHandler.handleMouseInputs ─────────────────────────

        /// <summary>3D 场景下选中武器 + Ctrl+右键地面单位：走和 2D 一样的菜单。返回 true 表示已弹菜单、要拦掉原版直接发射。</summary>
        public static bool TryHandle3DRightClick(InputHandler handler, Camera cam)
        {
            if (!PlanAcGate.IsEnabled(PlanAcGate.GroundModuleTarget)) return false;
            if (cam == null) return false;
            if (!Input.GetMouseButtonDown(1)) return false;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) return false;
            if (Singleton<MouseControlState>.Instance.getState() != MouseControlState.State.All) return false;
            if (DM._isMouseOver) return false;
            if (Singleton<CameraManager>.InstanceExists() && Singleton<CameraManager>.Instance.IsOpticalViewActive) return false;

            var mgv = Globals._mainGameViewModel;
            if (mgv == null) return false;
            object state = mgv.StateManager != null && mgv.StateManager.CurrentState != null
                ? (object)mgv.StateManager.CurrentState.Value : null;
            if (!TryGetAttackingContext(state, out var source, out var ammoStr, out var ammo)) return false;

            // 与 InputHandler.handleMouseInputs 相同的射线命中顺序
            Vector3 mp = Input.mousePosition;
            Ray ray = cam.ScreenPointToRay(SeapowerUI.Pip3DView.RemapMouse(mp));
            var hits = new RaycastHit[50];
            int n = Physics.RaycastNonAlloc(ray, hits, 1000f);
            ObjectBase target = null;
            for (int j = 0; j < n; j++)
            {
                var comp = hits[j].transform.GetComponent<ObjectBase>();
                if (comp == null) comp = hits[j].transform.root.GetComponent<ObjectBase>();
                if (comp != null && (comp.isUnit() || comp.isWeapon()) && comp._type != ObjectBase.ObjectType.Chaff)
                {
                    target = comp;
                    break;
                }
            }
            if (!(target is LandUnit land)) return false;

            if (!IsCtrlDown())
            {
                // 非 U 的普通右键 = 原版直接攻击，清绑定
                GmtForcedTargets.Clear(land);
                return false;
            }
            if (ReferenceEquals(source, land)) return false;
            if (land._isMobile) return false;
            var pts = land.LandUnitParams != null ? land.LandUnitParams._targetPoints : null;
            if (pts == null || pts.Count <= 1) return false;
            var ap = ammo._ap;
            if (!IsStrikeType(ap)) return false;
            bool isArm;
            try { isArm = ap.GuidanceTypeForTarget(land) == AmmunitionParameters.GuidanceType.AntiRadiationHoming; }
            catch { return false; }
            if (!source.isUnit() || source.IsDestroyed) return false;

            GmtLog.Info("[3D U右键] 目标=" + land.getUIDAndName() + " 模块数=" + pts.Count
                + " 攻击方=" + source.getUIDAndName() + " 选中弹药=" + ammoStr + " apType=" + ap._type);

            var specs = BuildSpecs(source, ammoStr, ammo, land, false);
            if (specs == null) return false;
            int salvo = ComputeSalvo(state);
            bool shown = ShowAttackMenu(specs, spec =>
            {
                Execute3DAttack(source, ammoStr, land, salvo, spec);
            });
            if (!shown) return false;
            GmtLog.Info("[3D U右键] 已弹出菜单，项数=" + (specs.Count + 1));
            return true;
        }

        private static void Execute3DAttack(ObjectBase source, string ammoStr, LandUnit land, int salvo, GmtAttackSpec spec)
        {
            RunWithBinding(land, spec, () =>
            {
                try
                {
                    AttackTask at = source._userRoot != null ? source._userRoot.AddTaskNow<AttackTask>() : null;
                    if (at == null) { GmtLog.Warn("AddTaskNow<AttackTask> 返回空"); return; }
                    at.targetObject.value = land;
                    at.salvo.value = salvo;
                    at._displayOrderText = true;
                    at.ammunitionForEngage.value = ammoStr;
                    if (!Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift))
                    {
                        var mgv = Globals._mainGameViewModel;
                        if (mgv != null && mgv.StateManager != null) mgv.StateManager.PopState();
                    }
                }
                catch (Exception e)
                {
                    GmtLog.Warn("3D 攻击下单异常: " + e.Message);
                }
            });
        }

        // ───────────────────────── 选中地面单位（无武器选择）走原版右键菜单 ─────────────────────────

        /// <summary>把攻击项塞进原版 MapUnitViewModel.GetContextMenuItems 菜单（仅地面单位选中状态）。</summary>
        public static void InjectGroundUnitContextMenu(MapUnitViewModel mvm, TrulyObservableCollection<ContextMenuItem> result)
        {
            if (!PlanAcGate.IsEnabled(PlanAcGate.GroundModuleTarget)) return;
            if (mvm == null || result == null) return;
            var vehicle = mvm.Unit;
            if (vehicle == null) return;
            if (!(vehicle.BaseObject is LandUnit land)) return;
            if (land._isMobile) return;
            var pts = land.LandUnitParams != null ? land.LandUnitParams._targetPoints : null;
            if (pts == null || pts.Count <= 1) return;

            var mgv = Globals._mainGameViewModel;
            if (mgv == null) return;
            object state = mgv.StateManager != null && mgv.StateManager.CurrentState != null
                ? (object)mgv.StateManager.CurrentState.Value : null;
            var autoAttack = FindUnitAutoAttack(state);
            if (autoAttack == null) return; // 不是 UnitSelectedState
            var attacker = ExtractSelectedObject(state);
            if (attacker == null || attacker.IsDestroyed || !attacker.isUnit() || !attacker.AcceptsOrdersFromPlayer) return;
            if (!(attacker is LandUnit)) return; // 只给地面发射单位（空中单位要求先选武器）
            if (ReferenceEquals(attacker, land)) return;

            if (!PickGroundUnitAmmo(attacker, land, out var ammoStr, out var ammo)) return;
            var specs = BuildSpecs(attacker, ammoStr, ammo, land, false);
            if (specs == null) return;

            GmtLog.Info("[地面单位菜单] 目标=" + land.getUIDAndName() + " 攻击方=" + attacker.getUIDAndName() + " 弹药=" + ammoStr);
            var items = new List<ContextMenuItem>();
            items.Add(new ContextMenuItem(GmtUiText.T("AutoAttack", "自动攻击", "Auto attack"), null, new DelegateCommand(_ =>
            {
                ExecuteUnitAutoAttack(state, autoAttack, mvm, attacker, land, null);
            })));
            for (int i = 0; i < specs.Count; i++)
            {
                var captured = specs[i];
                ReadOnlyReactiveProperty<bool> enabled = captured.Enabled ? null
                    : new ReactiveProperty<bool>(false).ToReadOnlyReactiveProperty();
                items.Add(new ContextMenuItem(captured.Label, null, new DelegateCommand(_ =>
                {
                    ExecuteUnitAutoAttack(state, autoAttack, mvm, attacker, land, captured);
                }), enabled));
            }
            for (int i = 0; i < items.Count; i++) result.Insert(i, items[i]);
        }

        private static void ExecuteUnitAutoAttack(object state, MethodInfo autoAttack, MapUnitViewModel mvm, ObjectBase attacker, LandUnit land, GmtAttackSpec spec)
        {
            RunWithBinding(land, spec, () =>
            {
                try
                {
                    autoAttack.Invoke(state, new object[] { mvm, attacker });
                }
                catch (Exception e)
                {
                    GmtLog.Warn("原版 UnitSelectedState.AutoAttack 反射调用失败: " + (e.InnerException != null ? e.InnerException.Message : e.Message));
                    try
                    {
                        if (attacker is Aircraft)
                        {
                            if (attacker._ai != null) attacker._ai._objectsToDestroyList.Add(land);
                        }
                        else if (attacker._ai != null)
                        {
                            attacker._ai.AutoAttackByClick(land, Ammunition.Type.None, ignoreExecuting: true);
                        }
                    }
                    catch (Exception e2) { GmtLog.Warn("回退攻击失败: " + e2.Message); }
                }
            });
        }

        private static MethodInfo FindUnitAutoAttack(object state)
        {
            if (state == null) return null;
            var type = state.GetType();
            MethodInfo mi;
            if (!_unitAutoAttackCache.TryGetValue(type, out mi))
            {
                mi = type.GetMethod("AutoAttack", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                    null, new[] { typeof(MapUnitViewModel), typeof(ObjectBase) }, null);
                _unitAutoAttackCache[type] = mi;
            }
            return mi;
        }

        private static ObjectBase ExtractSelectedObject(object state)
        {
            if (state == null) return null;
            try
            {
                var type = state.GetType();
                PropertyInfo pi;
                if (!_selectedCache.TryGetValue(type, out pi))
                {
                    pi = type.GetProperty("Selected", BindingFlags.Public | BindingFlags.Instance);
                    _selectedCache[type] = pi;
                }
                if (pi == null) return null;
                object sel = pi.GetValue(state);
                var v = sel as Vehicle;
                if (v != null) return v.BaseObject;
                return sel as ObjectBase;
            }
            catch { return null; }
        }

        public static bool PickGroundUnitAmmo(ObjectBase attacker, LandUnit target, out string ammoStr, out Ammunition ammo)
        {
            ammoStr = null; ammo = null;
            var dict = attacker.AmmunitionAmountDictionary;
            if (dict == null) return false;
            Ammunition firstArm = null; string firstArmStr = null;
            foreach (var kv in dict)
            {
                if (kv.Value <= 0) continue;
                var a = attacker.getAmmunitionByName(kv.Key);
                var ap = a != null ? a._ap : null;
                if (ap == null || !IsStrikeType(ap)) continue;
                bool isArm;
                try { isArm = ap.GuidanceTypeForTarget(target) == AmmunitionParameters.GuidanceType.AntiRadiationHoming; }
                catch { continue; }
                if (isArm)
                {
                    if (firstArm == null && CanLandAttackIgnoreSignal(ap, target)) { firstArm = a; firstArmStr = kv.Key; }
                }
                else
                {
                    bool sec;
                    try { if (attacker.DoesAmmoMatchTarget(ap, target, out sec, true)) { ammoStr = kv.Key; ammo = a; return true; } }
                    catch { /* 忽略 */ }
                }
            }
            if (firstArm != null) { ammoStr = firstArmStr; ammo = firstArm; return true; }
            return false;
        }

        // ───────────────────────── 菜单构建/显示 ─────────────────────────

        /// <summary>构造菜单项（自动攻击不在这里，由调用方加）；返回 null 表示不该弹菜单（如 ARH 开机雷达≤1）。</summary>
        private static List<GmtAttackSpec> BuildSpecs(ObjectBase source, string ammoStr, Ammunition ammo, LandUnit land, bool ignoreSituational)
        {
            if (source == null || ammo == null || ammo._ap == null || land == null) return null;
            var ap = ammo._ap;
            if (!IsStrikeType(ap)) return null;
            var pts = land.LandUnitParams != null ? land.LandUnitParams._targetPoints : null;
            if (pts == null || pts.Count <= 1) return null;

            bool isArm;
            try { isArm = ap.GuidanceTypeForTarget(land) == AmmunitionParameters.GuidanceType.AntiRadiationHoming; }
            catch { return null; }

            string destroyedSuffix = GmtUiText.T("DestroyedSuffix", "（已摧毁）", " (destroyed)");
            var specs = new List<GmtAttackSpec>();

            if (isArm)
            {
                var radars = CollectPoweredRadars(pts, out _);
                if (radars.Count <= 1) return null; // 只有一个开机雷达：不出选项
                var labels = new List<string>();
                for (int i = 0; i < radars.Count; i++) labels.Add(ModuleName(radars[i].Point, land, radars[i].Index));
                DisambiguateLabels(labels);
                for (int i = 0; i < radars.Count; i++)
                {
                    specs.Add(new GmtAttackSpec
                    {
                        Label = labels[i],
                        Forced = true,
                        Point = radars[i].Point,
                        Radar = radars[i].Radar
                    });
                }
                return specs;
            }

            try
            {
                bool sec;
                if (!source.DoesAmmoMatchTarget(ap, land, out sec, ignoreSituational)) return null;
            }
            catch { return null; }

            var names = new List<string>();
            for (int i = 0; i < pts.Count; i++) names.Add(ModuleName(pts[i], land, i));
            DisambiguateLabels(names);
            for (int i = 0; i < pts.Count; i++)
            {
                var tp = pts[i];
                bool destroyed = GmtForcedTargets.AllDestroyed(tp);
                specs.Add(new GmtAttackSpec
                {
                    Label = destroyed ? names[i] + destroyedSuffix : names[i],
                    Enabled = !destroyed,
                    Forced = true,
                    Point = tp,
                    Radar = null
                });
            }
            return specs;
        }

        private static bool ShowAttackMenu(List<GmtAttackSpec> specs, Action<GmtAttackSpec> onPick)
        {
            if (specs == null) return false;
            try
            {
                string autoLabel = GmtUiText.T("AutoAttack", "自动攻击", "Auto attack");
                var coll = new TrulyObservableCollection<ContextMenuItem>();
                coll.Add(new ContextMenuItem(autoLabel, null, new DelegateCommand(_ =>
                {
                    onPick(null);
                })));
                for (int i = 0; i < specs.Count; i++)
                {
                    var s = specs[i];
                    ReadOnlyReactiveProperty<bool> enabled = s.Enabled ? null
                        : new ReactiveProperty<bool>(false).ToReadOnlyReactiveProperty();
                    coll.Add(new ContextMenuItem(s.Label, null, new DelegateCommand(_ =>
                    {
                        onPick(s);
                    }), enabled));
                }
                var mgv = MainGameView.Instance;
                var canvas = mgv != null ? mgv.ContextMenuCanvas : null;
                if (canvas == null) return false;
                canvas.ContextMenu.ItemsSource = coll;
                canvas.ContextMenu.IsOpen = true;
                return true;
            }
            catch (Exception e)
            {
                GmtLog.Warn("弹出右键菜单失败: " + e.Message);
                return false;
            }
        }

        // ───────────────────────── 绑定与执行 ─────────────────────────

        /// <summary>设置/清除模块绑定后执行菜单动作；spec == null 表示“自动攻击”。</summary>
        private static void RunWithBinding(LandUnit land, GmtAttackSpec spec, Action action)
        {
            bool prev = GmtForcedTargets.MenuInvoking;
            GmtForcedTargets.MenuInvoking = true;
            try
            {
                if (spec != null && spec.Forced)
                {
                    if (spec.Radar != null)
                    {
                        if (GmtForcedTargets.RadarUsable(spec.Radar))
                        {
                            GmtForcedTargets.BindRadar(land, spec.Point, spec.Radar);
                        }
                        else
                        {
                            GmtForcedTargets.Clear(land);
                            GmtLog.Info("所选雷达在点击前已关机/被毁，改为自动攻击: " + land.getUIDAndName());
                        }
                    }
                    else if (!GmtForcedTargets.AllDestroyed(spec.Point))
                    {
                        GmtForcedTargets.Bind(land, spec.Point);
                    }
                    else
                    {
                        GmtForcedTargets.Clear(land);
                        GmtLog.Info("所选模块在点击前已被摧毁，改为自动攻击: " + land.getUIDAndName());
                    }
                }
                else
                {
                    GmtForcedTargets.Clear(land);
                }

                try { action?.Invoke(); }
                catch (Exception e) { GmtLog.Warn("菜单执行异常: " + e.Message); }
            }
            finally
            {
                GmtForcedTargets.MenuInvoking = prev;
            }
        }

        // ───────────────────────── 模块命名/翻译（同前） ─────────────────────────

        private static string ModuleName(LandUnitParameters.TargetPoint tp, LandUnit land, int index)
        {
            string ws = WeaponOrSensorLabel(tp);
            if (!string.IsNullOrEmpty(ws)) return ws;

            string raw = null;
            if (!string.IsNullOrEmpty(tp._description))
            {
                string d = tp._description.Trim();
                if (d.Length > 0 && !IsGenericDescription(d)) raw = d;
            }
            if (raw == null) raw = LabelFromSystems(tp);
            if (raw == null) raw = NearestColliderLabel(tp, land);
            if (!string.IsNullOrEmpty(raw)) return GmtUiText.Module(raw);
            if (!string.IsNullOrEmpty(tp._name)) return tp._name;
            return "TargetPoint" + (index + 1);
        }

        private static bool IsGenericDescription(string d)
        {
            if (string.IsNullOrEmpty(d)) return true;
            if (string.Equals(d, "False", StringComparison.OrdinalIgnoreCase) || string.Equals(d, "TODO", StringComparison.OrdinalIgnoreCase)) return true;
            if (d.StartsWith("HitZone", StringComparison.OrdinalIgnoreCase))
            {
                string rest = d.Substring("HitZone".Length).Trim();
                int n;
                if (rest.Length > 0 && int.TryParse(rest, out n)) return true;
            }
            return false;
        }

        private static string WeaponOrSensorLabel(LandUnitParameters.TargetPoint tp)
        {
            if (tp._associatedSystems == null || tp._associatedSystems.Count == 0) return null;
            string first = null, second = null;
            for (int i = 0; i < tp._associatedSystems.Count; i++)
            {
                var s = tp._associatedSystems[i];
                if (s == null) continue;
                if (!(s is WeaponSystem) && !(s is SensorSystem)) continue;
                string n = null;
                try
                {
                    if (s.DisplayName != null && !string.IsNullOrEmpty(s.DisplayName.Value)) n = s.DisplayName.Value.Trim();
                    if (string.IsNullOrEmpty(n)) n = s._systemName;
                    if (string.IsNullOrEmpty(n)) n = s._sectionName;
                }
                catch { n = null; }
                if (string.IsNullOrEmpty(n)) continue;
                if (first == null) first = n;
                else if (second == null && !string.Equals(first, n)) second = n;
            }
            if (first == null) return null;
            return second != null ? first + " / " + second : first;
        }

        private static void DisambiguateLabels(List<string> labels)
        {
            if (labels == null || labels.Count < 2) return;
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < labels.Count; i++)
            {
                string k = labels[i] ?? "";
                counts[k] = counts.ContainsKey(k) ? counts[k] + 1 : 1;
            }
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < labels.Count; i++)
            {
                string k = labels[i] ?? "";
                if (counts[k] <= 1) continue;
                int n = seen.ContainsKey(k) ? seen[k] + 1 : 1;
                seen[k] = n;
                labels[i] = k + " " + n;
            }
        }

        private static string LabelFromSystems(LandUnitParameters.TargetPoint tp)
        {
            if (tp._associatedSystems == null || tp._associatedSystems.Count == 0) return null;
            string first = null;
            string second = null;
            for (int i = 0; i < tp._associatedSystems.Count; i++)
            {
                var s = tp._associatedSystems[i];
                if (s == null) continue;
                string lbl = LabelOfSystem(s);
                if (string.IsNullOrEmpty(lbl)) continue;
                if (first == null) first = lbl;
                else if (second == null && !string.Equals(first, lbl)) second = lbl;
            }
            if (first == null) return null;
            return second != null ? first + " / " + second : first;
        }

        private static string LabelOfSystem(BaseSystem s)
        {
            try
            {
                if (s is HitZoneSystem)
                {
                    string cn = FirstColliderLabel(s);
                    return string.IsNullOrEmpty(cn) ? null : cn;
                }
                string dn = s.DisplayName != null ? s.DisplayName.Value : null;
                if (!string.IsNullOrEmpty(dn) && !IsGenericSystemName(dn, s)) return dn.Trim();
                if (!string.IsNullOrEmpty(s._systemName) && !IsGenericSystemName(s._systemName, s)) return s._systemName.Trim();
                string c = FirstColliderLabel(s);
                if (!string.IsNullOrEmpty(c)) return c;
                if (!string.IsNullOrEmpty(s._sectionName) && !IsGenericSystemName(s._sectionName, s)) return s._sectionName;
                return null;
            }
            catch { return null; }
        }

        private static bool IsGenericSystemName(string name, BaseSystem s)
        {
            if (string.IsNullOrEmpty(name)) return true;
            string n = name.Trim();
            if (n.Length == 0) return true;
            if (n.StartsWith("HitZone", StringComparison.OrdinalIgnoreCase)) return true;
            if (s != null && string.Equals(n, s._sectionName, StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(n, "HitZone", StringComparison.OrdinalIgnoreCase)
                || string.Equals(n, "Generic", StringComparison.OrdinalIgnoreCase);
        }

        private static string FirstColliderLabel(BaseSystem s)
        {
            try
            {
                if (s == null || s._colliders == null) return null;
                for (int i = 0; i < s._colliders.Count; i++)
                {
                    var hb = s._colliders[i];
                    if (hb == null) continue;
                    string raw = hb._go != null ? hb._go.name : hb._name;
                    string clean = CleanColliderName(raw);
                    if (!string.IsNullOrEmpty(clean)) return clean;
                }
            }
            catch { /* 忽略 */ }
            return null;
        }

        private static string CleanColliderName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string n = raw.Trim().ToLowerInvariant();
            if (n.Contains("selection_box") || n.Contains("raycast") || n.Contains("selection") || n.Contains("antivegetation")
                || n.Contains("hitbox") || n.Contains("collision") || n == "coll")
                return null;
            if (n.StartsWith("collider_")) n = n.Substring("collider_".Length);
            else if (n.StartsWith("coll_")) n = n.Substring("coll_".Length);
            else if (n.StartsWith("col_")) n = n.Substring("col_".Length);
            n = n.Replace('_', ' ');
            while (n.Contains("  ")) n = n.Replace("  ", " ");
            n = n.Trim();
            return n.Length > 0 ? n : null;
        }

        private static string NearestColliderLabel(LandUnitParameters.TargetPoint tp, LandUnit land)
        {
            try
            {
                if (land == null || land._obp == null || land._obp._systems == null) return null;
                Vector3 wp = land.transform.TransformPoint(tp._position);
                float best = float.MaxValue;
                string bestName = null;
                for (int i = 0; i < land._obp._systems.Count; i++)
                {
                    var s = land._obp._systems[i];
                    if (s == null || s._colliders == null) continue;
                    for (int j = 0; j < s._colliders.Count; j++)
                    {
                        var hb = s._colliders[j];
                        if (hb == null || hb._go == null) continue;
                        string clean = CleanColliderName(hb._go.name);
                        if (string.IsNullOrEmpty(clean)) continue;
                        float d2;
                        try
                        {
                            var col = hb._go.GetComponent<Collider>();
                            if (col != null) d2 = (col.ClosestPoint(wp) - wp).sqrMagnitude;
                            else d2 = (hb._go.transform.position - wp).sqrMagnitude;
                        }
                        catch { d2 = (hb._go.transform.position - wp).sqrMagnitude; }
                        if (d2 < best) { best = d2; bestName = clean; }
                    }
                }
                return best <= 25f ? bestName : null;
            }
            catch { return null; }
        }

        private struct RadarCandidate
        {
            public LandUnitParameters.TargetPoint Point;
            public SensorSystemRadar Radar;
            public int Index;
        }

        private static List<RadarCandidate> CollectPoweredRadars(List<LandUnitParameters.TargetPoint> pts, out int totalRadarPoints)
        {
            var list = new List<RadarCandidate>();
            totalRadarPoints = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var tp = pts[i];
                if (tp._associatedSystems == null) continue;
                SensorSystemRadar found = null;
                bool anyRadar = false;
                for (int j = 0; j < tp._associatedSystems.Count; j++)
                {
                    var r = tp._associatedSystems[j] as SensorSystemRadar;
                    if (r == null) continue;
                    anyRadar = true;
                    if (GmtForcedTargets.RadarUsable(r)) { found = r; break; }
                }
                if (!anyRadar) continue;
                totalRadarPoints++;
                if (found == null) continue;
                list.Add(new RadarCandidate { Point = tp, Radar = found, Index = i });
            }
            return list;
        }

        private static bool IsStrikeType(AmmunitionParameters ap)
        {
            var t = ap._type;
            return t == Ammunition.Type.Missile || t == Ammunition.Type.Bomb || t == Ammunition.Type.Cluster
                || t == Ammunition.Type.AerialRocket || t == Ammunition.Type.MLRS
                || ap._subType == Ammunition.Type.MLRS;
        }

        private static bool CanLandAttackIgnoreSignal(AmmunitionParameters ap, LandUnit target)
        {
            try
            {
                if (ap._canNotAttackTypes != null && ap._canNotAttackTypes.Contains(ObjectBase.ObjectType.LandUnit)) return false;
                if (target.LandUnitParams != null
                    && target.LandUnitParams._landUnitSubType == LandUnitParameters.LandUnitSubType.OilRig
                    && (ap._targetType == Ammunition.Target.ASuW || ap._secondaryTargetType == Ammunition.Target.ASuW))
                    return true;
                if (ap._landAttack == null || ap._landAttack.Count == 0) return false;
                if (ap._landAttack.Contains(Ammunition.LandAttack.ShoreTargetsOnly) && !target.isNearShore) return false;
                if (target._isMobile)
                {
                    if (!ap._landAttack.Contains(Ammunition.LandAttack.Mobile)) return false;
                }
                else
                {
                    if (!ap._landAttack.Contains(Ammunition.LandAttack.Installation)) return false;
                }
                return ap._targetType == Ammunition.Target.ASuW || ap._secondaryTargetType == Ammunition.Target.ASuW;
            }
            catch { return false; }
        }
    }

    // ───────────────────────── Harmony Patches ─────────────────────────

    [HarmonyPatch]
    internal static class Patch_AttackingStateMouseAction
    {
        private static MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("SeapowerUI.ViewModels.AttackingState");
            if (t == null) return null;
            MethodInfo found = null;
            try
            {
                var list = AccessTools.GetDeclaredMethods(t);
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Name == "MouseAction") { found = list[i]; break; }
                }
            }
            catch { /* 忽略 */ }
            return found;
        }

        private static bool Prefix(object __instance, object v, RoutedEventArgs args, GeoPosition mousePosition,
                                   ref bool handled, ref HitTestResultBehavior __result)
        {
            try
            {
                return GmtMenu.TryHandleRightClick(__instance, v, args, mousePosition, ref handled, ref __result);
            }
            catch (Exception e)
            {
                GmtLog.Warn("攻击状态右键补丁异常: " + e.Message);
                return true;
            }
        }
    }

    /// <summary>3D 场景（InputHandler.handleMouseInputs）的右键攻击路径：Ctrl+右键同样弹模块菜单。</summary>
    [HarmonyPatch]
    internal static class Patch_InputHandlerMouseInputs
    {
        private static readonly FieldInfo CameraField =
            typeof(InputHandler).GetField("_camera", BindingFlags.Instance | BindingFlags.NonPublic);

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(InputHandler), "handleMouseInputs");
        }

        private static bool Prefix(InputHandler __instance)
        {
            try
            {
                var cam = CameraField != null ? CameraField.GetValue(__instance) as Camera : null;
                if (GmtMenu.TryHandle3DRightClick(__instance, cam)) return false;
                return true;
            }
            catch (Exception e)
            {
                GmtLog.Warn("InputHandler 右键补丁异常: " + e.Message);
                return true;
            }
        }
    }

    /// <summary>原版 MapUnitViewModel.GetContextMenuItems：选中地面单位时，Ctrl+右键菜单加入攻击项。</summary>
    [HarmonyPatch(typeof(MapUnitViewModel), nameof(MapUnitViewModel.GetContextMenuItems))]
    internal static class Patch_GetContextMenuItems
    {
        private static void Postfix(MapUnitViewModel __instance, TrulyObservableCollection<ContextMenuItem> __result)
        {
            try
            {
                GmtMenu.InjectGroundUnitContextMenu(__instance, __result);
            }
            catch (Exception e)
            {
                GmtLog.Warn("右键菜单注入异常: " + e.Message);
            }
        }
    }

    /// <summary>原版 UnitSelectedState.AutoAttack 的 Prefix：普通右键发起攻击时清掉残留模块指定（菜单回调期间跳过）。</summary>
    [HarmonyPatch]
    internal static class Patch_UnitSelectedStateAutoAttack
    {
        private static MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("SeapowerUI.ViewModels.UnitSelectedState");
            if (t == null) return null;
            return AccessTools.Method(t, "AutoAttack", new[] { typeof(MapUnitViewModel), typeof(ObjectBase) });
        }

        private static void Prefix(MapUnitViewModel mvm)
        {
            try
            {
                if (!PlanAcGate.IsEnabled(PlanAcGate.GroundModuleTarget)) return;
                if (GmtForcedTargets.MenuInvoking) return;
                var v = mvm != null ? mvm.Unit : null;
                if (v != null && v.BaseObject != null) GmtForcedTargets.Clear(v.BaseObject);
            }
            catch { /* 忽略 */ }
        }
    }
}
