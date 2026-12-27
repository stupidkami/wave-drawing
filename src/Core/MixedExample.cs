namespace WaveSketch;

public static class MixedExample
{
    public static Diagram Create()
    {
        var d = new Diagram
        {
            Duration = 24, Snap = .25m, Header = true, Height = 36, Gap = 34,
            NameWidth = 122, NameBold = true, Stroke = 1.75f, Margin = 24
        };
        d.Notes.Add(new Note
        {
            Kind = Tool.Text, Text = Lang.T("8 位 ADC 采样与读出"), Fixed = true,
            FixedX = 14, FixedY = 20, Size = 16, Bold = true
        });

        Row Trace(RowKind kind, string name, string color)
        {
            var row = Edit.Add(d, kind);
            row.Name = name;
            row.Color = color;
            return row;
        }

        var input = Trace(RowKind.Clock, "V_{IN}", "#07877F");
        input.Wave = ClockWave.Sine;
        input.Period = 24;
        input.Phase = -15;
        input.Differential = true;
        input.TopRail = "3.3 V";
        input.BottomRail = "0 V";
        input.Markers.Add(new VoltageMarker { Label = "1.65 V", Style = VoltageStyle.Dot });
        d.AddMarkers(1, 19, 6, stroke: 1, color: "#8799B0", scope: input.Id);

        var clock = Trace(RowKind.Clock, "CLK", "#306CDD");
        clock.Phase = 180;
        clock.RiseArrow = false;

        var start = Trace(RowKind.Clock, "CONVST", "#7960CB");
        start.Period = 6;
        start.Phase = 60;
        start.Duty = 25;
        start.Effect = new EdgeStyle { Kind = EdgeEffect.SCurve, Width = .36m };
        start.RiseArrow = false;
        start.OverrideAt(1, false).Effect = new EdgeStyle
        {
            Kind = EdgeEffect.SCurveRing, Width = 1.2m, Amplitude = 17, Cycles = 2
        };

        var busy = Trace(RowKind.Signal, "BUSY", "#C06728");
        busy.Effect = new EdgeStyle { Kind = EdgeEffect.SCurve, Width = .5m };
        var ready = Trace(RowKind.Signal, "DRDY", "#108568");
        var data = Trace(RowKind.Bus, "D[7:0]", "#7854BB");
        data.Initial.Value = Level.Z;
        data.Initial.Text = "Z";
        data.Initial.Hatch = true;
        data.Initial.FillOpacity = 15;

        // Unipolar 8-bit samples at 30°, 120°, 210° and 300°, rounded to the
        // nearest code. The word becomes valid 2 ns after the CONVST edge.
        string[] codes = ["0xBF", "0xEE", "0x40", "0x11"];
        for (int i = 0; i < codes.Length; ++i)
        {
            int sample = 1 + 6 * i;
            Edit.Draw(d, busy, sample + .25m, Level.High);
            Edit.Draw(d, busy, sample + 2, Level.Low);
            Edit.Draw(d, ready, sample + 2.5m, Level.High);
            Edit.Draw(d, ready, sample + 4.5m, Level.Low);
            var word = Edit.Draw(d, data, sample + 2, Level.HL)!;
            word.Text = codes[i];
            word.TextStyle.Bold = true;
            word.Fill = data.Color;
            word.FillOpacity = 9;
        }

        var read = Trace(RowKind.Clock, "RD_CLK", "#2672C4");
        read.Period = 6;
        read.Phase = 300;
        read.Duty = 20;
        d.Notes.Add(new Note
        {
            Kind = Tool.Setup, Height = 0, Color = "#BC6523",
            A = new Anchor { RowId = data.Id, EdgeId = data.Edges[1].Id },
            B = new Anchor { RowId = read.Id, Cycle = 1 }
        });
        d.Notes.Add(new Note
        {
            Kind = Tool.Hold, Height = 0, Color = "#087F83",
            A = new Anchor { RowId = read.Id, Cycle = 2 },
            B = new Anchor { RowId = data.Id, EdgeId = data.Edges[3].Id }
        });
        return d;
    }
}
