using SkiaSharp;

namespace WaveSketch;

internal sealed partial class Frame
{
    void References(Row row, float y, SKColor color)
    {
        float size = row.RailSize > 0 ? row.RailSize : Math.Clamp(d.Gap / 2 - 1, 8, 12);
        float offset = Half + size * .58f + 1;
        var railText = VisibleColor(color, 188);
        Text(row.TopRail, d.NameWidth + 5, y - offset, railText, size, SKTextAlign.Left);
        Text(row.BottomRail, d.NameWidth + 5, y + offset, railText, size, SKTextAlign.Left);
        if (DarkPreview && row.Markers.Count > 0 && d.NameWidth >= 66)
        {
            float divider = d.NameWidth - 42.5f;
            Line(divider, y - Half, divider, y + Half, muted.WithAlpha(80));
        }
        foreach (var mark in row.Markers)
        {
            float pos = y + Half - d.Height * mark.Level / 100;
            Text(mark.Label, d.NameWidth-4, pos, VisibleColor(muted, 202), 10, SKTextAlign.Right, 35);
            var line = Stroke(color.WithAlpha(130), 1, mark.Style == VoltageStyle.Dash);
            if (mark.Style == VoltageStyle.Dot)
            {
                using var dots = SKPathEffect.CreateDash([1, 3], 0);
                line.PathEffect = dots;
                c.DrawLine(d.NameWidth, pos, Math.Min(width, EndX), pos, line);
                line.PathEffect = null;
            }
            else c.DrawLine(d.NameWidth, pos, Math.Min(width, EndX), pos, line);
        }
    }

    // Derive each noise sample from its position on the timeline so repainting or
    // scrolling never changes the trace.
    static float Sample(uint seed, long index)
    {
        uint x = (uint)index ^ seed;
        x = (x ^ x >> 16) * 0x7feb352du;
        x = (x ^ x >> 15) * 0x846ca68bu;
        return ((x ^ x >> 16) & 0xffff) / 32767.5f - 1;
    }

    void Rail(Row row, float l, float r, float y, SKColor color, bool dashed, float noise,
              EdgeStyle style, float transition, float delta)
    {
        bool sustain = style.Sustain && transition > 0 && delta != 0 &&
            style.Kind is EdgeEffect.Ringing or EdgeEffect.SCurveRing;
        if (noise == 0 && !sustain)
        {
            Line(l,y,r,y,color,d.Stroke,dashed);
            return;
        }
        float left = Math.Max(l, d.NameWidth-10);
        float right = Math.Min(r, width+10);
        if (left >= right) return;

        float wave = sustain ? transition * .7f / style.Cycles : 1;
        float step = noise > 0 ? Math.Max(.75f, 11f - row.Roughness) : 10;
        if (sustain) step = Math.Min(step, Math.Max(.5f, wave/10));
        uint seed = (uint)row.Id.GetHashCode();
        float SampleY(float x,long i)
        {
            float value = y + noise * Sample(seed,i);
            if (sustain)
                value += delta * (style.Amplitude / 100) * MathF.Sin((style.Cycles + (x-l)/wave) * MathF.Tau);
            return value;
        }
        using var b = new SKPathBuilder();
        long start = (long)Math.Floor((left-l)/step);
        b.MoveTo(left,left==l ? y : SampleY(left,start));
        int count = (int)Math.Ceiling((right-left)/step)+1;
        for (int i=1; i<=count; i++)
        {
            float x = l + (start+i)*step;
            if (x >= right) break;
            b.LineTo(x,SampleY(x,start+i));
        }
        b.LineTo(right,y);
        using var path = b.Detach();
        c.DrawPath(path,Stroke(color,d.Stroke,dashed));
    }

    void AnalogClock(Row row, float y, SKColor color, float period, bool dashed)
    {
        double cycles = (double)(v.Time(d,d.NameWidth)/row.Period - row.Phase/360m);
        double begin = d.NameWidth - (cycles-Math.Floor(cycles))*period;
        float end = Math.Min(EndX,width);
        double cap = 1 - row.Clip / 100d;
        float amplitude = row.Invert ? Half : -Half;
        double spacing = row.Noise > 0 ? Math.Max(1,11-row.Roughness) : 2;
        double samples = Math.Max(16, Math.Ceiling(period/(2*spacing))*2);
        uint seed = (uint)row.Id.GetHashCode();
        using var b = new SKPathBuilder();
        bool begun = false;
        for (double x0 = begin; x0 <= end; x0 += period)
        {
            long first = (long)Math.Max(0,Math.Floor((d.NameWidth-x0)*samples/period)-1);
            long last = (long)Math.Min(samples,Math.Ceiling((end-x0)*samples/period)+1);
            for (long i=first; i<=last; i++)
            {
                double u = i/samples;
                double raw = row.Wave switch
                {
                    ClockWave.Triangle => 1 - 4 * Math.Abs(u - .25 - Math.Floor(u + .25)),
                    ClockWave.Sawtooth => 2*u - 1,
                    _ => Math.Sin(u * Math.Tau)
                };
                float yy = y + amplitude * (float)Math.Clamp(raw/cap,-1,1);
                float x = (float)(x0+period*u);
                if (row.Noise > 0) yy += row.Noise * Sample(seed, (long)((x + v.ScrollX)/spacing));
                if (begun) b.LineTo(x,yy); else b.MoveTo(x,yy);
                begun = true;
            }
        }
        using var path = b.Detach();
        c.DrawPath(path,Stroke(color,d.Stroke,dashed));
    }

    void Shading(float x, float h, float a, float b, SKColor color, ShadeStyle shade)
    {
        if (shade == ShadeStyle.None) return;
        float top = Math.Min(a,b), bottom = Math.Max(a,b);
        if (shade == ShadeStyle.Solid)
        {
            c.DrawRect(x-h,top,2*h,bottom-top,Fill(color.WithAlpha(38)));
            return;
        }
        c.Save();
        c.ClipRect(new SKRect(x-h,top,x+h,bottom));
        float len=bottom-top;
        float left=Math.Max(x-h-len,d.NameWidth-len);
        float right=Math.Min(width,x+h);
        for (float sx=left; sx<right; sx+=5)
            Line(sx,bottom,sx+len,top,color.WithAlpha(118),.8f);
        c.Restore();
    }

    // Keep all transition shapes as native polylines in the vector exports.
    void TransitionPath(EdgeStyle s, float x, float h, float a, float b, SKColor color, bool dashed)
    {
        if (s.Kind is EdgeEffect.Plain or EdgeEffect.Ramp or EdgeEffect.Uncertain || h<.5f)
        {
            Line(x-h,a,x+h,b,color,d.Stroke,dashed);
            return;
        }
        using var builder = new SKPathBuilder();
        float left=x-h, delta = b-a;
        builder.MoveTo(left,a);
        if (s.Kind == EdgeEffect.Staircase)
        {
            for (int i=0;i<s.Steps;i++)
            {
                float xx = left+2*h*(i+.5f)/s.Steps;
                builder.LineTo(xx,a+delta*i/s.Steps);
                builder.LineTo(xx,a+delta*(i+1)/s.Steps);
            }
        }
        else
        {
            bool ringing = s.Kind is EdgeEffect.Ringing or EdgeEffect.SCurveRing;
            int count = Math.Clamp((int)(h*2), 20, 180);
            if (ringing) count = Math.Max(count, (int)MathF.Ceiling(s.Cycles*16));
            float S(float t) => (1 + MathF.Tanh(s.Sharpness*(t-.5f)) / MathF.Tanh(s.Sharpness*.5f)) / 2;
            for (int i=1;i<count;i++)
            {
                float t = (float)i/count;
                float progress;
                if (s.Kind == EdgeEffect.Rc)
                    progress = (1-MathF.Exp(-t*s.Sharpness))/(1-MathF.Exp(-s.Sharpness));
                else if (!ringing) progress = S(t);
                else if (t < .3f) progress = s.Kind == EdgeEffect.SCurveRing ? S(t/.3f) : t/.3f;
                else
                {
                    float u=(t-.3f)/.7f;
                    float envelope = s.Sustain ? 1 : MathF.Exp(-u*s.Decay);
                    progress=1+(s.Amplitude/100)*envelope*MathF.Sin(MathF.Tau*s.Cycles*u);
                }
                builder.LineTo(left+t*2*h,a+delta*progress);
            }
        }
        builder.LineTo(x+h,b);
        using var path=builder.Detach();
        c.DrawPath(path,Stroke(color,d.Stroke,dashed));
    }
}
