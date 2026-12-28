using SkiaSharp;
namespace WaveSketch;

internal sealed partial class Frame
{
    float LevelY(Row row, Level level, float y) => level switch
    {
        Level.High => y - Half,
        Level.Low => y + Half,
        Level.WeakHigh => y + Half - d.Height * row.WeakHigh / 100,
        Level.WeakLow => y + Half - d.Height * row.WeakLow / 100,
        _ => y
    };

    void Mirror(float y)
    {
        c.Save();
        c.Translate(0,2*y);
        c.Scale(1,-1);
    }

    void Clock(Row row, float y, SKColor color)
    {
        float period = (float)row.Period * v.Scale;
        if (period < 1)
        {
            c.DrawRect(d.NameWidth, y - Half, width, d.Height, Fill(color.WithAlpha(140)));
            return;
        }
        if (row.Wave != ClockWave.Square)
        {
            AnalogClock(row,y,color,period,row.Dashed);
            if (row.Differential)
            {
                Mirror(y);
                AnalogClock(row,y,color.WithAlpha(168),period,row.DifferentialDashed);
                c.Restore();
            }
            return;
        }

        var t = v.Time(d, d.NameWidth);
        long cycle = (long)Math.Floor(t / row.Period - row.Phase / 360m);
        var hi = row.Invert ? Level.Low : Level.High;
        var lo = row.Invert ? Level.High : Level.Low;
        float stop = Math.Min(EndX, width);
        void Pulse(long i,bool fall,Level from,Level to)
        {
            float x=X(row.ClockTime(i,fall));
            long nextIndex = fall == row.Invert ? i : i+1;
            float next=X(row.ClockTime(nextIndex,!fall));
            var local = row.ClockAt(i,fall);
            var after = row.ClockAt(nextIndex,!fall);
            float h=EffectHandle.ClockHalf(row,local,v.Scale);
            float r=next-EffectHandle.ClockHalf(row,after,v.Scale);
            if (x-h > stop || next < d.NameWidth) return;
            var shape = local?.Shape ?? row.Shape;
            var effect = local?.Effect ?? row.Effect;
            var shade = local is { Color.Length: > 0 }
                ? VisibleColor(ColorParser.Parse(local.Color, color, "clockOverride.color"))
                : color;
            float delta = LevelY(row,to,y) - LevelY(row,from,y);
            bool focus = pick.Part==Part.ClockEdge && pick.RowId==row.Id && pick.Cycle==i && pick.Falling==fall;
            Rail(row,x+h,r,LevelY(row,to,y),color,row.Dashed,row.Noise,effect,2*h,delta);
            Edge(row,from,to,shape,x,y,h,shade,row.Dashed,effect,local?.Arrow);
            if (row.Differential)
            {
                Mirror(y);
                var differential = color.WithAlpha(168);
                Rail(row,x+h,r,LevelY(row,to,y),differential,row.DifferentialDashed,row.Noise,effect,2*h,delta);
                Edge(row,from,to,shape,x,y,h,shade.WithAlpha(168),row.DifferentialDashed,effect,false,true);
                c.Restore();
            }
            if(focus) Dot(x,y);
        }
        for (; X(row.ClockTime(cycle,row.Invert)) <= stop+period; cycle++)
        {
            Pulse(cycle,row.Invert,lo,hi);
            Pulse(cycle,!row.Invert,hi,lo);
        }
    }

    void Dot(float x,float y)
    {
        c.DrawCircle(x, y, 6, Fill(paper));
        c.DrawCircle(x, y, 4.5f, Fill(active));
    }

    void Signal(Row row, float y, SKColor color)
    {
        var edges = row.Edges;
        int count = edges.Count;
        Segment At(int i) => i < 0 ? row.Initial : edges[i];
        float Boundary(int i) => i == count ? EndX : X(At(i).Time);
        float Offset(int i) => i<0 || i==count ? 0 : EffectHandle.HalfWidth(row,i,d.Duration,v.Scale);

        // Start just before the visible area to include partially visible transitions.
        int start = 0, end = count;
        var leftTime = v.Time(d, d.NameWidth);
        while (start < end)
        {
            int mid = (start + end) / 2;
            if (edges[mid].Time < leftTime) start = mid + 1;
            else end = mid;
        }
        for (int i = start - 1; i < count; i++)
        {
            var seg = At(i);
            float x = Boundary(i);
            float half = Offset(i);
            if (x - half > width) break;
            float l = x + half, r = Boundary(i+1) - Offset(i+1);
            bool chosen = pick.Id == seg.Id && pick.Part == Part.Segment;
            var lineColor = seg.Color == "" ? color
                : VisibleColor(ColorParser.Parse(seg.Color, color, "segment.color"));
            bool dashed = seg.Dashed ?? row.Dashed;
            if (seg.Hatch) Hatch(l,r,y,lineColor,seg);
            else if (seg.Fill != "")
                c.DrawRect(l,y-Half,r-l,d.Height,Fill(SegmentFill(ColorParser.Parse(seg.Fill, lineColor, "segment.fill"),seg)));
            else if (row.Kind == RowKind.Signal && seg.Value == Level.HL)
                c.DrawRect(l,y-Half,r-l,d.Height,Fill(lineColor.WithAlpha(44)));
            if (chosen)
            {
                // Keep the segment's own stroke and text visible while editing their colors.
                float inset = Math.Min(4, d.Gap / 2);
                c.DrawRect(l,y-Half-inset,r-l,d.Height+2*inset,Fill(active.WithAlpha(28)));
                Line(l, y+Half+inset, r, y+Half+inset, active, 2);
            }

            float rail = LevelY(row,seg.Value,y);
            var before = i<0 ? seg.Value : At(i-1).Value;
            var effect=seg.Effect ?? row.Effect;
            float noise=seg.Noise ?? row.Noise;
            bool focus = pick.Id == seg.Id && pick.Part == Part.Edge;
            void Trace(SKColor ink,bool dash,bool mirror)
            {
                if (seg.Value==Level.HL)
                {
                    Rail(row,l,r,y-Half,ink,dash,noise,effect,2*half,-d.Height);
                    Rail(row,l,r,y+Half,ink,dash,noise,effect,2*half,d.Height);
                }
                else Rail(row,l,r,rail,ink,seg.Value==Level.Z || dash,noise,effect,2*half,rail-LevelY(row,before,y));
                if (i<0) return;
                if (seg.Glitch)
                {
                    Line(x-half,rail,x,2*y-rail,ink,d.Stroke,dash);
                    Line(x,2*y-rail,l,rail,ink,d.Stroke,dash);
                }
                else Edge(row,before,seg.Value,seg.Shape ?? row.Shape,x,y,half,ink,dash,effect,seg.Arrow,mirror);
            }
            Trace(lineColor,dashed,false);
            if (row.Differential && seg.Value!=Level.HL)
            {
                Mirror(y);
                Trace(lineColor.WithAlpha(168),row.DifferentialDashed,true);
                c.Restore();
            }
            if(seg.Text!="") SegmentLabel(seg,row,l,r,y,lineColor);
            if(focus) Dot(x,y);
        }
    }

    void Edge(Row row, Level before, Level after, Transition shape, float x, float y, float h,
              SKColor color, bool dashed, EdgeStyle style, bool? arrow = null, bool mirror = false)
    {
        float a = LevelY(row,before,y), b = LevelY(row,after,y);
        bool rising = b < a;
        if (!mirror && (rising ? row.RiseGuide : row.FallGuide))
            Line(x,y+Half,x,height,color.WithAlpha(90),1,true);

        bool left = before == Level.HL, right = after == Level.HL;
        bool uncertain = style.Kind == EdgeEffect.Uncertain ||
            (style.Kind == EdgeEffect.Plain && shape == Transition.Uncertain);
        if (left || right)
        {
            if (style.Kind == EdgeEffect.Uncertain)
                Shading(x,h,y-Half,y+Half,color,style.Shade);
            TransitionPath(style,x,h,left ? y-Half : a,right ? y+Half : b,color,dashed);
            TransitionPath(style,x,h,left ? y+Half : a,right ? y-Half : b,color,dashed);
        }
        else
        {
            if (uncertain)
            {
                Shading(x,h,a,b,color,style.Shade);
                Line(x-h,b,x+h,a,color,d.Stroke,dashed);
            }
            TransitionPath(style,x,h,a,b,color,dashed);
        }
        if (!mirror && (arrow ?? (rising ? row.RiseArrow : row.FallArrow)) && a != b)
        {
            float mid = (a+b)/2;
            Arrowhead(new(x,mid),new(x,mid+(rising?-4:4)),color,7);
        }
    }

    void Arrowhead(SKPoint from, SKPoint tip, SKColor color, float size)
    {
        float angle = MathF.Atan2(tip.Y - from.Y, tip.X - from.X);
        float dx = MathF.Cos(angle) * size, dy = MathF.Sin(angle) * size;
        using var path = new SKPathBuilder();
        path.MoveTo(tip);
        path.LineTo(tip.X - dx - dy * .52f, tip.Y - dy + dx * .52f);
        path.LineTo(tip.X - dx + dy * .52f, tip.Y - dy - dx * .52f);
        path.Close();
        using var arrow = path.Detach();
        c.DrawPath(arrow, Fill(color));
    }
}
