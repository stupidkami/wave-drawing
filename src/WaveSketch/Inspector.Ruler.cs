using System.Windows;
using System.Windows.Controls;
using static WaveSketch.Lang;

namespace WaveSketch;

public sealed partial class Inspector
{
    void ChartColorsPanel(Diagram d)
    {
        bool dark = Window.GetWindow(this) is MainWindow { IsDark: true };
        var colors = d.Colors(dark);
        Section(dark ? "深色主题配色" : "浅色主题配色", false);
        Swatches("画布背景", () => colors.Background, s => colors.Background = s, "background");
        Swatches("默认波形", () => colors.Wave, s => colors.Wave = s, "wave");
        Swatches("默认文字", () => colors.Text, s => colors.Text = s, "textColor");
        Swatches("网格线", () => colors.Grid, s => colors.Grid = s, "grid");
        Swatches("强调色", () => colors.Accent, s => colors.Accent = s, "accent");
        Swatches("选中颜色", () => colors.Selection, s => colors.Selection = s, "selection");
        Buttons(("恢复当前主题颜色", () =>
        {
            apply(() =>
            {
                if (dark) d.DarkColors = new();
                else d.LightColors = new();
            });
            send("refresh");
        }));
        Hint("主题颜色随工程保存。导出使用浅色主题。");
    }

    void RulerExtras(Diagram d)
    {
        Section("自定义刻度", false);
        Hint("点选标尺上的刻度可单独改名或隐藏。");
        var labelList = Caption("", "Muted");
        group.Children.Add(labelList);
        void ListLabels() => labelList.Text = string.Join("\n", d.Labels.OrderBy(pair => pair.Key)
            .Select(k => $"{k.Key} {d.Unit}    {d.AxisLabel(k.Key)}  →  {(k.Value == "" ? T("隐藏") : k.Value)}"));
        ListLabels();
        previews.Add(ListLabels);
        Buttons(("清除自定义刻度", () => { apply(d.Labels.Clear); Preview(); }));

        Section("跳号", false);
        Hint("例如第 6 格设为 10，则第 5 格后接 10。波形与标记线位置不变。");
        foreach (var tick in d.Skips.Keys)
        {
            Number(T("第 {0} 格", tick), () => d.Skips[tick], n => d.Skips[tick] = n, -1_000_000_000, 1_000_000_000);
            Buttons((T("移除第 {0} 格跳号", tick), () =>
            {
                apply(() => d.Skips.Remove(tick));
                send("refresh");
            }));
        }
        int skipAt = Math.Min(6, (int)d.Duration);
        decimal skipTo = d.NumberAt(skipAt) + 4 * d.Increment;
        Number("起始格位", () => skipAt, n => skipAt = (int)n, 0, 1_000_000, whole: true);
        Number("跳至编号", () => skipTo, n => skipTo = n, -1_000_000_000, 1_000_000_000);
        Buttons(("设置跳号", () =>
        {
            apply(() => d.Skips[skipAt] = skipTo);
            send("refresh");
        }), ("全部移除", () =>
        {
            apply(d.Skips.Clear);
            send("refresh");
        }));

        Section("标记线", false);
        var lines = new ComboBox();
        Field("已有标记", lines);
        void ShowMarkers()
        {
            var ordered = d.Notes.Where(n => n.Kind == Tool.Marker).OrderBy(n => n.A.Time).ToArray();
            int previous = lines.SelectedIndex;
            lines.ItemsSource = ordered.Select(n =>
            {
                decimal t = n.A.Time;
                var custom = t == decimal.Truncate(t) && d.Labels.TryGetValue((int)t, out var label) && label.Length > 0
                    ? "  ·  " + label : "";
                return $"{d.Prefix}{d.NumberAt(t):0.######}{d.Suffix}{custom}  ({t:0.######} {d.Unit})";
            }).ToArray();
            lines.Tag = ordered;
            lines.SelectedIndex = ordered.Length == 0 ? -1 : Math.Clamp(previous, 0, ordered.Length - 1);
        }
        ShowMarkers();
        // Refresh the list on numbering changes only, not while dragging a waveform.
        previews.Add(ShowMarkers);
        Buttons(("移除此线", () =>
        {
            if (lines.SelectedIndex < 0) return;
            var selected = ((Note[])lines.Tag)[lines.SelectedIndex];
            apply(() => d.Notes.Remove(selected));
            ShowMarkers();
        }), ("清空标记线", () =>
        {
            apply(() => d.Notes.RemoveAll(n => n.Kind == Tool.Marker));
            ShowMarkers();
        }));
        Hint("点击画布中的标记线可单独改位置、线型、粗细和终止行。");

        decimal start = d.NumberAt(0), end = d.NumberAt(d.Duration);
        decimal step = d.Increment == 0 ? 1 : Math.Abs(d.Increment);
        decimal stroke = (decimal)d.AnnotationStroke;
        bool dashed = true, behind = false;
        Guid? scope = null;
        string color = "";
        Section("标记线序列", false);
        Hint("按显示编号输入，支持半格。单条只取起点。跳过编号空缺和已有标记。");
        Number("起点编号", () => start, n => start = n, -1_000_000_000_000, 1_000_000_000_000);
        Number("终点编号", () => end, n => end = n, -1_000_000_000_000, 1_000_000_000_000);
        Number("间隔", () => step, n => step = n, .000001m, 1_000_000_000);
        Number("线宽", () => stroke, n => stroke = n, .5m, 12);
        Choice("终止行", ["所有行", .. d.Rows.Select((r, i) => $"{i + 1} · {r.Name}")], 0,
            i => scope = i == 0 ? null : d.Rows[i-1].Id);
        Check("虚线", () => dashed, b => dashed = b);
        Check("经过总线时隐藏", () => behind, b => behind = b);
        Swatches("颜色", () => color, s => color = s, "seriesColor");
        var result = Caption("", "Accent");
        void Add(decimal to)
        {
            if (Math.Abs(to - start) > step * 4999)
            {
                result.Text = T("每组最多 5000 条，请增加间隔。");
                return;
            }
            int count = 0;
            apply(() => count = d.AddMarkers(start, to, step, dashed, (float)stroke, color, scope, behind));
            result.Text = count == 0 ? T("无新标记，请检查编号和已存在的线。") : T("已添加 {0} 条标记线。", count);
            ShowMarkers();
        }
        Buttons(("添加单条", () => Add(start)), ("添加序列", () => Add(end)));
        group.Children.Add(result);
    }
}
