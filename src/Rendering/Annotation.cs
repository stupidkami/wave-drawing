using SkiaSharp;
namespace WaveSketch;

// Drawing, hit testing and export use the same geometry.
internal sealed class Annotation : IDisposable
{
    public readonly SKPath Path;
    public readonly SKPoint A, B, Control, Control2;
    public readonly SKRect Box;
    public readonly string[] Lines;
    public readonly List<(string Name, SKPoint Point)> Handles = [];
    public readonly List<(SKPoint From, SKPoint To, float Size)> Heads = [];
    public readonly float MeasureY;

    public Annotation(Diagram d, Viewport v, Note n, SKFont font)
    {
        float top = d.PlotTop - v.ScrollY;
        SKPoint Position(Anchor a) => new(v.X(d, a.When(d)), top + a.Top(d));
        A = n.Fixed ? new(n.FixedX, n.FixedY) : Position(n.A);
        B = Position(n.B);
        var mid = new SKPoint((A.X+B.X)/2, (A.Y+B.Y)/2);
        MeasureY = mid.Y + n.Height;
        using var path = new SKPathBuilder();
        void Line(float x, float y, float x2, float y2)
        {
            path.MoveTo(x, y);
            path.LineTo(x2, y2);
        }

        SKPoint label = mid;
        switch (n.Kind)
        {
            case Tool.Text:
                label = A;
                break;
            case Tool.Marker:
            case Tool.Break:
            {
                int scope = n.Scope == null ? -1 : d.Rows.FindIndex(row => row.Id == n.Scope);
                int last = scope < 0 ? Math.Max(1, d.Rows.Count) : scope + 1;
                if (n.Kind == Tool.Marker)
                {
                    float start = top;
                    if (n.HideBehindBus)
                    {
                        for (int i = 0; i < Math.Min(last,d.Rows.Count); i++)
                            if (d.Rows[i].Kind == RowKind.Bus)
                            {
                                float bus = v.Y(d,i);
                                Line(A.X, start, A.X, bus - d.Height/2);
                                start = bus + d.Height/2;
                            }
                    }
                    Line(A.X, start, A.X, top + last*d.Pitch);
                    label = new(A.X, top + n.Size);
                }
                else
                {
                    for (int i = Math.Max(0, scope); i < last; i++)
                    {
                        float y = v.Y(d,i);
                        float h = d.Height/2 + 3;
                        foreach (float x in new[] { A.X - 3, A.X + 3 })
                        {
                            path.MoveTo(x+3, y-h);
                            path.LineTo(x-3, y-2);
                            path.LineTo(x+3, y+2);
                            path.LineTo(x-3, y+h);
                        }
                    }
                }
                break;
            }
            case Tool.Setup:
            case Tool.Hold:
            {
                float y = MeasureY;
                float sign = A.X <= B.X ? 1 : -1;
                float length = Math.Abs(B.X - A.X);
                if (n.Connector) Line(A.X, y, B.X, y);
                void End(SKPoint point, float direction, bool cap, bool head)
                {
                    float x = point.X;
                    if (cap) Line(x, Math.Min(point.Y, y-4), x, Math.Max(point.Y, y+4));
                    if (n.Ticks) Line(x-5, point.Y, x+5, point.Y);
                    if (!head || n.Arrows == MeasureStyle.None) return;
                    float size = Math.Min(n.HeadSize, length*.4f);
                    if (n.Arrows == MeasureStyle.Outside)
                    {
                        float tail = x - direction*n.Tail;
                        Line(x, y, tail, y);
                        Heads.Add((new(tail,y), new(x,y), Math.Min(n.HeadSize,n.Tail)));
                    }
                    else if (n.Arrows == MeasureStyle.Outward)
                        Heads.Add((new(x + direction*size,y), new(x,y), size));
                    else
                        Heads.Add((new(x,y), new(x + direction*size,y), size));
                }
                End(A, sign, n.StartCap, n.StartHead ?? true);
                End(B, -sign, n.EndCap, n.EndHead);
                label = new(mid.X, y);
                Handles.Add(("height", label));
                break;
            }
            case Tool.Group:
            {
                bool across = n.Axis == BraceAxis.Horizontal ||
                    n.Axis == BraceAxis.Auto && Math.Abs(A.X - B.X) >= Math.Abs(A.Y - B.Y);
                float start = across ? A.X : A.Y, end = across ? B.X : B.Y;
                float baseline = across ? A.Y : A.X;
                float size = Math.Min(n.BraceDepth, Math.Abs(end - start)/5);
                float center = (start + end) / 2;
                float inner = Math.Sign(end - start) * size;
                int side = n.FlipSide ? 1 : -1;
                SKPoint P(float x, float z) => across ? new(x, baseline + side*z) : new(baseline + side*z, x);
                path.MoveTo(A);
                path.QuadTo(P(start, size), P(start + inner, size));
                path.LineTo(P(center - inner, size));
                path.QuadTo(P(center, size), P(center, size * 2));
                path.QuadTo(P(center, size), P(center + inner, size));
                path.LineTo(P(end - inner, size));
                path.QuadTo(P(end, size), P(end, 0));
                B = P(end, 0);
                label = P(center, size*2 + n.Size);
                break;
            }
            case Tool.Arrow:
                path.MoveTo(A);
                path.LineTo(B);
                if (n.StartHead == true) Heads.Add((B,A,n.HeadSize));
                if (n.EndHead) Heads.Add((A,B,n.HeadSize));
                break;
            case Tool.Curve:
            {
                var (x,y,x2,y2) = n.Handles();
                Control = new((2*A.X+B.X)/3+x, (2*A.Y+B.Y)/3+y);
                Control2 = new((A.X+2*B.X)/3+x2, (A.Y+2*B.Y)/3+y2);
                path.MoveTo(A);
                path.CubicTo(Control, Control2, B);
                label = new((A.X+3*Control.X+3*Control2.X+B.X)/8, (A.Y+3*Control.Y+3*Control2.Y+B.Y)/8);
                Handles.Add(("control", Control));
                Handles.Add(("control2", Control2));
                if (n.StartHead == true) Heads.Add((Control,A,n.HeadSize));
                if (n.EndHead) Heads.Add((Control2,B,n.HeadSize));
                break;
            }
        }
        Path = path.Detach();
        if (n.Kind is Tool.Setup or Tool.Hold or Tool.Arrow or Tool.Curve or Tool.Group)
        {
            Handles.Add(("a", A));
            Handles.Add(("b", B));
        }

        string text = n.Kind == Tool.Break ? "" : n.Label(d);
        Lines = text.Length == 0 ? [] : text.Replace("\r", "").Split('\n');
        if (Lines.Length == 0) return;
        font.Size = n.Size;
        float w = Lines.Max(s => RichText.Width(s, font)) + 8;
        float hText = Lines.Length * n.Size * 1.25f + 2;
        if (n.Kind == Tool.Text) label.X += w / 2;
        if (n.Kind == Tool.Marker) label.X += w / 2 + 3;
        if (n.Kind == Tool.Group && B.X == A.X) label.X += (n.FlipSide ? 1 : -1)*w/2;
        if (n.Kind is Tool.Setup or Tool.Hold && Math.Abs(B.X-A.X) < w + n.HeadSize*2+2) label.Y -= hText/2 + 2;
        Box = SKRect.Create(label.X + n.Dx - w/2, label.Y + n.Dy - hText/2, w, hText);
    }

    SKPath? hitOutline;

    public string Hit(SKPoint p)
    {
        foreach (var (name, point) in Handles)
            if (SKPoint.DistanceSquared(point, p) <= 36) return name;
        if (Box.Contains(p)) return "label";
        if (!SKRect.Inflate(Path.Bounds, 6, 6).Contains(p)) return "";
        if (hitOutline == null)
        {
            using var hitPen = new SKPaint { Style=SKPaintStyle.Stroke, StrokeWidth=10, StrokeCap=SKStrokeCap.Round };
            hitOutline = hitPen.GetFillPath(Path);
        }
        return hitOutline.Contains(p.X, p.Y) ? "body" : "";
    }

    public void Dispose()
    {
        hitOutline?.Dispose();
        Path.Dispose();
    }
}

internal sealed partial class Frame
{
    internal void DrawNote(Note note)
    {
        using var shape = new Annotation(d, v, note, font);
        bool selected = pick.Part == Part.Note && pick.Id == note.Id;
        var color = selected ? active : VisibleColor(Color(note.Color, note.Kind is Tool.Text or Tool.Break ? wire : accent));
        float stroke = note.Stroke ?? d.AnnotationStroke;
        bool dashed = note.Dashed ?? (note.Kind == Tool.Marker);
        if (note.Kind == Tool.Break) c.DrawPath(shape.Path, Stroke(paper, stroke+7));
        if (note.Kind == Tool.Break && !selected && note.Color == "" && d.Rows.Count > 0)
        {
            int start = note.Scope == null ? 0 : d.Rows.FindIndex(r => r.Id == note.Scope);
            int end = note.Scope == null ? d.Rows.Count : start+1;
            for (int i = start; i < end; i++)
            {
                float y = v.Y(d,i);
                c.Save();
                c.ClipRect(new(shape.A.X-12,y-d.Pitch/2,shape.A.X+12,y+d.Pitch/2));
                c.DrawPath(shape.Path, Stroke(VisibleColor(Color(d.Rows[i].Color,wire)),stroke,dashed));
                c.Restore();
            }
        }
        else c.DrawPath(shape.Path, Stroke(color,stroke,dashed));
        foreach (var (from,to,size) in shape.Heads) Arrowhead(from,to,color,size);
        if (selected && note.Kind == Tool.Curve)
        {
            c.DrawLine(shape.A, shape.Control, Stroke(active.WithAlpha(140),1,true));
            c.DrawLine(shape.Control2, shape.B, Stroke(active.WithAlpha(140),1,true));
        }

        var box = shape.Box;
        if (shape.Lines.Length > 0)
        {
            if (note.Opaque) c.DrawRoundRect(box, 3, 3, Fill(paper));
            float lineY = box.MidY - (shape.Lines.Length-1) * note.Size * .625f;
            font.Size = note.Size;
            var textColor = selected ? active : VisibleColor(Color(note.TextColor, color), 188);
            foreach (var text in shape.Lines)
            {
                RichText.Draw(c, text, box.MidX, lineY + note.Size*.35f, SKTextAlign.Center,
                    font, Fill(textColor), note.Bold, note.Italic);
                lineY += note.Size * 1.25f;
            }
            if (selected) c.DrawRoundRect(box, 3, 3, Stroke(active, 1, true));
        }
        if (!selected) return;
        foreach (var (name, point) in shape.Handles)
        {
            if (name == "height" && box.Contains(point)) continue;
            c.DrawCircle(point, 4, Fill(paper));
            c.DrawCircle(point, 4, Stroke(active, 1.6f));
        }
    }
}
