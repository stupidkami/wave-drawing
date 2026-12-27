using System.Text.Json.Serialization;

namespace WaveSketch;

public enum ClockWave { Square, Sine, Triangle, Sawtooth }
public enum EdgeEffect { Plain, Uncertain, Ringing, Rc, Ramp, SCurve, SCurveRing, Staircase }
public enum VoltageStyle { Dash, Dot, Solid }
public enum ShadeStyle { None, Solid, Hatch }

public class VoltageMarker
{
    public string Label { get; set; } = "Vref";
    public float Level { get; set; } = 50;
    public VoltageStyle Style { get; set; }
}

public class EdgeStyle
{
    public EdgeEffect Kind { get; set; }
    public decimal Width { get; set; } = .8m;
    public ShadeStyle Shade { get; set; } = ShadeStyle.Solid;
    public float Amplitude { get; set; } = 18;
    public float Cycles { get; set; } = 3;
    public float Decay { get; set; } = 3;
    public bool Sustain { get; set; }
    public float Sharpness { get; set; } = 5;
    public int Steps { get; set; } = 5;
    public EdgeStyle Copy() => (EdgeStyle)MemberwiseClone();
}

public class ClockOverride
{
    public long Cycle { get; set; }
    public bool Falling { get; set; }
    public Transition? Shape { get; set; }
    public EdgeStyle? Effect { get; set; }
    public bool? Arrow { get; set; }
    public string Color { get; set; } = "";
}

public partial class Row
{
    public ClockWave Wave { get; set; }
    [JsonIgnore] public decimal Frequency
    {
        get => 1 / Period;
        set => Period = 1 / value;
    }
    public float Clip { get; set; }
    public bool Differential { get; set; }
    public bool DifferentialDashed { get; set; } = true;
    public float WeakHigh { get; set; } = 75;
    public float WeakLow { get; set; } = 25;
    public float Noise { get; set; }
    public int Roughness { get; set; } = 4;
    public string TopRail { get; set; } = "";
    public string BottomRail { get; set; } = "";
    public float RailSize { get; set; }
    public List<VoltageMarker> Markers { get; set; } = [];
    public EdgeStyle Effect { get; set; } = new();
    public List<ClockOverride> ClockOverrides { get; set; } = [];

    public ClockOverride? ClockAt(long cycle, bool falling)
    {
        foreach (var edge in ClockOverrides)
            if (edge.Cycle == cycle && edge.Falling == falling) return edge;
        return null;
    }

    public ClockOverride OverrideAt(long cycle, bool falling)
    {
        var current = ClockAt(cycle, falling);
        if (current != null) return current;
        var entry = new ClockOverride { Cycle = cycle, Falling = falling };
        ClockOverrides.Add(entry);
        return entry;
    }
}

public partial class Segment
{
    public EdgeStyle? Effect { get; set; }
    public float? Noise { get; set; }
}

public static class EffectHandle
{
    public static decimal ClockLimit(Row row) =>
        row.Period * Math.Min(row.Duty, 100 - row.Duty) * .009m;

    public static float ClockHalf(Row row, ClockOverride? edge, float scale)
    {
        var effect = edge?.Effect ?? row.Effect;
        float max = (float)ClockLimit(row) * scale / 2;
        return effect.Kind != EdgeEffect.Plain ? Math.Min(max, (float)effect.Width * scale / 2)
            : (edge?.Shape ?? row.Shape) == Transition.Vertical ? 0 : Math.Min(max, 6);
    }

    public static float HalfWidth(Row row, int index, decimal duration, float scale)
    {
        var edge = row.Edges[index];
        var style = edge.Effect ?? row.Effect;
        var left = index == 0 ? 0 : row.Edges[index - 1].Time;
        var right = index + 1 == row.Edges.Count ? duration : row.Edges[index + 1].Time;
        var width = edge.Glitch ? 3 : style.Kind != EdgeEffect.Plain ? (float)style.Width * scale / 2 :
            (edge.Shape ?? row.Shape) == Transition.Vertical ? 0 : 7;
        return Math.Min(width, (float)Math.Min(edge.Time - left, right - edge.Time) * scale * .45f);
    }

    public static (float X, float Y)? At(Diagram d, Viewport v, Pick pick)
    {
        if (pick.Part is not (Part.Edge or Part.ClockEdge)) return null;
        int index = d.Rows.FindIndex(r => r.Id == pick.RowId);
        var row = d.Rows[index];
        float y = v.Y(d, index) - d.Height / 2 - 4;
        if (pick.Part == Part.ClockEdge)
        {
            var target = row.ClockAt(pick.Cycle, pick.Falling);
            if ((target?.Effect ?? row.Effect).Kind == EdgeEffect.Plain) return null;
            return (v.X(d, row.ClockTime(pick.Cycle, pick.Falling)) + ClockHalf(row, target, v.Scale), y);
        }
        int edgeIndex = row.Edges.FindIndex(e => e.Id == pick.Id);
        var edge = row.Edges[edgeIndex];
        if (edge.Glitch || (edge.Effect ?? row.Effect).Kind == EdgeEffect.Plain) return null;
        float x = v.X(d, edge.Time) + HalfWidth(row, edgeIndex, d.Duration, v.Scale);
        return (x,y);
    }

    public static void Drag(Diagram d, Viewport v, Pick pick, float x)
    {
        var row = d.Rows.First(r => r.Id == pick.RowId);
        decimal NewWidth(decimal t, decimal limit) =>
            Math.Min(limit, Math.Max(.000001m, decimal.Round(2*(v.Time(d,x)-t), 6)));
        if (pick.Part == Part.ClockEdge)
        {
            var target = row.OverrideAt(pick.Cycle, pick.Falling);
            var style = target.Effect ??= row.Effect.Copy();
            style.Width = NewWidth(row.ClockTime(pick.Cycle,pick.Falling), ClockLimit(row));
            return;
        }
        var edge = row.Find(pick.Id);
        var effect = edge.Effect ??= row.Effect.Copy();
        var i = row.Edges.IndexOf(edge);
        decimal left = i == 0 ? 0 : row.Edges[i - 1].Time;
        decimal right = i + 1 == row.Edges.Count ? d.Duration : row.Edges[i + 1].Time;
        decimal max = Math.Min(edge.Time - left, right - edge.Time) * .9m;
        effect.Width = NewWidth(edge.Time, max);
    }
}
