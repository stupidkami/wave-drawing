namespace WaveSketch;

public enum MeasureStyle { Outward, Inward, Outside, None }
public enum BraceAxis { Auto, Horizontal, Vertical }

public partial class Note
{
    public float? Stroke { get; set; }
    public bool? Dashed { get; set; }
    public bool? StartHead { get; set; }
    public bool EndHead { get; set; } = true;
    public float HeadSize { get; set; } = 8;
    public bool SnapToEdges { get; set; } = true;
    public string TextColor { get; set; } = "";
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Opaque { get; set; } = true;
    public bool Fixed { get; set; }
    public float FixedX { get; set; }
    public float FixedY { get; set; }
    public bool HideBehindBus { get; set; }
    public MeasureStyle Arrows { get; set; }
    public float Tail { get; set; } = 20;
    public bool Connector { get; set; } = true;
    public bool StartCap { get; set; } = true;
    public bool EndCap { get; set; } = true;
    public bool Ticks { get; set; }
    public BraceAxis Axis { get; set; }
    public bool FlipSide { get; set; }
    public float BraceDepth { get; set; } = 8;
    public float? C2x { get; set; }
    public float? C2y { get; set; }

    public bool Conflicts(Diagram d, decimal time) => Kind==Tool.Marker &&
        d.Notes.Any(n => n!=this && n.Kind==Tool.Marker && n.A.Time==time);

    // Legacy files carry one quadratic handle. Degree elevation preserves that
    // exact curve while making the two cubic handles independently editable.
    public (float X, float Y, float X2, float Y2) Handles() =>
        C2x is null
            ? (Cx * 2 / 3, Cy * 2 / 3, Cx * 2 / 3, Cy * 2 / 3)
            : (Cx, Cy, C2x.Value, C2y ?? 0);

    public void SetHandles(float x, float y, float x2, float y2) =>
        (Cx, Cy, C2x, C2y) = (x, y, x2, y2);

    public void ResetHandles(Diagram d)
    {
        float dy = B.Top(d) - A.Top(d);
        if (Math.Abs(dy) > 18) SetHandles(0, -dy / 3, 0, dy / 3);
        else
        {
            float bend = A.Top(d) < 40 ? 34 : -34;
            SetHandles(0, bend, 0, bend);
        }
    }

    public void Release(Diagram d, Anchor a)
    {
        a.Time = a.When(d);
        a.Y = a.Top(d);
        a.RowId = a.EdgeId = null;
    }
}
