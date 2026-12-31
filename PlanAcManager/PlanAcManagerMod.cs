using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using AnchorChain;
using HarmonyLib;
using PlanAcShared;
using SeaPower;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace PlanAcManagerMod
{
    /// <summary>
    /// PLAN AC 功能管理器（AnchorChain 插件，DLL 放 plan_ac）。
    ///
    /// 主菜单右上角按钮放在 AC Pack Settings（euro ac）齿轮左边（不遮挡）。
    /// 面板列出 plan_ac 各插件/功能的开关；勾选立即写入
    ///   Application.persistentDataPath/Mods/PlanAC/features.ini（[Features] id=true/false，缺省全开），
    /// 各 plan_ac 插件通过 PlanAcGate.IsEnabled(id) 实时读取，无需重启。
    /// </summary>
    [ACPlugin("io.github.yourname.plan-ac-manager", "PLAN AC Feature Manager", "1.0.0", null, null)]
    public sealed class PlanAcManagerMod : IAnchorChainMod
    {
        private static bool _initialized;

        public void TriggerEntryPoint()
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                var harmony = new Harmony("io.github.yourname.plan-ac-manager");
                PlanAcInputPatches.Apply(harmony);
                var go = new GameObject("PlanAcManager.Overlay");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<PlanAcOverlay>();
                Debug.Log("[PlanAcManager] loaded");
            }
            catch (Exception e)
            {
                Debug.LogError("[PlanAcManager] init failed: " + e);
            }
        }
    }

    // ───────────────────────── 功能目录 ─────────────────────────

    internal sealed class FeatureDef
    {
        public readonly string Id;
        public readonly string NameKey, CnName, EnName;
        public readonly string CnDesc, EnDesc;
        public FeatureDef(string id, string key, string cn, string en, string cnDesc, string enDesc)
        {
            Id = id; NameKey = key; CnName = cn; EnName = en; CnDesc = cnDesc; EnDesc = enDesc;
        }
    }

    internal sealed class GroupDef
    {
        public readonly string TitleKey, CnTitle, EnTitle;
        public readonly FeatureDef[] Items;
        public GroupDef(string key, string cn, string en, params FeatureDef[] items)
        {
            TitleKey = key; CnTitle = cn; EnTitle = en; Items = items;
        }
    }

    internal static class Catalog
    {
        internal static readonly GroupDef[] Groups =
        {
            new GroupDef("Group.KinematicRange", "动力学射程放行", "Kinematic Range Uncap",
                new FeatureDef(PlanAcGate.KinematicRange, "KinRange.Name", "动力学射程放行", "Kinematic range uncap",
                    "按弹药 ini 的 [KinematicRangeOverride] 替换运动学最大射程（放行 / 限距）",
                    "Replace kinematic max range per ammo ini [KinematicRangeOverride]"),
                new FeatureDef(PlanAcGate.KinematicRangeNoTargetDrag, "KinRangeDrag.Name", "无目标诱导阻力修正", "No-target drag fix",
                    "无目标时诱导阻力按海平面密度算，避免高空阻力放大数百倍",
                    "Use sea-level density for no-target induced drag at high altitude")),
            new GroupDef("Group.Wobble", "导弹摆动阶段控制", "Wobble Stage Control",
                new FeatureDef(PlanAcGate.WobbleStageControl, "Wobble.Name", "摆动阶段控制", "Wobble stage control",
                    "按 WobbleStageControl.cfg 的阶段白/黑名单停掉物理/视觉摆动",
                    "Disable wobble per stage using WobbleStageControl.cfg")),
            new GroupDef("Group.BombPhysics", "炸弹物理", "Bomb Physics",
                new FeatureDef(PlanAcGate.BombPhysics, "Bomb.Name", "炸弹物理", "Bomb physics",
                    "弹药 ini [ModBombPhysics]：JDAM / ER / LR 滑翔动力、MITL、投放包线",
                    "Ammo ini [ModBombPhysics]: JDAM / ER / LR glide & power, MITL, release envelope")),
            new GroupDef("Group.SecondThrust", "二段推力", "Second Thrust",
                new FeatureDef(PlanAcGate.SecondThrust, "SecondThrust.Name", "二段推力", "Second thrust",
                    "接管导弹续航推力与第二段点火特效",
                    "Take over missile sustainer thrust and second-stage ignition effects")),
            new GroupDef("Group.SubAmmunition", "子弹药", "Sub Ammunition",
                new FeatureDef(PlanAcGate.SubAmmunition, "SubAmmo.Name", "子弹药", "Submunition",
                    "弹药 ini 自定义子弹药/集束抛撒与飞行",
                    "Custom submunitions and cluster ejection per ammo ini")),
            new GroupDef("Group.ModernSensors", "现代传感器", "Modern Sensors",
                new FeatureDef(PlanAcGate.ModernSensorsSeekerLpi, "MsSeekerLpi.Name", "导引头 LPI", "Seeker LPI",
                    "主动雷达导引头不被 ESM 截获",
                    "Active radar seeker emissions hidden from ESM"),
                new FeatureDef(PlanAcGate.ModernSensorsRadarLpi, "MsRadarLpi.Name", "雷达 LPI", "Radar LPI",
                    "雷达不被 ESM 侦测",
                    "Radar emissions hidden from ESM"),
                new FeatureDef(PlanAcGate.ModernSensorsMaws, "MsMaws.Name", "MAWS 导弹逼近告警", "MAWS",
                    "导弹逼近告警 + 紫色逼近扇区 + 威胁列表",
                    "Missile approach warning, purple sectors and threat list"),
                new FeatureDef(PlanAcGate.ModernSensorsDircm, "MsDircm.Name", "DIRCM 定向红外对抗", "DIRCM",
                    "定向红外干扰来袭红外制导导弹",
                    "Directed IR countermeasures against IR-guided missiles"),
                new FeatureDef(PlanAcGate.ModernSensorsChaff, "MsChaff.Name", "诱饵云扩展", "Chaff cloud extras",
                    "让 ChaffCloud 支持 [OnBoardSystems] 与 [Models]",
                    "Let ChaffCloud support [OnBoardSystems] and [Models]")),
            new GroupDef("Group.GroundModuleTarget", "地面多模块打击", "Ground Module Targeting",
                new FeatureDef(PlanAcGate.GroundModuleTarget, "Gmt.Name", "地面多模块打击", "Ground multi-module targeting",
                    "U + 右键对固定地面单位选择模块攻击（自动/指定模块）",
                    "U + right-click a fixed ground unit to pick a module to attack")),
        };
    }

    // ───────────────────────── 存储（与 euro ac 的 submods.ini 同款原子写）─────────────────────────

    internal static class PlanAcStore
    {
        internal static Dictionary<string, bool> Load()
        {
            var d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = PlanAcGate.FilePath();
                if (!File.Exists(path)) return d;
                bool inSection = false;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string t = (raw ?? "").Trim().TrimStart('\ufeff');
                    if (t.Length == 0 || t[0] == ';' || t[0] == '#') continue;
                    if (t[0] == '[') { inSection = t.Equals("[Features]", StringComparison.OrdinalIgnoreCase); continue; }
                    if (!inSection) continue;
                    int eq = t.IndexOf('=');
                    if (eq < 1) continue;
                    string k = t.Substring(0, eq).Trim();
                    string v = t.Substring(eq + 1).Trim();
                    bool b;
                    if (k.Length > 0 && bool.TryParse(v, out b)) d[k] = b;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PlanAcManager] 读取 features.ini 失败: " + e.Message);
            }
            return d;
        }

        internal static bool Save(Dictionary<string, bool> values)
        {
            try
            {
                string path = PlanAcGate.FilePath();
                var merged = Load();
                foreach (var kv in values) merged[kv.Key] = kv.Value;
                var keys = new List<string>(merged.Keys);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                var sb = new StringBuilder();
                sb.Append("; PLAN AC feature settings. Changes apply immediately.\r\n");
                sb.Append("; Missing entries default to on (true).\r\n");
                sb.Append("[Features]\r\n");
                foreach (string k in keys) sb.Append(k).Append('=').Append(merged[k] ? "true" : "false").Append("\r\n");
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }
                    if (File.Exists(path)) File.Replace(tmp, path, null);
                    else File.Move(tmp, path);
                }
                finally
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PlanAcManager] 写入 features.ini 失败: " + e.Message);
                return false;
            }
        }
    }

    // ───────────────────────── 双语 UI 文案（language_cn / language_en）─────────────────────────

    internal static class PaText
    {
        private static bool _loaded;
        private static bool _cn = true;
        private static readonly Dictionary<string, string> Exact =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        internal static void Load() { _loaded = false; Ensure(); }

        private static void Ensure()
        {
            if (_loaded) return;
            _loaded = true;
            Exact.Clear();
            try
            {
                string want = "";
                try
                {
                    var lh = Singleton<LanguageResourceHandler>.Instance;
                    want = lh != null ? (lh.Language ?? "") : "";
                }
                catch { /* 忽略 */ }
                string lang = Normalize(want);
                _cn = lang == "cn";
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (string.IsNullOrEmpty(dir)) return;
                string langDir = Path.Combine(dir, "language_" + lang);
                string enDir = Path.Combine(dir, "language_en");
                ReadSingle(Path.Combine(langDir, "planacmanager_ui.ini"));
                if (Exact.Count == 0 && !string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
                    ReadSingle(Path.Combine(enDir, "planacmanager_ui.ini"));
            }
            catch { /* 忽略 */ }
        }

        private static string Normalize(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s.Length == 0) return "en";
            if (s.StartsWith("zh") || s.StartsWith("chinese") || s == "cn") return "cn";
            return s.StartsWith("en") || s.StartsWith("english") ? "en" : s.Substring(0, Math.Min(2, s.Length));
        }

        private static void ReadSingle(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path))
                {
                    string t = (line ?? "").Trim();
                    if (t.Length == 0 || t[0] == ';' || t[0] == '#' || t[0] == '[') continue;
                    int eq = t.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = t.Substring(0, eq).Trim();
                    string v = t.Substring(eq + 1).Trim();
                    if (k.Length > 0) Exact[k] = v;
                }
            }
            catch { /* 忽略 */ }
        }

        internal static string T(string key, string cn, string en)
        {
            Ensure();
            string v;
            if (Exact.TryGetValue(key, out v) && !string.IsNullOrEmpty(v)) return v;
            return _cn ? cn : en;
        }
    }

    // ───────────────────────── 主菜单遮罩（仿 AC Pack Settings 的 IMGUI 覆盖层）─────────────────────────

    internal enum OverlayInput { PointerDown, PointerUp, PointerDrag, Scroll, KeyDown, KeyUp }

    public sealed class PlanAcOverlay : MonoBehaviour
    {
        internal static PlanAcOverlay Instance;

        private bool _visible;
        private bool _open;
        private bool _gearArmed;
        private string _statusText = "";
        private float _statusUntil;
        private Vector2 _scroll;

        private Texture2D _circle;
        private Texture2D _gear;
        private GUIStyle _title, _body, _muted, _status, _button, _checkbox, _section;

        private readonly Dictionary<string, bool> _values = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        internal float Scale { get { return Mathf.Clamp((float)Screen.height / 1080f, 0.65f, 1.65f); } }

        /// <summary>方形按钮（屏幕像素 Rect），放在右上角 AC Pack Settings 齿轮（宽 48、右边距 22）左侧，留 8px 间距。</summary>
        internal Rect ButtonRect
        {
            get { return new Rect((float)Screen.width - 146f * Scale, 22f * Scale, 68f * Scale, 68f * Scale); }
        }

        /// <summary>面板矩形（屏幕像素 Rect）。</summary>
        internal Rect PanelRect
        {
            get
            {
                float s = Scale;
                float w = Mathf.Min(470f, (float)Screen.width / s - 44f);
                float h = Mathf.Min(760f, (float)Screen.height / s - 118f);
                return new Rect((float)Screen.width - (w + 22f) * s, 98f * s, w * s, h * s);
            }
        }

        internal bool IsOpen { get { return _open; } }

        internal static bool MenuVisible()
        {
            try
            {
                if (!Singleton<MenuSystemViewModel>.InstanceExists()) return false;
                var ms = Singleton<MenuSystemViewModel>.Instance;
                var w = ms != null ? ms.CurrentWindow : null;
                return w != null && w.GetType().Name == "MainMenuView";
            }
            catch { return false; }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(Instance, this)) Instance = null;
        }

        private void Update()
        {
            _visible = MenuVisible();
            if (!_visible)
            {
                _gearArmed = false;
                _open = false;
                return;
            }
            if (!Application.isFocused)
            {
                _gearArmed = false;
                return;
            }
            bool down = Input.GetMouseButtonDown(0);
            bool up = Input.GetMouseButtonUp(0);
            if (!_open && !down && !up && !_gearArmed) return;
            Vector3 mp = Input.mousePosition;
            Vector2 p = new Vector2(mp.x, (float)Screen.height - mp.y);
            bool overButton = ButtonRect.Contains(p);
            if (down) _gearArmed = overButton;
            if (up)
            {
                if (_gearArmed && overButton)
                {
                    _open = !_open;
                    _statusText = "";
                    if (_open) RefreshValues();
                }
                _gearArmed = false;
            }
            else if (!Input.GetMouseButton(0) && !_gearArmed)
            {
                _gearArmed = false;
            }
        }

        private void RefreshValues()
        {
            _values.Clear();
            var loaded = PlanAcStore.Load();
            foreach (var g in Catalog.Groups)
                foreach (var f in g.Items)
                {
                    bool v;
                    if (!loaded.TryGetValue(f.Id, out v)) v = true; // 缺省 = 开
                    _values[f.Id] = v;
                }
            PaText.Load();
        }

        /// <summary>Noesis 指针坐标（屏幕像素、左上原点）是否落在覆盖层上。</summary>
        internal bool IsPointerOverUi(int pixelX, int pixelY)
        {
            if (!_visible) return false;
            Vector2 p = new Vector2(pixelX, pixelY);
            if (_open) return true;                     // 打开时整屏指针都给覆盖层
            return ButtonRect.Contains(p);
        }

        /// <summary>事件是否由覆盖层接管（pixelPos 为屏幕像素、左上原点）。</summary>
        internal bool CaptureEvent(OverlayInput input, Vector2 pixelPos)
        {
            if (!_visible) return false;
            if (_open) return true;
            if (input == OverlayInput.KeyDown || input == OverlayInput.KeyUp) return false;
            return ButtonRect.Contains(pixelPos);
        }

        private float _styleScale = -1f;

        private void SetStyles()
        {
            float s = Scale;
            if (_body != null && Mathf.Abs(_styleScale - s) < 0.001f) return;
            int F(float v) { return Mathf.Max(8, Mathf.RoundToInt(v * s)); }
            if (_body == null)
            {
                _body = new GUIStyle(GUI.skin.label)
                {
                    wordWrap = true,
                    padding = new RectOffset(0, 0, 0, 0),
                };
                _body.normal.textColor = new Color(0.87f, 0.91f, 0.94f);
                _title = new GUIStyle(_body) { fontStyle = FontStyle.Bold };
                _title.normal.textColor = Color.white;
                _section = new GUIStyle(_body) { fontStyle = FontStyle.Bold };
                _section.normal.textColor = new Color(0.61f, 0.82f, 1f);
                _muted = new GUIStyle(_body);
                _muted.normal.textColor = new Color(0.62f, 0.69f, 0.75f);
                _status = new GUIStyle(_body);
                _status.normal.textColor = new Color(0.61f, 0.83f, 0.54f);
                _button = new GUIStyle(GUI.skin.button)
                {
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    alignment = TextAnchor.MiddleCenter,
                };
                _button.normal.textColor = new Color(0.87f, 0.91f, 0.94f);
                _button.hover.textColor = Color.white;
                _button.active.textColor = Color.white;
                _checkbox = new GUIStyle(GUI.skin.toggle) { wordWrap = true };
                _checkbox.normal.textColor = Color.white;
                _checkbox.onNormal.textColor = Color.white;
                _checkbox.hover.textColor = Color.white;
                _checkbox.onHover.textColor = Color.white;
                _circle = MakeIcon(true);
                _gear = MakeIcon(false);
            }
            _styleScale = s;
            _body.fontSize = F(16);
            _title.fontSize = F(24);
            _section.fontSize = F(16);
            _muted.fontSize = F(13);
            _status.fontSize = F(14);
            _button.fontSize = F(15);
            _checkbox.fontSize = F(17);
        }

        private static Texture2D MakeIcon(bool disk)
        {
            var tex = new Texture2D(96, 96, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            var px = new Color[96 * 96];
            for (int i = 0; i < 96; i++)
            {
                for (int j = 0; j < 96; j++)
                {
                    float a = 0f;
                    for (int k = 0; k < 2; k++)
                    {
                        for (int l = 0; l < 2; l++)
                        {
                            float x = ((float)j + ((float)l + 0.5f) / 2f - 48f) / 48f;
                            float y = ((float)i + ((float)k + 0.5f) / 2f - 48f) / 48f;
                            float r = Mathf.Sqrt(x * x + y * y);
                            float edge = Mathf.Cos(Mathf.Atan2(y, x) * 8f) > 0.2f ? 0.88f : 0.69f;
                            bool hit = !disk ? (r < edge && r > 0.32f) : r < 0.98f;
                            if (hit) a += 0.25f;
                        }
                    }
                    px[i * 96 + j] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static void Fill(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void OnGUI()
        {
            if (!_visible) return;
            SetStyles();
            Color oldColor = GUI.color;
            int depth = GUI.depth;
            bool oldEnabled = GUI.enabled;
            try
            {
                // 不再设置 GUI.matrix 缩放：所有矩形/字号直接按屏幕像素计算，
                // 使显示坐标与 IMGUI 命中坐标（Event.mousePosition，单位阵下即屏幕像素）完全一致，
                // 高分辨率（Scale>1）时控件不会被"缩放后的显示 vs 未缩放的事件坐标"错位。
                GUI.depth = -10000;
                GUI.color = Color.white;
                GUI.enabled = true;
                float s = Scale;

                Rect btn = ButtonRect;
                bool over = btn.Contains(Event.current.mousePosition);
                // 方形按钮：实底 + 细边框 + 居中文字 "PLA AC Pack"
                Fill(new Rect(btn.x - 1f, btn.y - 1f, btn.width + 2f, btn.height + 2f), new Color(0.36f, 0.47f, 0.54f, 0.98f));
                Fill(btn, (over || _open) ? new Color(0.22f, 0.37f, 0.46f, 0.98f) : new Color(0.08f, 0.12f, 0.15f, 0.94f));
                GUI.Label(new Rect(btn.x + 4f * s, btn.y + 4f * s, btn.width - 8f * s, btn.height - 8f * s), "PLA AC Pack", _button);
                if (over && !_open)
                {
                    GUI.Label(new Rect(btn.x - 175f * s, btn.y + 13f * s, 170f * s, 25f * s),
                        PaText.T("Tooltip", "PLAN AC 设置", "PLAN AC Settings"), _body);
                }
                if (_open) DrawPanel();
            }
            finally
            {
                GUI.color = oldColor;
                GUI.depth = depth;
                GUI.enabled = oldEnabled;
            }
        }

        private void DrawPanel()
        {
            float s = Scale;
            Rect r = PanelRect;
            Fill(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.36f, 0.47f, 0.54f));
            Fill(r, new Color(0.075f, 0.105f, 0.13f, 0.99f));

            GUI.Label(new Rect(r.x + 20f * s, r.y + 14f * s, r.width - 120f * s, 32f * s),
                PaText.T("Title", "PLAN AC 功能管理", "PLAN AC Feature Manager"), _title);
            if (GUI.Button(new Rect(r.x + r.width - 74f * s, r.y + 14f * s, 56f * s, 28f * s),
                PaText.T("Close", "关闭", "Close"), _button))
            {
                _open = false;
                return;
            }

            float y = r.y + 52f * s;
            GUI.Label(new Rect(r.x + 20f * s, y, r.width - 40f * s, 40f * s),
                PaText.T("Hint", "勾选立即生效并自动保存（缺省全开）。",
                    "Toggles apply immediately and are saved automatically (default: all on)."), _muted);
            y += 34f * s;

            // 计算内容高度（以 1080p 设计单位计，再乘缩放）
            float contentH = 0f;
            foreach (var g in Catalog.Groups)
            {
                contentH += 32f;
                foreach (var f in g.Items) contentH += 46f;
            }
            contentH = (contentH + 8f) * s;

            float viewH = r.height - (y - r.y) - 44f * s;
            Rect view = new Rect(r.x + 14f * s, y, r.width - 28f * s, viewH);
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0f, 0f, view.width - 18f * s, Mathf.Max(contentH, viewH)));

            float cy = 0f;
            bool changed = false;
            foreach (var g in Catalog.Groups)
            {
                GUI.Label(new Rect(6f * s, cy, view.width - 30f * s, 26f * s),
                    PaText.T(g.TitleKey, g.CnTitle, g.EnTitle), _section);
                cy += 30f * s;
                foreach (var f in g.Items)
                {
                    bool cur;
                    if (!_values.TryGetValue(f.Id, out cur)) cur = true;
                    bool nv = GUI.Toggle(new Rect(14f * s, cy, view.width - 42f * s, 24f * s), cur,
                        PaText.T(f.NameKey, f.CnName, f.EnName), _checkbox);
                    if (nv != cur)
                    {
                        _values[f.Id] = nv;
                        changed = true;
                    }
                    GUI.Label(new Rect(34f * s, cy + 23f * s, view.width - 62f * s, 20f * s),
                        PaText.T(f.NameKey + ".Desc", f.CnDesc, f.EnDesc), _muted);
                    cy += 46f * s;
                }
            }
            GUI.EndScrollView();

            if (changed)
            {
                bool ok = PlanAcStore.Save(_values);
                _statusText = ok
                    ? PaText.T("Saved", "已保存，立即生效。", "Saved; applies immediately.")
                    : PaText.T("SaveFail", "保存失败，请查看日志。", "Save failed; see the log.");
                _statusUntil = Time.unscaledTime + 3f;
            }
            if (!string.IsNullOrEmpty(_statusText) && Time.unscaledTime < _statusUntil)
                GUI.Label(new Rect(r.x + 20f * s, r.y + r.height - 34f * s, r.width - 40f * s, 22f * s), _statusText, _status);
            else
                GUI.Label(new Rect(r.x + 20f * s, r.y + r.height - 34f * s, r.width - 40f * s, 22f * s),
                    PaText.T("Live", "各插件实时读取，无需重启。", "Read live by each plugin; no restart needed."), _muted);

            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                _open = false;
                Event.current.Use();
            }
        }
    }

    // ───────────────────────── Noesis 输入放行（仿 AC Pack Settings 的输入补丁）─────────────────────────

    internal static class PlanAcInputPatches
    {
        internal static void Apply(Harmony harmony)
        {
            Type view = FindType("Noesis.View");
            Type noesisView = FindType("NoesisView");
            if (view == null || noesisView == null)
            {
                Debug.LogWarning("[PlanAcManager] 未找到 Noesis.View / NoesisView，主菜单按钮可能无法点击");
                return;
            }
            string[] pointerNames = { "MouseButtonDown", "MouseDoubleClick", "MouseWheel", "MouseHWheel", "TouchDown" };
            foreach (string n in pointerNames)
            {
                MethodInfo m = FindMethod(view, n);
                if (m != null)
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(PlanAcInputPatches), nameof(AllowPointer)));
            }
            foreach (string n in new[] { "KeyDown", "Char" })
            {
                MethodInfo m = FindMethod(view, n);
                if (m != null)
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(PlanAcInputPatches), nameof(AllowKeyboard)));
            }
            MethodInfo pe = FindProcessEvent(noesisView);
            if (pe != null)
                harmony.Patch(pe, prefix: new HarmonyMethod(typeof(PlanAcInputPatches), nameof(PreserveOverlayEvent)));
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type t = a.GetType(fullName, false);
                    if (t != null) return t;
                }
                catch { /* 忽略 */ }
            }
            return null;
        }

        private static MethodInfo FindMethod(Type t, string name)
        {
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            {
                if (m.Name == name && m.ReturnType == typeof(bool)) return m;
            }
            return null;
        }

        private static MethodInfo FindProcessEvent(Type t)
        {
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (m.Name != "ProcessEvent") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 3 && ps[0].ParameterType.Name == "Event" && m.ReturnType == typeof(void)) return m;
            }
            return null;
        }

        /// <summary>指针前缀：返回 false = 跳过 Noesis 原方法（让覆盖层拿到点击）。</summary>
        public static bool AllowPointer(int __0, int __1)
        {
            var o = PlanAcOverlay.Instance;
            if (o == null || !PlanAcOverlay.MenuVisible()) return true;
            return !o.IsPointerOverUi(__0, __1);
        }

        /// <summary>键盘前缀：面板打开时不让 Noesis 吞键盘。</summary>
        public static bool AllowKeyboard()
        {
            var o = PlanAcOverlay.Instance;
            if (o == null || !o.IsOpen) return true;
            return !PlanAcOverlay.MenuVisible();
        }

        /// <summary>NoesisView.ProcessEvent 前缀：覆盖层打开或指针在按钮上时不交给 Noesis。</summary>
        public static bool PreserveOverlayEvent(object __0)
        {
            var o = PlanAcOverlay.Instance;
            if (o == null || __0 == null) return true;
            try
            {
                Type t = __0.GetType();
                object typeObj = GetMember(__0, t, "type");
                if (typeObj == null) return true;
                int et = Convert.ToInt32(typeObj);
                OverlayInput input;
                switch (et)
                {
                    case 0: input = OverlayInput.PointerDown; break;
                    case 1: input = OverlayInput.PointerUp; break;
                    case 3: input = OverlayInput.PointerDrag; break;
                    case 6: input = OverlayInput.Scroll; break;
                    case 4: input = OverlayInput.KeyDown; break;
                    case 5: input = OverlayInput.KeyUp; break;
                    default: return true;
                }
                object mpObj = GetMember(__0, t, "mousePosition");
                if (mpObj == null) return true;
                // NoesisView.OnGUI 的 Event.mousePosition 即屏幕像素（左上原点，GUI.matrix 为默认单位阵），
                // 直接交给覆盖层做像素命中；不能再过 GUIToScreenPoint（会把 y 翻成屏幕坐标，和按钮矩形对不上）。
                Vector2 pixel;
                if (mpObj is Vector2)
                {
                    pixel = (Vector2)mpObj;
                }
                else
                {
                    Type pt = mpObj.GetType();
                    float px = ToFloat(GetMember(mpObj, pt, "x"));
                    float py = ToFloat(GetMember(mpObj, pt, "y"));
                    pixel = new Vector2(px, py);
                }
                return !o.CaptureEvent(input, pixel);
            }
            catch { return true; }
        }

        private static object GetMember(object obj, Type t, string name)
        {
            try
            {
                PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null) return p.GetValue(obj, null);
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(obj);
                PropertyInfo px = t.GetProperty(name == "x" ? "X" : name == "y" ? "Y" : name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (px != null) return px.GetValue(obj, null);
                FieldInfo fx = t.GetField(name == "x" ? "X" : name == "y" ? "Y" : name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (fx != null) return fx.GetValue(obj);
            }
            catch { /* 忽略 */ }
            return null;
        }

        private static float ToFloat(object v)
        {
            try { return v == null ? 0f : Convert.ToSingle(v); }
            catch { return 0f; }
        }
    }
}
