using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Noesis;
using SeaPower;
using NPoint = Noesis.Point;
using NColor = Noesis.Color;

namespace ModernSensorsMod
{
    /// <summary>
    /// 紫色 MAWS 逼近扇区。
    ///
    /// 挂接方式：GizmoLayer.AddGizmo 拿到的 Canvas 就是原版 RWR 模板里
    /// 绑定单位经纬度的那块画布（UnitOverlay.xaml 的 RadarIlluminationWarning 模板）。
    /// 本元素作为它的子元素，坐标原点与红扇区完全一致，因此：
    ///   · 自动跟随单位移动/地图投影，不需要每帧重设经纬度；
    ///   · 随 UNASSIGNED_INFO 图层显隐；
    ///   · 每个扇区直接复用原版红扇区的 Path 写法——
    ///     三角形 Data="M 0 -15 L 5 -55 L -5 -55 Z" + RotateTransform(Bearing)，
    ///     只把 Fill 换成紫色，保证渲染路径和原版完全一致。
    ///
    /// 只给玩家单位画（AI 单位的 MAWS 仍然参与检测/规避，只是没有 UI）。
    /// </summary>
    internal sealed class MawsView : Canvas
    {
        private static readonly Geometry Wedge = CreateWedge();

        private static readonly Brush FillBrush =
            new SolidColorBrush(NColor.FromArgb(0xE6, 0xB0, 0x40, 0xFF));

        /// <summary>闪烁半周期：0.5 秒亮、0.5 秒灭（1 Hz），与 RWR 的观感一致。</summary>
        private const double BlinkHalfPeriodSec = 0.5;

        private static readonly ConditionalWeakTable<Canvas, MawsView> Attached =
            new ConditionalWeakTable<Canvas, MawsView>();

        private static readonly List<WeakReference<MawsView>> All =
            new List<WeakReference<MawsView>>();

        private readonly ObjectBase _unit;

        private MawsView(ObjectBase unit)
        {
            _unit = unit;
            IsHitTestVisible = false;
            Visibility = Visibility.Collapsed;
        }

        internal static void Attach(Canvas canvas, ObjectBase unit)
        {
            if (canvas == null || unit == null) return;
            if (!unit.IsPlayerObject) return; // AI 单位的 MAWS 只参与检测/规避，不画扇区
            if (Attached.TryGetValue(canvas, out _)) return;

            var view = new MawsView(unit);
            Attached.Add(canvas, view);
            canvas.Children.Add(view);

            lock (All)
            {
                All.Add(new WeakReference<MawsView>(view));
            }

            try
            {
                Diag.Log("MAWS 扇区已挂接：" + unit.getUIDAndName());
            }
            catch { /* 仅诊断日志 */ }
        }

        /// <summary>由 MawsDriver 每 0.25 s 调一次，按快照同步 Path 子元素。</summary>
        internal static void SyncAll()
        {
            lock (All)
            {
                for (int i = All.Count - 1; i >= 0; i--)
                {
                    MawsView view;
                    if (!All[i].TryGetTarget(out view))
                    {
                        All.RemoveAt(i);
                        continue;
                    }

                    try
                    {
                        view.Sync();
                    }
                    catch (Exception e)
                    {
                        Diag.Log("MawsView.Sync 异常：" + e.Message);
                        All.RemoveAt(i);
                    }
                }
            }
        }

        private void Sync()
        {
            if (_unit == null || _unit.IsDestroyed || !_unit.IsPlayerObject)
            {
                Clear();
                return;
            }

            var state = MawsRegistry.TryGet(_unit);
            float[] bearings = state != null ? state.Snapshot : null;
            if (bearings == null) bearings = Array.Empty<float>();

            while (Children.Count > bearings.Length)
                Children.RemoveAt(Children.Count - 1);

            while (Children.Count < bearings.Length)
                Children.Add(CreateWedgePath());

            for (int i = 0; i < bearings.Length; i++)
            {
                var path = Children[i] as Path;
                if (path == null) continue;

                var rotate = path.RenderTransform as RotateTransform;
                if (rotate == null)
                {
                    rotate = new RotateTransform();
                    path.RenderTransform = rotate;
                }
                rotate.Angle = bearings[i];
            }

            bool blinkOn = ((int)(GameTime.missionElapsedTime / BlinkHalfPeriodSec) & 1) == 0;
            Visibility = (bearings.Length > 0 && blinkOn) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Clear()
        {
            Children.Clear();
            Visibility = Visibility.Collapsed;
        }

        private static Path CreateWedgePath()
        {
            var path = new Path
            {
                Data = Wedge,
                Fill = FillBrush,
                IsHitTestVisible = false
            };
            path.RenderTransform = new RotateTransform();
            return path;
        }

        private static Geometry CreateWedge()
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext g = geometry.Open())
            {
                g.BeginFigure(new NPoint(0f, -15f), true, true);
                g.LineTo(new NPoint(5f, -55f), false, false);
                g.LineTo(new NPoint(-5f, -55f), false, false);
            }
            return geometry;
        }
    }
}
