using System.Text.Json.Serialization;
namespace WaveSketch;

public sealed class ChartColors
{
    public string Background { get; set; } = "";
    public string Wave { get; set; } = "";
    public string Text { get; set; } = "";
    public string Grid { get; set; } = "";
    public string Accent { get; set; } = "";
    public string Selection { get; set; } = "";
}

public partial class Row
{
    public bool? NameLine { get; set; }
}

public partial class Diagram
{
    public bool ShowAxis { get; set; } = true;
    public bool Header { get; set; }
    [JsonIgnore] public float HeaderHeight => Header ? 40 : 0;
    [JsonIgnore] public float PlotTop => HeaderHeight + Viewport.Ruler;
    public float TickSize { get; set; } = 11;
    public bool TickBold { get; set; }
    public float NameSize { get; set; } = 13;
    public bool NameBold { get; set; }
    public bool RowLines { get; set; }
    public bool NameMatchesPaper { get; set; }
    public bool AxisMatchesPaper { get; set; }
    public float AnnotationStroke { get; set; } = 1.5f;
    public ChartColors LightColors { get; set; } = new();
    public ChartColors DarkColors { get; set; } = new();
    public ChartColors Colors(bool dark) => dark ? DarkColors : LightColors;

    public float NameSizeOf(Row row) => row.FontSize == 13 ? NameSize : row.FontSize;

    // Tick and marker positions belong to the time coordinate, never the printed number.
    public SortedDictionary<int, decimal> Skips { get; set; } = [];

    public decimal NumberAt(decimal time)
    {
        decimal offset = Start;
        foreach (var (tick, number) in Skips)
        {
            if (tick > time) break;
            offset = number - tick * Increment;
        }
        return offset + time * Increment;
    }

    public string AxisLabel(int tick) => $"{Prefix}{NumberAt(tick):0.######}{Suffix}";

    // Find the earliest position with this displayed number. Numbers omitted by a jump have none.
    public decimal? PositionOf(decimal number)
    {
        decimal first = 0, origin = Start;
        decimal Candidate() => Increment == 0
            ? number == origin ? first : -1
            : first + (number - origin) / Increment;
        foreach (var (tick, label) in Skips)
        {
            if (tick > Duration) break;
            decimal at = Candidate();
            if (at >= first && at < tick) return at;
            first = tick;
            origin = label;
        }
        decimal last = Candidate();
        return last >= first && last <= Duration ? last : null;
    }

    public int AddMarkers(decimal start, decimal end, decimal step,
        bool dashed = true, float? stroke = null, string color = "", Guid? scope = null, bool behindBus = false)
    {
        var times = Notes.Where(n => n.Kind == Tool.Marker).Select(n => n.A.Time).ToHashSet();
        int added = 0;
        decimal direction = Math.Sign(end - start);
        if (step <= 0 || Math.Abs(end - start) > step * 4999)
            throw new ArgumentException(Lang.T("标记线间隔应为正数，每组最多 5000 条。"));
        for (decimal distance = 0; distance <= Math.Abs(end - start); distance += step)
        {
            if (PositionOf(start + distance * direction) is not decimal time || !times.Add(time)) continue;
            Notes.Add(new Note { Kind = Tool.Marker, A = new Anchor { Time = time },
                Dashed = dashed, Stroke = stroke, Color = color, Scope = scope, HideBehindBus = behindBus });
            added++;
        }
        return added;
    }

    public void ResetNumbering()
    {
        Start = 0; Increment = 1;
        Prefix = Suffix = "";
        TickSize = 11; TickBold = false;
        Labels.Clear();
        Skips.Clear();
    }

    public void ResetAppearance()
    {
        var defaults = new Diagram();
        Height = defaults.Height;
        Gap = defaults.Gap;
        NameWidth = defaults.NameWidth;
        Stroke = defaults.Stroke;
        AnnotationStroke = defaults.AnnotationStroke;
        NameSize = defaults.NameSize;
        NameBold = false;
        Grid = ShowAxis = Magnet = Glitches = true;
        Snap = defaults.Snap;
        RowLines = Header = NameMatchesPaper = AxisMatchesPaper = Border = false;
        LightColors = new();
        DarkColors = new();
        Crop = 0; Margin = defaults.Margin;
        ResetNumbering();
    }
}
