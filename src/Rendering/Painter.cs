using System.Runtime.CompilerServices;
using SkiaSharp;
[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("DesktopTests")]
namespace WaveSketch;

public static class Painter
{
    static readonly object hitLock = new();
    static GeoSig hitSignature;
    static bool hitSignatureValid;
    static Annotation?[] hitLayouts = [];
    static bool hitViewportValid;
    static float hitViewportScale, hitViewportScrollX, hitViewportScrollY;
    static SKFont? hitFont;

    // Test hooks: disabling the cache must give exactly the same results as a fresh rebuild.
    internal static bool HitCacheEnabled { get; set; } = true;
    internal static long HitCacheBuilds { get; private set; }
    internal static long HitCacheReuses { get; private set; }
    internal static long HitCacheInvalidations { get; private set; }
    internal static void ResetHitCacheStats() => HitCacheBuilds = HitCacheReuses = HitCacheInvalidations = 0;

    internal static void ClearHitCache()
    {
        lock (hitLock)
        {
            InvalidateHitLayouts();
            hitViewportValid = false;
        }
    }

    public static void Preview(SKCanvas c, Diagram d, Viewport v, float w, float h, bool dark, Note note)
    {
        using var frame = new Frame(c,d,v,w,h,dark,new Pick(Part.Note,Id:note.Id));
        frame.DrawNote(note);
    }
    public static void Draw(SKCanvas canvas, Diagram d, Viewport v, float width, float height, bool dark, Pick selection,
        SKPoint? pointer = null)
    {
        using var frame = new Frame(canvas, d, v, width, height, dark, selection, pointer: pointer);
        frame.Draw();
    }

    public static (Note? Note, string Handle) HitNote(Diagram d, Viewport v, float x, float y)
    {
        if (!HitCacheEnabled)
        {
            lock (hitLock) return HitNoteUncached(d, v, x, y);
        }
        lock (hitLock)
        {
            // Moving the viewport moves every annotation, so cached layouts cannot be reused.
            // Hit once uncached and refresh the cache on the next call at the same viewport.
            if (!hitViewportValid || v.Scale != hitViewportScale ||
                v.ScrollX != hitViewportScrollX || v.ScrollY != hitViewportScrollY)
            {
                InvalidateHitLayouts();
                hitViewportValid = true;
                hitViewportScale = v.Scale;
                hitViewportScrollX = v.ScrollX;
                hitViewportScrollY = v.ScrollY;
                HitCacheInvalidations++;
                return HitNoteWithFont(d, v, x, y, HitFont());
            }
            var signature = GeoSig.Compute(d);
            if (!hitSignatureValid || signature != hitSignature)
            {
                InvalidateHitLayouts();
                hitSignature = signature;
                hitSignatureValid = true;
                hitLayouts = new Annotation?[d.Notes.Count];
                HitCacheInvalidations++;
            }
            var font = HitFont();
            for (var layer = 1; layer >= 0; layer--)
            {
                if (layer == 0 && x < d.NameWidth) break;
                for (var i = d.Notes.Count - 1; i >= 0; i--)
                {
                    var note = d.Notes[i];
                    if (note.Fixed != (layer == 1)) continue;
                    if (note.Kind is Tool.Marker or Tool.Break && note.Text.Length == 0 &&
                        Math.Abs(v.X(d, note.A.Time) - x) > 12) continue;
                    var layout = hitLayouts[i];
                    if (layout == null)
                    {
                        layout = new Annotation(d, v, note, font);
                        hitLayouts[i] = layout;
                        HitCacheBuilds++;
                    }
                    else HitCacheReuses++;
                    var hit = layout.Hit(new(x, y));
                    if (hit != "") return (note, hit);
                }
            }
            return (null, "");
        }
    }

    static SKFont HitFont() => hitFont ??= new SKFont(Frame.Face, 13);

    static (Note? Note, string Handle) HitNoteUncached(Diagram d, Viewport v, float x, float y)
    {
        using var font = new SKFont(Frame.Face, 13);
        return HitNoteWithFont(d, v, x, y, font);
    }

    static (Note? Note, string Handle) HitNoteWithFont(Diagram d, Viewport v, float x, float y, SKFont font)
    {
        for (var layer = 1; layer >= 0; layer--)
        {
            if (layer == 0 && x < d.NameWidth) break;
            for (var i = d.Notes.Count - 1; i >= 0; i--)
            {
                var note = d.Notes[i];
                if (note.Fixed != (layer == 1)) continue;
                if (note.Kind is Tool.Marker or Tool.Break && note.Text.Length == 0 &&
                    Math.Abs(v.X(d, note.A.Time) - x) > 12) continue;
                using var layout = new Annotation(d, v, note, font);
                var hit = layout.Hit(new(x, y));
                if (hit != "") return (note, hit);
            }
        }
        return (null, "");
    }

    static void InvalidateHitLayouts()
    {
        for (int i = 0; i < hitLayouts.Length; i++) hitLayouts[i]?.Dispose();
        hitLayouts = [];
        hitSignatureValid = false;
    }

    // Every input read by Annotation (geometry, label text, row lookup, viewport) feeds this
    // signature. If a field used by Annotation is added, add it here too.
    readonly record struct GeoSig(ulong A, ulong B)
    {
        public static GeoSig Compute(Diagram d)
        {
            var s = new Builder();
            s.Add(d.Header).Add(d.NameWidth).Add(d.Height).Add(d.Gap).Add(d.Unit);
            // Rows only feed annotation geometry through markers/breaks (row count and kinds)
            // and through anchor resolution below, so hashing every edge would be wasted work.
            s.Add(d.Rows.Count);
            foreach (var row in d.Rows) s.Add((int)row.Kind);
            s.Add(d.Notes.Count);
            foreach (var n in d.Notes)
            {
                s.Add((int)n.Kind).Add(n.Text).Add(n.Auto).Add(n.Size).Add(n.Dx).Add(n.Dy)
                 .Add(n.Height).Add(n.Cx).Add(n.Cy).Add(n.C2x).Add(n.C2y)
                 .Add(n.Fixed).Add(n.FixedX).Add(n.FixedY).Add(n.HideBehindBus)
                 .Add(n.Connector).Add(n.Ticks).Add((int)n.Arrows).Add(n.HeadSize).Add(n.Tail)
                 .Add(n.StartCap).Add(n.EndCap).Add(n.StartHead).Add(n.EndHead)
                 .Add((int)n.Axis).Add(n.BraceDepth).Add(n.FlipSide).Add(n.Bold).Add(n.Italic);
                if (n.Kind is Tool.Marker or Tool.Break)
                    s.Add(n.A.Time)
                     .Add(n.Scope == null ? -1 : d.Rows.FindIndex(r => r.Id == n.Scope));
                if (!n.Fixed)
                    s.Add(n.A.When(d)).Add(n.A.Top(d));
                s.Add(n.B.When(d)).Add(n.B.Top(d));
            }
            return s.Finish();
        }

        sealed class Builder
        {
            ulong a;
            ulong b;
            public Builder()
            {
                a = 14695981039346656037UL;
                b = 0x9E3779B97F4A7C15UL;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Builder Add(ulong value)
            {
                a = (a ^ value) * 0x100000001B3UL;
                b = (b ^ (value + 0x9E3779B97F4A7C15UL + (a >> 29))) * 0xFF51AFD7ED558CCDUL;
                b = (b << 17) | (b >> 47);
                return this;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Builder Add(int value) => Add((ulong)(uint)value);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Builder Add(bool value) => Add(value ? 1UL : 0UL);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Builder Add(bool? value)
            {
                if (value is bool b) { Add(1UL); return Add(b); }
                return Add(0UL);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Builder Add(float value) => Add((ulong)BitConverter.SingleToUInt32Bits(value));
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Builder Add(float? value)
            {
                if (value is float f) { Add(1UL); return Add(f); }
                return Add(0UL);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Builder Add(decimal value)
            {
                Span<int> bits = stackalloc int[4];
                decimal.GetBits(value, bits);
                for (int i = 0; i < bits.Length; i++) Add(bits[i]);
                return this;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Builder Add(string? value)
            {
                if (value == null) return Add(0xFFFFFFFFUL);
                Add((ulong)value.Length);
                foreach (char ch in value) Add((ulong)ch);
                return this;
            }
            public GeoSig Finish() => new(a, b);
        }
    }
}

internal sealed partial class Frame(SKCanvas c, Diagram d, Viewport v, float width, float height,
    bool dark, Pick pick, bool exporting = false, float extraLeft = 0, SKPoint? pointer = null) : IDisposable
{
    float Ruler => d.PlotTop;
    internal static readonly SKTypeface Face = Chinese();

    // Windows always ships Microsoft YaHei. On a trimmed image where it is missing the
    // default face would draw tofu boxes, so fall back to any face that can render Chinese.
    static SKTypeface Chinese()
    {
        var yah = SKTypeface.FromFamilyName("Microsoft YaHei");
        using (var probe = new SKFont(yah))
            if (probe.ContainsGlyphs("时序数据")) return yah;
        yah.Dispose();
        return SKFontManager.Default.MatchCharacter('数') ?? SKTypeface.Default;
    }

    readonly SKFont font = new(Face, 13) { Subpixel = true };
    readonly SKPaint ink = new() { IsAntialias = true };
    readonly SKPaint pen = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round };
    readonly SKPathEffect dash = SKPathEffect.CreateDash([5, 4], 0);

    readonly SKColor paper = Color(d.Colors(dark).Background, dark ? new(16, 24, 39) : SKColors.White);
    readonly SKColor ruler = dark ? new(24, 35, 54) : new(247, 249, 252);
    readonly SKColor wire = Color(d.Colors(dark).Wave, dark ? new(227, 235, 250) : new(34, 47, 65));
    readonly SKColor muted = Color(d.Colors(dark).Text, dark ? new(171, 186, 210) : new(94, 111, 135));
    readonly SKColor grid = Color(d.Colors(dark).Grid, dark ? new(32, 44, 63) : new(239, 242, 247));
    readonly SKColor major = Color(d.Colors(dark).Grid, dark ? new(49, 65, 88) : new(218, 225, 236));
    readonly SKColor active = Color(d.Colors(dark).Selection, dark ? new(122, 181, 255) : new(36, 94, 219));
    readonly SKColor accent = Color(d.Colors(dark).Accent, dark ? new(75, 207, 197) : new(0, 118, 119));

    float X(decimal t) => v.X(d, t);
    float EndX => X(d.Duration);
    float Half => d.Height / 2;
    float BaseY => Ruler - v.ScrollY;

    public void Dispose()
    {
        font.Dispose();
        ink.Dispose();
        pen.Dispose();
        dash.Dispose();
    }

    SKPaint Fill(SKColor color)
    {
        ink.Color = color;
        return ink;
    }

    SKPaint Stroke(SKColor color, float size, bool dashed = false)
    {
        pen.Color = color;
        pen.StrokeWidth = size;
        pen.PathEffect = dashed ? dash : null;
        return pen;
    }

    void Line(float x1, float y1, float x2, float y2, SKColor color, float size = 1, bool dashed = false)
        => c.DrawLine(x1, y1, x2, y2, Stroke(color, size, dashed));

    static SKColor Color(string hex, SKColor fallback,
        [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(hex))] string field = "color")
        => ColorParser.Parse(hex, fallback, field);

    void Text(string text, float x, float y, SKColor color, float size, SKTextAlign align = SKTextAlign.Center,
        float available = float.PositiveInfinity, bool bold = false, bool italic = false)
    {
        if (text.Length == 0 || available < 3) return;
        font.Size = size;
        if (float.IsFinite(available) && RichText.Width(text, font) > available)
        {
            var count = font.BreakText(text, available - font.MeasureText("…"));
            if (count < 1) return;
            text = text[..(int)count] + "…";
        }
        RichText.Draw(c, text, x, y + size * .35f, align, font, Fill(color), bold, italic);
    }

    public void Draw()
    {
        c.Save();
        c.Translate(extraLeft, 0);
        c.ClipRect(new(-extraLeft, 0, width, height));
        c.DrawRect(-extraLeft, 0, width+extraLeft, height, Fill(paper));
        if (d.ShowAxis && !d.AxisMatchesPaper)
            c.DrawRect(-extraLeft, d.HeaderHeight, width + extraLeft, Viewport.Ruler, Fill(ruler));
        if (!d.NameMatchesPaper && !exporting) c.DrawRect(0, Ruler, d.NameWidth, height - Ruler, Fill(ruler));
        Axis();
        DrawPointer();
        // Keep the scrolling name column, row highlights and voltage labels below
        // the fixed ruler. Annotations can still extend up into the title area.
        c.Save();
        c.ClipRect(new(-extraLeft, Ruler, width, height));
        int first = Math.Max(0, (int)(v.ScrollY / d.Pitch));
        for (int i = first; i < d.Rows.Count && BaseY + i * d.Pitch < height; i++)
        {
            var row = d.Rows[i];
            float y = v.Y(d, i);
            var color = VisibleColor(Color(row.Color, wire));
            float top = y - d.Pitch / 2;
            if (row.Id == pick.RowId)
            {
                if (pick.Part == Part.Row)
                    c.DrawRect(d.NameWidth, top, width - d.NameWidth, d.Pitch, Fill(active.WithAlpha((byte)(dark ? 24 : 14))));
                c.DrawRect(0, top, d.NameWidth, d.Pitch, Fill(active.WithAlpha((byte)(dark ? 42 : 26))));
                c.DrawRect(0, top, 3, d.Pitch, Fill(active));
            }
            else if (pointer is SKPoint p && p.Y >= Ruler && p.Y >= top && p.Y < top + d.Pitch)
                c.DrawRect(0, top, d.NameWidth, d.Pitch, Fill(active.WithAlpha(14)));
            float bottom = top + d.Pitch - .5f;
            if (d.RowLines) Line(d.NameWidth, bottom, Math.Min(width, EndX), bottom, major);
            if (row.NameLine ?? d.RowLines) Line(-extraLeft, bottom, d.NameWidth, bottom, major);
            DrawName(row, y, color);
            if (row.Kind != RowKind.Separator) References(row, y, color);
            c.Save();
            c.ClipRect(new(d.NameWidth, Ruler, Math.Min(width, EndX + d.Stroke), height));
            if (row.Kind == RowKind.Clock) Clock(row, y, color);
            else if (row.Kind == RowKind.Separator)
            {
                if (row.SeparatorLine) Line(d.NameWidth, y, EndX, y, row.Color == "" ? muted : color, d.Stroke, row.Dashed);
            }
            else Signal(row, y, color);
            c.Restore();
        }

        Line(d.NameWidth - .5f, Ruler, d.NameWidth - .5f, height, major);
        c.Restore();
        // Notes may reach above the ruler into the header strip, so only the name column
        // is cut off here and never the top of the plot.
        c.Save();
        c.ClipRect(new(d.NameWidth, 0, width, height));
        foreach (var note in d.Notes)
        {
            if (note.Fixed) continue;
            if (note.Kind is Tool.Marker or Tool.Break && note.Text.Length == 0 &&
                (X(note.A.Time) < d.NameWidth - 12 || X(note.A.Time) > width + 12)) continue;
            DrawNote(note);
        }
        if (d.Crop > 0 && !exporting)
        {
            var stop = X(d.Crop);
            c.DrawRect(stop, Ruler, Math.Max(0, width - stop), height - Ruler, Fill(muted.WithAlpha(25)));
            Line(stop, Ruler, stop, height, active, 1.25f, true);
        }
        c.Restore();
        foreach (var note in d.Notes) if (note.Fixed) DrawNote(note);
        c.Restore();
    }

    static readonly SKPath clockGlyph = SKPath.ParseSvgPathData("M0 4 H3 V-4 H8 V4 H13 V-4 H16")!;
    static readonly SKPath analogGlyph = SKPath.ParseSvgPathData("M0 0 C2 -6 6 -6 8 0 S14 6 16 0")!;
    static readonly SKPath signalGlyph = SKPath.ParseSvgPathData("M0 4 H4 V-4 H12 V4 H16")!;
    static readonly SKPath busGlyph = SKPath.ParseSvgPathData("M0 -4 H5 L11 4 H16 M0 4 H5 L11 -4 H16")!;

    bool DarkPreview => dark && !exporting && d.DarkColors.Background == "";

    static float Brightness(SKColor color) => color.Red * .21f + color.Green * .72f + color.Blue * .07f;

    // Many diagrams use saturated dark strokes designed for white paper. Mix in
    // only enough white for the default dark canvas, keeping hue and alpha intact.
    SKColor VisibleColor(SKColor trace, float minimum = 168)
    {
        if (!DarkPreview) return trace;
        float luma = Brightness(trace);
        if (luma >= minimum) return trace;
        float tint = (minimum - luma) / (255 - luma);
        byte Lift(byte channel) => (byte)MathF.Round(channel + (255 - channel) * tint);
        return new SKColor(Lift(trace.Red), Lift(trace.Green), Lift(trace.Blue), trace.Alpha);
    }

    void DrawName(Row row, float y, SKColor trace)
    {
        var color = VisibleColor(Color(row.NameColor, Color(d.Colors(dark).Text, trace)), 184);
        var names = row.Name.Replace("\r", "").Split('\n');
        float left = 7 - extraLeft, right = d.NameWidth - 12 - (row.Markers.Count > 0 ? 38 : 0);
        var align = row.NameAlign switch { "left" => SKTextAlign.Left, "center" => SKTextAlign.Center, _ => SKTextAlign.Right };
        float x = align switch { SKTextAlign.Left => left, SKTextAlign.Center => (left + right) / 2, _ => right };
        float size = Math.Min(d.NameSizeOf(row), d.Pitch / (1.16f * names.Length));
        float top = y - size * .58f * (names.Length - 1);
        // A short right-aligned name leaves room for the same symbols as the toolbar.
        // Never shorten or move a label to fit decoration.
        if (!exporting && row.Kind != RowKind.Separator && align == SKTextAlign.Right && right >= 35 && d.Pitch >= 16)
        {
            font.Size = size;
            if (names.All(s => RichText.Width(s, font) <= right - 35))
            {
                var glyph = row.Kind switch
                {
                    RowKind.Bus => busGlyph,
                    RowKind.Signal => signalGlyph,
                    _ => row.Wave == ClockWave.Square ? clockGlyph : analogGlyph
                };
                c.Save();
                c.Translate(11, y);
                var glyphColor = row.Color != "" ? trace : row.Id == pick.RowId ? active : muted;
                c.DrawPath(glyph, Stroke(glyphColor, 1.5f));
                c.Restore();
            }
        }
        for (int j = 0; j < names.Length; j++)
            Text(names[j], x, top + j * size * 1.16f, color, size, align, right - left, row.Bold ?? d.NameBold);
    }

    void DrawPointer()
    {
        if (pointer is not SKPoint p || p.X < d.NameWidth || p.X > EndX || p.Y < Ruler || d.Rows.Count == 0) return;
        float x = X(Edit.Snap(d, v.Time(d, p.X)));
        if (x < d.NameWidth || x > width) return;
        float bottom = Math.Max(p.Y, BaseY + d.Rows.Count * d.Pitch);
        Line(x, Ruler, x, Math.Min(height, bottom), active.WithAlpha(115), 1, true);
        if (d.ShowAxis) c.DrawCircle(x, Ruler - 3, 2.75f, Fill(active));
    }

    // Use 1, 2, 5, 10, ... grid spacing as the view zooms out. A labeled
    // division always has five equally spaced increments at small scales.
    int GridStep()
    {
        int step = 1;
        while (step * v.Scale < 1 && step < d.Duration) step *= 10;
        if (step * v.Scale >= 10) return step;
        if (step * v.Scale >= 5) return step * 2;
        if (step * v.Scale >= 2) return step * 5;
        return step * 10;
    }

    void SnapTicks()
    {
        if (exporting || d.Snap <= 0 || d.Snap >= 1 || (float)d.Snap * v.Scale < 12) return;
        decimal start = decimal.Ceiling(v.Time(d, d.NameWidth) / d.Snap) * d.Snap;
        decimal end = Math.Min(d.Duration, v.Time(d, width));
        for (decimal t = start; t <= end; t += d.Snap)
        {
            if (Math.Abs((float)(t-decimal.Round(t)) * v.Scale) < 5) continue;
            float x = X(t);
            Line(x, Ruler-3, x, Ruler, muted.WithAlpha(100));
            if (d.Grid && (float)d.Snap * v.Scale >= 24)
                Line(x, Ruler, x, height, grid.WithAlpha(160));
        }
    }

    readonly record struct RulerLabel(string Text, float Center, float Width, int Priority, SKColor Color)
    {
        public float Left => Center - Width / 2;
        public float Right => Center + Width / 2;
    }

    void Axis()
    {
        if (d.ShowAxis)
        {
            if (!exporting)
            {
                string title = Lang.T("信号");
                font.Size = 12;
                if (font.MeasureText(title) + font.MeasureText(d.Unit) + 37 <= d.NameWidth)
                    Text(title, 11, d.HeaderHeight + 16, muted, 12, SKTextAlign.Left, bold:true);
                SnapTicks();
            }
            if (!exporting || !d.AxisMatchesPaper)
                Text(d.Unit, d.NameWidth - (exporting ? 12 : 16), d.HeaderHeight + 16, muted, 12, SKTextAlign.Right,
                    d.NameWidth - (exporting ? 18 : 20));
            Line(-extraLeft, Ruler - .5f, width, Ruler - .5f, major);
        }
        c.Save();
        c.ClipRect(new(d.NameWidth - 8, 0, width, height));
        int start = Math.Max(0, (int)Math.Floor(v.ScrollX / v.Scale));
        int step = GridStep();
        IEnumerable<int> Ticks()
        {
            for (int i = start - start % step; i <= d.Duration && X(i) <= width; i += step)
                if (X(i) >= d.NameWidth) yield return i;
        }
        var ticks = Ticks();
        if (step > 1 && d.ShowAxis)
        {
            // Keep a single customized or selected tick editable between coarse divisions.
            IEnumerable<int> extras = d.Labels.Keys;
            if (pick.Part == Part.Tick) extras = extras.Append(pick.Tick);
            ticks = ticks.Union(extras.Where(i => i >= 0 && i <= d.Duration && X(i) >= d.NameWidth && X(i) <= width)).Order();
        }
        List<RulerLabel> labels = [];
        var strongText = exporting || d.Colors(dark).Text != "" ? muted :
            dark ? new SKColor(220, 231, 247) : new SKColor(43, 63, 94);
        foreach (int i in ticks)
        {
            var x = X(i);
            bool strong = i % (step * 5) == 0;
            if (d.Grid && i % step == 0) Line(x, Ruler, x, height, strong ? major : grid);
            if (!d.ShowAxis) continue;
            bool selected = pick.Part == Part.Tick && pick.Tick == i;
            Line(x, Ruler - (strong || selected ? 8 : 5), x, Ruler, selected ? active : strong ? muted : major);
            bool custom = d.Labels.TryGetValue(i, out string? label);
            if (!custom && !selected && !strong && v.Scale < 22) continue;
            label ??= d.AxisLabel(i);
            if (!selected && label == "") continue;
            font.Size = d.TickSize;
            float w = RichText.Width(label, font);
            float labelX = Math.Max(x, d.NameWidth + w / 2 - 6);
            if (exporting) labelX = Math.Min(labelX, width - w / 2 - 2);
            // Reserve space for the selected tick first, then custom names, major
            // and minor numbers. This avoids overprinting long labels at low zoom.
            int priority = selected ? 3 : custom ? 2 : strong ? 1 : 0;
            var item = new RulerLabel(label, labelX, w, priority, selected ? active : strong ? strongText : muted);
            int keep = labels.Count;
            while (keep > 0 && item.Left < labels[keep-1].Right + 6 && priority > labels[keep-1].Priority) keep--;
            if (keep > 0 && item.Left < labels[keep-1].Right + 6) continue;
            labels.RemoveRange(keep, labels.Count - keep);
            labels.Add(item);
        }
        foreach (var label in labels)
        {
            if (label.Priority == 3)
                c.DrawRoundRect(label.Left - 3, d.HeaderHeight + 2, label.Width + 6, 22, 3, 3, Fill(active.WithAlpha(34)));
            Text(label.Text, label.Center, d.HeaderHeight + 13, label.Color, d.TickSize, bold: d.TickBold);
        }
        c.Restore();
    }
}
