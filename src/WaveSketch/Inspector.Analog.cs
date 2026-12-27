using System.Windows.Controls;
using static WaveSketch.Lang;

namespace WaveSketch;

public sealed partial class Inspector
{
    static readonly string[] EffectNames =
        ["普通", "不确定过渡", "振铃", "RC 曲线", "斜坡", "S 曲线", "S 曲线 + 振铃", "阶梯"];
    static readonly string[] Arrows = ["继承整行", "显示", "隐藏"];

    void AnalogClock(Diagram d, Row row)
    {
        Choice("波形", ["方波", "正弦波", "三角波", "锯齿波"], (int)row.Wave,
            n => row.Wave = (ClockWave)n, true);
        if (row.Wave == ClockWave.Square)
        {
            Number(T("周期 ({0})", d.Unit), () => row.Period, n => row.Period = n, .001m, 1_000_000, "time");
            return;
        }

        decimal? draft = null;
        decimal Frequency() => draft ?? row.Frequency;
        Number("频率", Frequency, f => row.Frequency = f, .000001m, 1000, "time");
        var dial = new Slider { Minimum = -6, Maximum = 3, SmallChange = .05, LargeChange = .25,
            Value = Math.Log10((double)row.Frequency), IsMoveToPointEnabled = true,
            ToolTip = T("频率（周期数 / {0}）", d.Unit) };
        System.Windows.Automation.AutomationProperties.SetName(dial, T("频率（周期数 / {0}）", d.Unit));
        // Preview both numbers while dragging. A click on the track does not capture
        // the thumb, so it commits immediately rather than waiting for capture loss.
        bool syncing = false;
        void CommitFrequency()
        {
            if (draft is not decimal value) return;
            draft = null;
            apply(() => row.Frequency = value);
            Preview();
        }
        dial.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            draft = Math.Round((decimal)Math.Pow(10, dial.Value), 6);
            if (dial.IsMouseCaptureWithin) Preview();
            else CommitFrequency();
        };
        dial.LostMouseCapture += (_, _) => CommitFrequency();
        group.Children.Add(dial);
        previews.Add(() =>
        {
            if (draft.HasValue) return;
            syncing = true;
            dial.Value = Math.Log10((double)row.Frequency);
            syncing = false;
        });
        Readout("周期", () => $"{1 / Frequency():0.######} {d.Unit}");
        Hint(T("频率表示每 {0} 的周期数。", d.Unit));
        Number("削顶 (%)", () => (decimal)row.Clip, n => row.Clip = (float)n, 0, 99);
    }

    void AnalogRow(Diagram d, Row row)
    {
        if (row.Kind == RowKind.Separator) return;
        if (row.Kind != RowKind.Clock || row.Wave == ClockWave.Square)
        {
            Section("边沿特效", row.Effect.Kind != EdgeEffect.Plain);
            StyleSettings(d, row.Effect);
        }
        Section("差分与噪声", row.Differential || row.Noise > 0);
        Check("叠加差分波形", () => row.Differential, enabled => row.Differential = enabled);
        Check("差分线使用虚线", () => row.DifferentialDashed, b => row.DifferentialDashed = b);
        Number("噪声 (px)", () => (decimal)row.Noise, n => row.Noise = (float)n, 0, 40);
        Number("粗糙度", () => row.Roughness, n => row.Roughness = (int)n, 1, 10, whole: true);
        Section("电源与电压标记", row.TopRail != "" || row.BottomRail != "" || row.Markers.Count > 0);
        Input("高电源标记", () => row.TopRail, value => row.TopRail = value);
        Input("低电源标记", () => row.BottomRail, value => row.BottomRail = value);
        Number("字号 (0 自动)", () => (decimal)row.RailSize, n => row.RailSize = (float)n, 0, 48);
        Hint("标记高度按电平摆幅计算，0% 为低，100% 为高。");
        foreach (var marker in row.Markers)
        {
            Input("电压标签", () => marker.Label, value => marker.Label = value);
            Number("高度 (%)", () => (decimal)marker.Level, n => marker.Level = (float)n, 0, 100);
            Choice("参考线", ["虚线", "点线", "实线"], (int)marker.Style, n => marker.Style = (VoltageStyle)n);
            Buttons(("删除此标记", () =>
            {
                apply(() => row.Markers.Remove(marker));
                send("refresh");
            }));
        }
        Buttons(("＋ 添加电压标记", () =>
        {
            apply(() => row.Markers.Add(new VoltageMarker()));
            send("refresh");
        }));
        if (row.Kind == RowKind.Signal)
        {
            Section("弱电平", row.WeakHigh != 75 || row.WeakLow != 25);
            Number("弱高 (%)", () => (decimal)row.WeakHigh, n => row.WeakHigh = (float)n, 0, 100);
            Number("弱低 (%)", () => (decimal)row.WeakLow, n => row.WeakLow = (float)n, 0, 100);
        }
    }

    void AnalogSegment(Diagram d, Row row, Segment segment, bool edge)
    {
        if (!edge)
        {
            Number("噪声 (px)", () => (decimal)(segment.Noise ?? row.Noise), n => segment.Noise = (float)n, 0, 40);
            return;
        }
        if (!segment.Glitch) StyleSettings(d, row.Effect, () => segment.Effect, s => segment.Effect = s);
    }

    void ClockEdge(Diagram d, Row row, Pick pick)
    {
        ClockOverride? Current() => row.ClockAt(pick.Cycle,pick.Falling);
        ClockOverride Local() => row.OverrideAt(pick.Cycle,pick.Falling);
        decimal Time() => row.ClockTime(pick.Cycle, pick.Falling);
        var edge = Current();
        Title(pick.Falling ? "时钟下降沿" : "时钟上升沿");
        Hint(row.Name + T("  ·  拖动或修改时刻会移动整条时钟。"));
        Number(T("时刻 ({0})", d.Unit), Time, n => row.Phase += (n-Time()) * 360 / row.Period, 0, d.Duration, "time");
        Readout("相位", () => $"{(row.Phase % 360 + 360) % 360:0.##}°");
        Choice("过渡方式", ["继承整行", .. Shapes], edge?.Shape is Transition shape ? (int)shape + 1 : 0,
            n => Local().Shape = n == 0 ? null : (Transition)(n - 1));
        Choice("方向箭头", Arrows, edge?.Arrow is bool arrow ? arrow ? 1 : 2 : 0,
            n => Local().Arrow = n == 0 ? null : n == 1);
        Swatches("线条颜色", () => Current()?.Color ?? "", s => Local().Color = s);
        StyleSettings(d,row.Effect,()=>Current()?.Effect,s=>Local().Effect=s);
        Buttons(("恢复行样式", () =>
        {
            apply(() => row.ClockOverrides.RemoveAll(e => e.Cycle == pick.Cycle && e.Falling == pick.Falling));
            send("refresh");
        }));
    }

    void StyleSettings(Diagram d, EdgeStyle defaults, Func<EdgeStyle?>? get = null, Action<EdgeStyle?>? set = null)
    {
        var edge = get?.Invoke();
        if (set != null)
        {
            Choice("边沿特效", ["继承整行", .. EffectNames], edge == null ? 0 : (int)edge.Kind + 1, n =>
            {
                if (n == 0) set(null);
                else
                {
                    var next = (edge ?? defaults).Copy();
                    next.Kind = (EdgeEffect)(n-1);
                    set(next);
                }
            }, true);
            if (edge == null)
            {
                if (defaults.Kind != EdgeEffect.Plain)
                    Readout("继承特效", () => T(EffectNames[(int)defaults.Kind]));
                return;
            }
        }
        else Choice("类型", EffectNames, (int)defaults.Kind, n => defaults.Kind = (EdgeEffect)n, true);

        var s = edge ?? defaults;
        if (s.Kind == EdgeEffect.Plain) return;
        Number(T("宽度 ({0})", d.Unit), () => s.Width, n => s.Width = n, .000001m, 1_000_000);
        Hint("选中跳变沿后，拖动上方三角调宽。过渡范围受相邻边沿限制。");
        if (s.Kind == EdgeEffect.Uncertain)
            Choice("阴影样式", ["无", "纯色", "斜线"], (int)s.Shade, n => s.Shade = (ShadeStyle)n);
        if (s.Kind is EdgeEffect.Rc or EdgeEffect.SCurve or EdgeEffect.SCurveRing)
            Number("陡峭度", () => (decimal)s.Sharpness, n => s.Sharpness = (float)n, .1m, 20);
        if (s.Kind is EdgeEffect.Ringing or EdgeEffect.SCurveRing)
        {
            Number("幅度 (%)", () => (decimal)s.Amplitude, n => s.Amplitude = (float)n, 0, 100);
            Number("振荡次数", () => (decimal)s.Cycles, n => s.Cycles = (float)n, .5m, 32);
            Number("衰减", () => (decimal)s.Decay, n => s.Decay = (float)n, 0, 30);
            Check("持续到下一个边沿", () => s.Sustain, b => s.Sustain = b);
        }
        if (s.Kind == EdgeEffect.Staircase)
            Number("阶梯数", () => s.Steps, n => s.Steps = (int)n, 2, 16, whole:true);
    }
}
