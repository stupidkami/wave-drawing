using SkiaSharp;
using System.Text.RegularExpressions;

namespace WaveSketch;

public static partial class RichText
{
    [GeneratedRegex(@"([_^])\{([^{}]+)\}")]
    private static partial Regex Scripts();

    private static IEnumerable<(string Text, float Rise)> Runs(string text)
    {
        int at = 0;
        foreach (Match m in Scripts().Matches(text))
        {
            if (m.Index > at) yield return (text[at..m.Index], 0);
            yield return (m.Groups[2].Value, m.Groups[1].Value=="^" ? -.44f : .22f);
            at = m.Index + m.Length;
        }
        if (at < text.Length) yield return (text[at..], 0);
    }

    private static bool HasScript(string text) => text.Contains("_{") || text.Contains("^{");

    public static float Width(string text, SKFont font)
    {
        if (!HasScript(text)) return font.MeasureText(text);
        float size = font.Size, result = 0;
        foreach (var run in Runs(text))
        {
            font.Size = run.Rise == 0 ? size : size * .72f;
            result += font.MeasureText(run.Text);
        }
        font.Size = size;
        return result;
    }

    public static void Draw(SKCanvas c, string text, float x, float baseline, SKTextAlign align,
        SKFont font, SKPaint paint, bool bold=false, bool italic=false)
    {
        var (wasBold, skew, size) = (font.Embolden, font.SkewX, font.Size);
        font.Embolden = wasBold || bold;
        font.SkewX = italic ? -.2f : skew;
        if (!HasScript(text))
            c.DrawText(text,x,baseline,align,font,paint);
        else
        {
            if (align!=SKTextAlign.Left) x -= Width(text,font) * (align==SKTextAlign.Center ? .5f : 1f);
            foreach (var run in Runs(text))
            {
                font.Size = run.Rise == 0 ? size : size * .72f;
                c.DrawText(run.Text,x,baseline+run.Rise*size,SKTextAlign.Left,font,paint);
                x += font.MeasureText(run.Text);
            }
        }
        font.Size = size;
        font.Embolden = wasBold;
        font.SkewX = skew;
    }
}

internal sealed partial class Frame
{
    static SKColor SegmentFill(SKColor color,Segment s) =>
        color.WithAlpha((byte)(color.Alpha * s.FillOpacity/100));

    void Hatch(float left,float right,float y,SKColor color,Segment s)
    {
        float l=Math.Max(left,d.NameWidth), r=Math.Min(right,width);
        if(r<=l)return;
        var stripe=SegmentFill(VisibleColor(Color(s.Fill,color)),s);
        c.Save();
        c.ClipRect(new(l,y-Half,r,y+Half));
        var p=Stroke(stripe,1);
        for(float x=(float)Math.Floor((l+v.ScrollX)/7)*7-v.ScrollX-d.Height; x<=r;x+=7)
        {
            c.DrawLine(x,y+Half,x+d.Height,y-Half,p);
            if(s.CrossHatch)c.DrawLine(x,y-Half,x+d.Height,y+Half,p);
        }
        c.Restore();
    }

    void SegmentLabel(Segment seg,Row row,float l,float r,float y,SKColor color)
    {
        if (seg.Text.Length==0 || r-l<5) return;
        var style=seg.TextStyle;
        var lines=seg.Text.Replace("\r","").Split('\n');
        font.Size=Math.Min(seg.FontSize??row.FontSize,d.Height/(1.25f*lines.Length));
        var align=style.Align switch {"left"=>SKTextAlign.Left,"right"=>SKTextAlign.Right,_=>SKTextAlign.Center};
        float x=align switch{SKTextAlign.Left=>l+5,SKTextAlign.Right=>r-5,_=>(l+r)/2};
        float baseline=y+style.ShiftY+font.Size*(.35f-(lines.Length-1)*.6f);
        if(seg.Value==Level.Z)baseline-=Half*.52f;
        var caption = Color(style.Color, color);
        if (DarkPreview)
        {
            // A light, solid segment can be its own background. Keep the original
            // dark caption on it instead of treating it like the surrounding canvas.
            bool lightFill = !seg.Hatch && seg.Fill != "" &&
                Brightness(ColorParser.Parse(seg.Fill, color, "segment.fill")) * seg.FillOpacity / 100 > 140;
            caption = lightFill
                ? Color(style.Color, Color(seg.Color, Color(row.Color, new SKColor(34, 47, 65))))
                : VisibleColor(caption, 188);
        }
        c.Save();
        c.ClipRect(new(l+1,y-Half-1,r-1,y+Half+1));
        foreach(var line in lines)
        {
            RichText.Draw(c,line,x+style.ShiftX,baseline,align,font,Fill(caption),style.Bold,style.Italic);
            baseline+=font.Size*1.2f;
        }
        c.Restore();
    }
}
