using System.IO;
using SkiaSharp;
using WaveSketch;

partial class DesktopTests
{
    static void MixedSignals()
    {
        AnalogRendering();
        ScriptRendering();

        const string file = "artifacts/混合信号.wsketch";
        Projects.Save(MixedExample.Create(), file);
        w.Replace(Projects.Load(file), null);
        Frame();
        w.Run("fit");
        w.Down(X(3), Y(0));
        w.Up();
        Check(w.pick.Part == Part.Row && w.pick.RowId == D.Rows[0].Id, "10 analog trace selects clock properties");
        Pic("mixed");
        w.ApplyTheme(true, false);
        w.Refresh();
        Pic("mixed-dark");
        w.ApplyTheme(false, false);
        w.Refresh();
        Exporter.Write(D, "artifacts/混合信号.svg");
        var svg = File.ReadAllText("artifacts/混合信号.svg");
        Check(svg.Contains("<path") && !svg.Contains("<image") && svg.Contains("0xBF") &&
            svg.Contains("IN") && !svg.Contains("_{") && svg.Contains("1.65 V"), "10 mixed diagram exports as vectors and formatted labels");

        w.Down(X(7), Y(2));
        w.Up();
        Check(w.pick is { Part: Part.ClockEdge, Cycle: 1, Falling: false }, "10 select individual clock transition");
        var handle = EffectHandle.At(D, w.view, w.pick)!.Value;
        w.Down(handle.X, handle.Y);
        w.MovePointer(X(7.25m), handle.Y);
        w.Up();
        Check(Math.Abs(D.Rows[2].ClockAt(1, false)!.Effect!.Width - .5m) < .00001m &&
            D.Rows[2].Effect.Width == .36m, "10 drag changes only the chosen clock edge");
        w.Run("undo");
        Check(D.Rows[2].ClockAt(1, false)?.Effect?.Width == 1.2m, "10 undo clock edge width");

        var before = D.Notes.Count;
        w.Run("Marker");
        w.Down(X(13), Y(1));
        w.Up();
        Check(w.pick.Part == Part.Note && D.Notes.Count == before &&
            D.Notes.Single(n => n.Id == w.pick.Id).A.Time == 13, "10 adding duplicate marker selects original");
        w.Down(X(13), Y(0));
        w.MovePointer(X(19), Y(0));
        w.Up();
        Check(D.Notes.Count(n => n.Kind == Tool.Marker && n.A.Time == 13) == 1 &&
            D.Notes.Count(n => n.Kind == Tool.Marker && n.A.Time == 19) == 1, "10 marker drag cannot create a duplicate");
    }

    static void AnalogRendering()
    {
        var d = new Diagram { Duration = 4, Height = 40, Gap = 20, Stroke = 2, Margin = 0, Grid = false };
        var row = Edit.Add(d, RowKind.Clock);
        row.Period = 4;
        row.Color = "#285AC0";
        var v = new Viewport();
        // Sample a known point on the exported trace, independently of the drawing code.
        bool InkAt(decimal time, int offset)
        {
            using var bmp = SKBitmap.Decode(Exporter.Png(d, 1));
            int x = (int)v.X(d, time), y = (int)v.Y(d, 0) + offset;
            for (int j = y - 1; j <= y + 1; ++j)
                if (bmp.GetPixel(x, j).Red < 190) return true;
            return false;
        }
        row.Wave = ClockWave.Sine;
        Check(InkAt(.5m, -14) && InkAt(3, 20), "10 sine amplitude and negative peak");
        row.Clip = 50;
        Check(InkAt(.5m, -20), "10 clipped sine reaches upper rail");
        row.Clip = 0;
        row.Wave = ClockWave.Triangle;
        Check(InkAt(.5m, -10) && InkAt(2, 0), "10 triangle slope and zero crossing");
        row.Wave = ClockWave.Sawtooth;
        Check(InkAt(1, 10) && InkAt(3, -10), "10 sawtooth slope");
        row.Differential = true;
        row.DifferentialDashed = false;
        Check(InkAt(1, -10) && InkAt(1, 10), "10 differential trace mirrored around midpoint");
        row.Noise = 2;
        Check(Exporter.Png(d, 1).SequenceEqual(Exporter.Png(d, 1)), "10 noise is stable across redraws");

        d.Rows.Clear();
        var signal = Edit.Add(d, RowKind.Signal);
        Edit.Draw(d, signal, 2, Level.High);
        var profiles = Enum.GetValues<EdgeEffect>();
        var traces = new HashSet<string>();
        foreach (var kind in profiles)
        {
            signal.Effect = new EdgeStyle { Kind = kind, Width = 1.5m };
            traces.Add(Convert.ToBase64String(Exporter.Png(d, 1)));
        }
        Check(traces.Count == profiles.Length, "10 every edge effect has a distinct rendered profile");
    }

    static void ScriptRendering()
    {
        using var face = SKTypeface.FromFamilyName("Segoe UI");
        using var font = new SKFont(face, 24);
        using var ink = new SKPaint { Color = SKColors.Black };
        int FirstInk(string label)
        {
            using var bitmap = new SKBitmap(120, 64);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            RichText.Draw(canvas, label, 4, 36, SKTextAlign.Left, font, ink, true, true);
            for (int y = 0; y < bitmap.Height; ++y)
                for (int x = 0; x < bitmap.Width; ++x)
                    if (bitmap.GetPixel(x, y).Red < 128) return y;
            throw new Exception("No text rendered for " + label);
        }
        Check(FirstInk("^{2}") < FirstInk("2") && FirstInk("2") < FirstInk("_{2}"), "10 superscript and subscript baselines");
        Check(RichText.Width("V_{IN}^{2}", font) < RichText.Width("VIN2", font) &&
            font.Size == 24 && !font.Embolden && font.SkewX == 0, "10 script runs restore original font");
    }
}
