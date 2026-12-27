using System.Text.Json.Serialization;
namespace WaveSketch;

public enum RowKind { Clock, Signal, Bus, Separator }
public enum Level { Low, High, Z, WeakLow, WeakHigh, HL }
public enum Transition { Vertical, Sloped, Uncertain }
public enum Tool { Select, Text, Arrow, Curve, Setup, Hold, Break, Group, Marker }
public enum Part { None, Row, Segment, Edge, Tick, Axis, Note, ClockEdge }

public sealed class CaptionStyle
{
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public string Align { get; set; } = "center";
    public string Color { get; set; } = "";
    public float ShiftX { get; set; }
    public float ShiftY { get; set; }
}

public partial class Segment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public decimal Time { get; set; }
    public Level Value { get; set; }
    public bool Glitch { get; set; }
    public string Text { get; set; } = "";
    public string Color { get; set; } = "";
    public string Fill { get; set; } = "";
    public bool Hatch { get; set; }
    public bool CrossHatch { get; set; }
    public int FillOpacity { get; set; } = 100;
    public CaptionStyle TextStyle { get; set; } = new();
    public Transition? Shape { get; set; }
    public bool? Arrow { get; set; }
    public bool? Dashed { get; set; }
    public float? FontSize { get; set; }
}

public partial class Row
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public RowKind Kind { get; set; }
    public string Name { get; set; } = "";
    public bool? Bold { get; set; }
    public string NameAlign { get; set; } = "right";
    public string NameColor { get; set; } = "";
    public Segment Initial { get; set; } = new();
    public List<Segment> Edges { get; set; } = [];
    public decimal Period { get; set; } = 2;
    public decimal Phase { get; set; } // continuous degrees
    public decimal Duty { get; set; } = 50;
    public bool Invert { get; set; }
    public bool RiseArrow { get; set; }
    public bool FallArrow { get; set; }
    public bool RiseGuide { get; set; }
    public bool FallGuide { get; set; }
    public string Color { get; set; } = "";
    public bool Dashed { get; set; }
    public float FontSize { get; set; } = 13;
    public Transition Shape { get; set; }
    public bool SeparatorLine { get; set; } = true;
    public Segment At(decimal t) => Edges.LastOrDefault(s => s.Time <= t) ?? Initial;
    public Segment Find(Guid id) => Initial.Id == id ? Initial : Edges.First(e => e.Id == id);
    public decimal ClockTime(long cycle, bool falling) =>
        (cycle + Phase / 360m + ((falling ^ Invert) ? Duty / 100m : 0)) * Period;
}

public class Anchor
{
    public bool RowOnly { get; set; }
    public Guid? RowId { get; set; }
    public Guid? EdgeId { get; set; }
    public long Cycle { get; set; }
    public bool Falling { get; set; }
    public decimal Time { get; set; }
    public float Y { get; set; } // absolute DIP below ruler when free, offset from row center when bound
    public decimal When(Diagram d)
    {
        if (RowOnly || RowId is not Guid id) return Time;
        var r = d.Rows.First(r => r.Id == id);
        if (EdgeId is Guid edge) return r.Find(edge).Time;
        return r.Kind == RowKind.Clock ? r.ClockTime(Cycle, Falling) : Time;
    }
    public float Top(Diagram d) => RowId == null ? Y : (d.Rows.FindIndex(r=>r.Id==RowId)+0.5f)*d.Pitch+Y;
}

public partial class Note
{
    public Note Copy() => (Note)MemberwiseClone();
    public Guid Id { get; set; } = Guid.NewGuid();
    public Tool Kind { get; set; }
    public Anchor A { get; set; } = new();
    public Anchor B { get; set; } = new();
    public string Text { get; set; } = "";
    public bool Auto { get; set; } = true;
    public string Color { get; set; } = "";
    public float Size { get; set; } = 13;
    public float Dx { get; set; }
    public float Dy { get; set; }
    public float Height { get; set; } = -22;
    public float Cx { get; set; }
    public float Cy { get; set; } = -45;
    public Guid? Scope { get; set; } // Break only this row, Marker through this row
    public string Label(Diagram d) => Auto && Kind is Tool.Setup or Tool.Hold
        ? $"{Math.Abs(B.When(d) - A.When(d)):0.######} {d.Unit}" : Text;
}

public partial class Diagram
{
    public int SchemaVersion { get; set; } = 1;
    public decimal Duration { get; set; } = 20;
    public string Unit { get; set; } = "ns";
    public float Height { get; set; } = 34;
    public float Gap { get; set; } = 16;
    [JsonIgnore] public float Pitch => Height + Gap;
    public float NameWidth { get; set; } = 90;
    public float Stroke { get; set; } = 1.5f;
    public bool Grid { get; set; } = true;
    public decimal Snap { get; set; } = 0.1m; // 0 off
    public bool Magnet { get; set; } = true;
    public bool Glitches { get; set; } = true;
    public decimal Start { get; set; }
    public decimal Increment { get; set; } = 1;
    public string Prefix { get; set; } = "";
    public string Suffix { get; set; } = "";
    public Dictionary<int,string> Labels { get; set; } = [];
    public decimal Crop { get; set; } // 0 full
    public bool Border { get; set; }
    public int Margin { get; set; } = 16;
    public List<Row> Rows { get; set; } = [];
    public List<Note> Notes { get; set; } = [];
}

public record Pick(Part Part = Part.None, Guid RowId = default, Guid Id = default, int Tick = 0, long Cycle = 0, bool Falling = false);
public class Viewport
{
    public const float Ruler = 34;
    public float Scale = 60;
    public float ScrollX, ScrollY;
    public float X(Diagram d, decimal time) => d.NameWidth + (float)time * Scale - ScrollX;
    public decimal Time(Diagram d, float x) => (decimal)((x - d.NameWidth + ScrollX) / Scale);
    public float Y(Diagram d, int index) => d.PlotTop+(index+0.5f)*d.Pitch-ScrollY;
}
