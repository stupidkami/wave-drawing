using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static WaveSketch.Lang;

namespace WaveSketch;

public sealed partial class Inspector
{
    static readonly string[] Levels = ["0 · 低电平", "1 · 高电平", "Z · 高阻", "弱低", "弱高", "HL · 双轨"];
    static readonly string[] Shapes = ["垂直", "斜沿", "不确定过渡"];

    void DiagramSettings(Diagram d)
    {
        decimal minEnd = d.Rows.SelectMany(r => r.Edges).Select(e => e.Time).DefaultIfEmpty().Max() + .000001m;
        Number("总时长", () => d.Duration, n =>
        {
            d.Duration = n;
            d.Crop = Math.Min(n, d.Crop);
        }, minEnd, 1_000_000, "time");
        Input("时间单位", () => d.Unit, s => d.Unit = s.Trim(), valid: s => s.Trim().Length > 0, error: "请输入单位");
        Section("绘制");
        Number("吸附步长", () => d.Snap, n => d.Snap = n, 0, 1_000_000);
        Hint("步长设为 0 可自由绘制。");
        Check("标注吸附跳变沿", () => d.Magnet, b => d.Magnet = b);
        Check("双击同一电平添加毛刺", () => d.Glitches, b => d.Glitches = b);
        Check("显示时间网格", () => d.Grid, b => d.Grid = b);
        Section("信号与间距");
        Number("信号高度", () => (decimal)d.Height, n => d.Height = (float)n, 18, 180);
        Number("行间留白", () => (decimal)d.Gap, n => d.Gap = (float)n, 0, 300);
        Number("名称列宽", () => (decimal)d.NameWidth, n => d.NameWidth = (float)n, 46, 400);
        Number("波形线宽", () => (decimal)d.Stroke, n => d.Stroke = (float)n, .5m, 12);
        Number("标注线宽", () => (decimal)d.AnnotationStroke, n => d.AnnotationStroke = (float)n, .5m, 12);
        Check("显示行间分隔线", () => d.RowLines, value => d.RowLines = value);
        Section("名称与标题栏", false);
        Number("名称字号", () => (decimal)d.NameSize, n => d.NameSize = (float)n, 6, 96);
        Check("名称加粗", () => d.NameBold, value => d.NameBold = value);
        Check("显示时间轴和表头", () => d.ShowAxis, value => d.ShowAxis = value);
        Check("预留顶部标题行", () => d.Header, value => d.Header = value);
        Hint("添加固定文字可在顶部标题行排版。");
        Check("名称栏与画布同色", () => d.NameMatchesPaper, value => d.NameMatchesPaper = value);
        Check("时间轴与画布同色", () => d.AxisMatchesPaper, value => d.AxisMatchesPaper = value);
        AxisSettings(d, false);
        ChartColorsPanel(d);
        Section("边框与导出", false);
        Input("裁切时刻", () => $"{d.Crop:0.######}", s => d.Crop = decimal.Parse(s), "crop",
            valid: s => decimal.TryParse(s, out var n) && n >= 0 && n <= d.Duration, error: "请输入 0 到总时长之间的数值");
        Hint("裁切设为 0 时输出完整时间范围。");
        Number("边距", () => d.Margin, n => d.Margin = (int)n, 0, 500, whole: true);
        Check("绘制外边框", () => d.Border, b => d.Border = b);
        group = this;
        Buttons(("恢复默认外观与编号", () =>
        {
            apply(d.ResetAppearance);
            send("refresh");
        }));
    }

    void AxisSettings(Diagram d, bool axis)
    {
        Section("刻度编号", axis);
        Number("起始值", () => d.Start, n => d.Start = n, -1_000_000_000, 1_000_000_000);
        Number("递增值", () => d.Increment, n => d.Increment = n, -1_000_000, 1_000_000);
        Input("前缀", () => d.Prefix, s => d.Prefix = s);
        Input("后缀", () => d.Suffix, s => d.Suffix = s);
        Number("刻度字号", () => (decimal)d.TickSize, n => d.TickSize = (float)n, 6, 20);
        Check("刻度加粗", () => d.TickBold, b => d.TickBold = b);
        Hint("编号只影响显示。点选单个刻度可改名或隐藏。");
        if (axis) Check("显示时间网格", () => d.Grid, b => d.Grid = b);
        Buttons(("恢复自动编号", () =>
        {
            apply(d.ResetNumbering);
            send("refresh");
        }));
        RulerExtras(d);
    }

    void TickSettings(Diagram d, int tick)
    {
        Title(T("刻度  ·  {0} {1}", tick, d.Unit));
        Input("刻度文本", () => d.Labels.GetValueOrDefault(tick, d.AxisLabel(tick)), text =>
        {
            if (text == d.AxisLabel(tick)) d.Labels.Remove(tick);
            else d.Labels[tick] = text;
        }, "text");
        Readout("自动编号", () => d.AxisLabel(tick));
        Hint("留空可隐藏编号。下标写作 T_{a0}。");
        Buttons(("隐藏", () => { apply(() => d.Labels[tick] = ""); Preview(); }),
            ("恢复自动", () => { apply(() => d.Labels.Remove(tick)); Preview(); }));
        Buttons(("在此添加标记线", () => send("marker")));
        AxisSettings(d, false);
    }

    void RowSettings(Diagram d, Row row)
    {
        Title(row.Kind switch { RowKind.Clock => "时钟", RowKind.Bus => "总线",
            RowKind.Signal => "数字信号", _ => "分隔行" });
        Input(row.Kind == RowKind.Separator ? "标题" : "名称", () => row.Name,
            s => row.Name = s, "name", s => s.Count(c => c == '\n') <= 2, "名称最多三行", 3);
        switch (row.Kind)
        {
            case RowKind.Clock:
                Section("时钟参数");
                AnalogClock(d, row);
                decimal Phase() => (row.Phase % 360 + 360) % 360;
                Number("相位 (°)", Phase, n => row.Phase += n - Phase(), 0, 360);
                if (row.Wave == ClockWave.Square)
                    Number("占空比 (%)", () => row.Duty, n => row.Duty = n, .001m, 99.999m);
                Check("时钟反相", () => row.Invert, b => row.Invert = b);
                Hint("左右拖动时钟可连续调整相位。");
                break;
            case RowKind.Signal:
                Choice("初始电平", Levels, (int)row.Initial.Value, n =>
                {
                    row.Initial.Value = (Level)n;
                    Edit.Normalize(d, row);
                });
                Hint("双击信号行上、中、下部，分别画高电平、高阻和低电平。");
                break;
            case RowKind.Bus:
                Hint("双击总线分段后直接输入文字。按 Alt 双击设置高阻。");
                break;
            case RowKind.Separator:
                Check("显示横线", () => row.SeparatorLine, b => row.SeparatorLine = b);
                Hint("清空标题并关闭横线即可留白。");
                break;
        }
        Section("线条与文字");
        Swatches("颜色", () => row.Color, s => row.Color = s);
        Number("字号", () => (decimal)row.FontSize, n => row.FontSize = (float)n, 6, 96);
        Check("虚线", () => row.Dashed, b => row.Dashed = b);
        if (row.Kind != RowKind.Separator && row.Wave == ClockWave.Square)
            Choice("过渡方式", Shapes, (int)row.Shape, n => row.Shape = (Transition)n);
        Section("名称样式", false);
        Hint("Shift + Enter 换行，最多三行。下标写作 T_{clk}。");
        Swatches("名称颜色", () => row.NameColor, s => row.NameColor = s, "nameColor");
        Choice("对齐", ["靠左", "居中", "靠右"], row.NameAlign switch { "left" => 0, "center" => 1, _ => 2 },
            n => row.NameAlign = n switch { 0 => "left", 1 => "center", _ => "right" });
        Choice("字重", ["继承全图", "粗体", "常规"], row.Bold is bool bold ? bold ? 1 : 2 : 0,
            n => row.Bold = n == 0 ? null : n == 1);
        Choice("名称下划线", ["继承全图", "显示", "隐藏"], row.NameLine is bool line ? line ? 1 : 2 : 0,
            n => row.NameLine = n == 0 ? null : n == 1);
        if (row.Kind is RowKind.Clock or RowKind.Signal && row.Wave == ClockWave.Square)
        {
            Section("方向箭头与参考线", row.Kind == RowKind.Clock);
            CheckPair(("上升沿箭头", () => row.RiseArrow, b => row.RiseArrow = b),
                      ("下降沿箭头", () => row.FallArrow, b => row.FallArrow = b));
            CheckPair(("上升沿参考线", () => row.RiseGuide, b => row.RiseGuide = b),
                      ("下降沿参考线", () => row.FallGuide, b => row.FallGuide = b));
        }
        if (row.Kind != RowKind.Separator) AnalogRow(d, row);
        Section("行操作");
        Buttons(("上移", () => send("up")), ("下移", () => send("down")));
        var buttons = (System.Windows.Controls.Primitives.UniformGrid)group.Children[^1];
        buttons.Children[0].IsEnabled = d.Rows[0] != row;
        buttons.Children[1].IsEnabled = d.Rows[^1] != row;
        Buttons(("复制一行", () => send("duplicate")), ("删除行", () => send("delete")));
    }

    void SegmentSettings(Diagram d, Row row, Segment segment, bool edge)
    {
        bool bus = row.Kind == RowKind.Bus;
        if (!edge) Title(bus ? "总线分段" : "信号段");
        else if (segment.Glitch) Title("毛刺");
        Hint(row.Name);
        if (segment != row.Initial)
            Number(T("时刻 ({0})", d.Unit), () => segment.Time, n => Edit.Move(row, segment, n, d.Duration),
                0, d.Duration, "time");
        if (edge)
        {
            Choice("过渡方式", ["继承整行", .. Shapes], segment.Shape is Transition shape ? (int)shape + 1 : 0,
                n => segment.Shape = n == 0 ? null : (Transition)(n - 1));
            Choice("方向箭头", ["继承整行", "显示", "隐藏"], segment.Arrow is null ? 0 : segment.Arrow.Value ? 1 : 2,
                n => segment.Arrow = n == 0 ? null : n == 1);
            Swatches("线条颜色", () => segment.Color, s => segment.Color = s);
            AnalogSegment(d, row, segment, edge);
            Buttons(("恢复行样式", () =>
            {
                apply(() => { segment.Shape = null; segment.Arrow = null; segment.Color = ""; segment.Effect = null; });
                send("refresh");
            }));
            Buttons((segment.Glitch ? "删除毛刺" : "删除跳变沿", () => send("delete")));
            return;
        }
        Readout("区间", () =>
        {
            decimal end = row.Edges.FirstOrDefault(next => next.Time > segment.Time)?.Time ?? d.Duration;
            return $"{segment.Time:0.######} – {end:0.######} {d.Unit}";
        });
        if (!segment.Glitch)
            Choice("电平状态", Levels, (int)segment.Value, n =>
            {
                segment.Value = (Level)n;
                Edit.Normalize(d, row);
            }, true);
        Input("分段文本", () => segment.Text, t => segment.Text = t, "text",
            s => s.Count(c => c == '\n') <= 1, "分段文字最多两行", 2);
        Hint("按 Enter 提交，Shift + Enter 换行。");
        Section("局部样式");
        Swatches("线条颜色", () => segment.Color, s => segment.Color = s);
        Swatches("背景填充", () => segment.Fill, s => segment.Fill = s, "fill");
        Choice("线型", ["继承整行", "实线", "虚线"], segment.Dashed is null ? 0 : segment.Dashed.Value ? 2 : 1,
            n => segment.Dashed = n == 0 ? null : n == 2);
        Number("字号", () => (decimal)(segment.FontSize ?? row.FontSize), n => segment.FontSize = (float)n, 6, 96);
        AnalogSegment(d, row, segment, edge);
        CaptionSettings(segment);
        group = this;
        Buttons(("恢复行样式", () =>
        {
            apply(() =>
            {
                segment.Color = segment.Fill = "";
                segment.Dashed = null;
                segment.FontSize = null;
                segment.Noise = null;
                segment.Hatch = segment.CrossHatch = false;
                segment.FillOpacity = 100;
                segment.TextStyle = new();
            });
            send("refresh");
        }));
        if (segment != row.Initial) Buttons(("删除分段起始沿", () => send("delete")));
    }
}
