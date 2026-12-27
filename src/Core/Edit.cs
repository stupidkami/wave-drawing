using System.Text.Json;

namespace WaveSketch;

public static class Edit
{
    public static Row Add(Diagram d, RowKind kind)
    {
        var prefix = kind switch
        {
            RowKind.Clock => "CLK",
            RowKind.Signal => "DATA",
            RowKind.Bus => "BUS",
            _ => Lang.T("分隔")
        };
        string name = prefix;
        for (int i = 2; d.Rows.Any(r => r.Name == name); i++) name = prefix + i;
        var row = new Row
        {
            Kind = kind,
            Name = name,
            RiseArrow = kind == RowKind.Clock,
            Initial = new Segment { Value = kind == RowKind.Bus ? Level.HL : Level.Low },
            Shape = kind switch
            {
                RowKind.Bus => Transition.Uncertain,
                RowKind.Signal => Transition.Sloped,
                _ => Transition.Vertical
            }
        };
        d.Rows.Add(row);
        return row;
    }

    public static Row Paste(Diagram d, Row row, int insertIndex)
    {
        var copy = JsonSerializer.Deserialize<Row>(JsonSerializer.SerializeToUtf8Bytes(row))!;
        copy.Id = Guid.NewGuid();
        copy.Initial.Id = Guid.NewGuid();
        foreach (var s in copy.Edges) s.Id = Guid.NewGuid();
        d.Rows.Insert(insertIndex, copy);
        return copy;
    }

    public static decimal Snap(Diagram d, decimal time)
    {
        var t = d.Snap == 0 ? decimal.Round(time, 6)
            : decimal.Round(time / d.Snap, MidpointRounding.AwayFromZero) * d.Snap;
        return Math.Clamp(t, 0, d.Duration);
    }

    public static Segment? Draw(Diagram d, Row row, decimal time, Level value)
    {
        if (time < 0 || time >= d.Duration) return null;
        var previous = row.At(time);
        if (time == 0)
        {
            row.Initial.Value = value;
            Normalize(d, row);
            return row.Initial;
        }
        if (previous.Time == time)
        {
            RemoveEdge(d, row, previous);
            return null;
        }

        bool repeat = row.Kind == RowKind.Signal && value == previous.Value;
        if (repeat && !(d.Glitches && value is Level.Low or Level.High)) return null;
        var edge = new Segment { Time = time, Value = value, Glitch = repeat };
        row.Edges.Insert(row.Edges.IndexOf(previous) + 1, edge);
        Normalize(d, row);
        return edge;
    }

    public static void Normalize(Diagram d, Row row)
    {
        if (row.Kind != RowKind.Signal) return;
        // A glitch is a pulse on the underlying level, not a new steady state.
        var previous = row.Initial.Value;
        row.Edges.RemoveAll(s =>
        {
            if (s.Glitch && previous is Level.Low or Level.High)
            {
                s.Value = previous;
                return false;
            }
            if (s.Value == previous || s.Glitch)
            {
                Detach(d, row, s);
                return true;
            }
            previous = s.Value;
            return false;
        });
    }

    public static void RemoveEdge(Diagram d, Row row, Segment edge)
    {
        Detach(d, row, edge);
        row.Edges.Remove(edge);
        Normalize(d, row);
    }

    public static void RemoveRow(Diagram d, Row row)
    {
        Detach(d, row, null);
        d.Notes.RemoveAll(n => n.Kind == Tool.Break && n.Scope == row.Id);
        foreach (var n in d.Notes.Where(n => n.Scope == row.Id)) n.Scope = null;
        d.Rows.Remove(row);
    }

    // Resolve both coordinates before deleting the object an endpoint references.
    static void Detach(Diagram d, Row row, Segment? edge)
    {
        foreach (var n in d.Notes) { Release(n.A); Release(n.B); }
        void Release(Anchor a)
        {
            if (a.RowId != row.Id || (edge != null && a.EdgeId != edge.Id)) return;
            a.Time = edge?.Time ?? a.When(d);
            a.Y = a.Top(d);
            a.RowId = a.EdgeId = null;
        }
    }

    public static void Move(Row row, Segment edge, decimal time, decimal duration)
    {
        int i = row.Edges.IndexOf(edge);
        var left = i == 0 ? 0 : row.Edges[i - 1].Time;
        var right = i + 1 == row.Edges.Count ? duration : row.Edges[i + 1].Time;
        var gap = Math.Min(.000001m, (right - left) / 3);
        edge.Time = Math.Clamp(time, left + gap, right - gap);
    }

    public static void Flip(Row row)
    {
        if (row.Kind == RowKind.Clock) row.Invert = !row.Invert;
        else
        {
            row.Initial.Value = Inverse(row.Initial.Value);
            foreach (var s in row.Edges) s.Value = Inverse(s.Value);
        }

        static Level Inverse(Level v) => v switch
        {
            Level.Low => Level.High, Level.High => Level.Low,
            Level.WeakLow => Level.WeakHigh, Level.WeakHigh => Level.WeakLow,
            _ => v
        };
    }

    public static Anchor ClockAnchor(Row row, decimal time)
    {
        Anchor Nearest(bool falling)
        {
            var cycle = decimal.Round((time - row.ClockTime(0, falling)) / row.Period);
            return new Anchor { RowId = row.Id, Cycle = (long)cycle, Falling = falling };
        }
        var rise=Nearest(false);
        var fall=Nearest(true);
        return Math.Abs(time-row.ClockTime(rise.Cycle,false)) <= Math.Abs(time-row.ClockTime(fall.Cycle,true)) ? rise : fall;
    }

    public static Anchor Locate(Diagram d, Viewport v, float x, float y)
    {
        var time = v.Time(d, x);
        var top = y - d.PlotTop + v.ScrollY;
        var index = (int)MathF.Floor(top / d.Pitch);
        var free = new Anchor { Time = Snap(d, time), Y = top };
        if (!d.Magnet || index < 0 || index >= d.Rows.Count) return free;
        var row = d.Rows[index];
        if (Math.Abs(y - v.Y(d, index)) > d.Height / 2 + 8) return free;
        if (row.Kind == RowKind.Clock)
        {
            if (row.Wave != ClockWave.Square) return free;
            var hit = ClockAnchor(row,time);
            return Math.Abs(x - v.X(d, hit.When(d))) <= 8 ? hit : free;
        }
        var edge = row.Edges.MinBy(e => Math.Abs(time - e.Time));
        return edge != null && Math.Abs(x - v.X(d, edge.Time)) <= 8
            ? new Anchor { RowId = row.Id, EdgeId = edge.Id } : free;
    }
}
