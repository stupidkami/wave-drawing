using System.Diagnostics;
using System.Text.Json;
using SkiaSharp;
using WaveSketch;

internal static class HitCacheTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    internal static void Run()
    {
        CacheReuseMatchesRebuild();
        DocumentMutationsInvalidateCache();
        ZoomPanUpdatesHit();
        ReplacedDocumentReturnsCurrentNote();
        Benchmark();
    }

    static List<(float X, float Y)> Grid()
    {
        var points = new List<(float X, float Y)>();
        for (int i = 0; i < 60; i++)
            points.Add((120 + (i * 137 % 1080), 60 + (i * 71 % 600)));
        return points;
    }

    static List<(Guid? Id, string Handle)> Query(Diagram d, Viewport v, IEnumerable<(float X, float Y)> points)
    {
        var results = new List<(Guid? Id, string Handle)>();
        foreach (var (x, y) in points)
        {
            var (note, handle) = Painter.HitNote(d, v, x, y);
            results.Add((note?.Id, handle));
        }
        return results;
    }

    static void AssertParity(Diagram d, Viewport v, List<(float X, float Y)> points, string label)
    {
        Painter.HitCacheEnabled = true;
        var cached = Query(d, v, points);
        Painter.HitCacheEnabled = false;
        var fresh = Query(d, v, points);
        Painter.HitCacheEnabled = true;
        Check(cached.SequenceEqual(fresh), label);
    }

    static Diagram TestDocument(out List<(float X, float Y)> hitPoints)
    {
        var v = new Viewport { Scale = 60, ScrollX = 15, ScrollY = 8 };
        var d = new Diagram { Duration = 30, NameWidth = 100 };
        var clock = Edit.Add(d, RowKind.Clock);
        clock.Wave = ClockWave.Square;
        clock.Period = 6;
        clock.Phase = 30;
        clock.Duty = 40;
        var signal = Edit.Add(d, RowKind.Signal);
        for (int i = 1; i <= 8; i++) Edit.Draw(d, signal, i * 2, i % 2 == 0 ? Level.Low : Level.High);
        var bus = Edit.Add(d, RowKind.Bus);
        Edit.Draw(d, bus, 5, Level.Z);

        float X(decimal t) => v.X(d, t);
        float Y(float offset) => d.PlotTop - v.ScrollY + offset;
        hitPoints = [];

        for (int i = 0; i < 8; i++)
        {
            decimal t = 2 + i * 2.5m;
            float y = 30 + i * 22;
            d.Notes.Add(new Note
            {
                Kind = Tool.Text, A = new Anchor { Time = t, Y = y },
                Text = "标注" + i, Size = 12 + i % 3
            });
            hitPoints.Add((X(t) + 12, Y(y)));
        }
        for (int i = 0; i < 6; i++)
        {
            decimal t = 3 + i * 2;
            float y = 50 + i * 18;
            d.Notes.Add(new Note
            {
                Kind = Tool.Arrow, A = new Anchor { Time = t, Y = y },
                B = new Anchor { Time = t + 1.2m, Y = y + 20 }, EndHead = i % 2 == 0
            });
            hitPoints.Add(((X(t) + X(t + 1.2m)) / 2, (Y(y) + Y(y + 20)) / 2));
        }
        for (int i = 0; i < 4; i++)
        {
            decimal t = 4 + i * 3.5m;
            d.Notes.Add(new Note { Kind = Tool.Marker, A = new Anchor { Time = t, Y = 20 }, Text = "M" + i });
            hitPoints.Add((X(t), Y(100)));
        }
        for (int i = 0; i < 3; i++)
        {
            d.Notes.Add(new Note
            {
                Kind = i % 2 == 0 ? Tool.Setup : Tool.Hold,
                A = new Anchor { RowId = signal.Id, EdgeId = signal.Edges[i * 2].Id },
                B = new Anchor { RowId = bus.Id, Time = 8 + i }
            });
            float ax = X(signal.Edges[i * 2].Time), bx = X(8 + i);
            float ay = v.Y(d, 1), by = v.Y(d, 2);
            hitPoints.Add(((ax + bx) / 2, (ay + by) / 2 - 22));
        }
        d.Notes.Add(new Note
        {
            Kind = Tool.Curve,
            A = new Anchor { RowId = clock.Id, Cycle = 0, Falling = false },
            B = new Anchor { RowId = clock.Id, Cycle = 1, Falling = true },
            Cx = 0, Cy = -30, C2x = 0, C2y = 30, Text = "曲线"
        });
        d.Notes.Add(new Note
        {
            Kind = Tool.Group,
            A = new Anchor { RowId = signal.Id, Time = 2 },
            B = new Anchor { RowId = bus.Id, Time = 10 },
            Text = "组", BraceDepth = 8
        });
        // A fixed note exercises the header layer.
        d.Notes.Add(new Note { Kind = Tool.Text, Text = "固定", Fixed = true, FixedX = 12, FixedY = 14, Size = 14 });
        hitPoints.Add((30, 14));
        return d;
    }

    static void CacheReuseMatchesRebuild()
    {
        var d = TestDocument(out var hitPoints);
        var v = new Viewport { Scale = 60, ScrollX = 15, ScrollY = 8 };
        var points = new List<(float X, float Y)>(hitPoints);
        points.AddRange(Grid());

        Painter.ClearHitCache();
        Painter.ResetHitCacheStats();
        Painter.HitCacheEnabled = true;

        var first = Query(d, v, points);
        Check(first.Any(r => r.Id != null), "hit cache: test points hit annotations");
        var builds = Painter.HitCacheBuilds;
        var invalidations = Painter.HitCacheInvalidations;
        Check(builds > 0 && invalidations >= 1, "hit cache: first queries build layouts");

        var second = Query(d, v, points);
        Check(Painter.HitCacheBuilds == builds && Painter.HitCacheReuses > 0,
            "hit cache: repeated queries reuse layouts without rebuilding");
        Check(Painter.HitCacheInvalidations == invalidations,
            "hit cache: unchanged document and viewport keep the cache valid");
        Check(first.SequenceEqual(second), "hit cache: reused results match first pass");

        Painter.HitCacheEnabled = false;
        var rebuilt = Query(d, v, points);
        Painter.HitCacheEnabled = true;
        Check(first.SequenceEqual(rebuilt), "hit cache: cached results match a full rebuild");
    }

    static void DocumentMutationsInvalidateCache()
    {
        var d = TestDocument(out var hitPoints);
        var v = new Viewport { Scale = 60, ScrollX = 15, ScrollY = 8 };
        var points = new List<(float X, float Y)>(hitPoints);
        points.AddRange(Grid());
        float X(decimal t) => v.X(d, t);
        float Y(float offset) => d.PlotTop - v.ScrollY + offset;

        Painter.ClearHitCache();
        Painter.ResetHitCacheStats();
        Painter.HitCacheEnabled = true;

        var text = d.Notes.First(n => n.Kind == Tool.Text && !n.Fixed);
        var oldPoint = (X(text.A.Time) + 12, Y(text.A.Y));
        var (hitNote, hitHandle) = Painter.HitNote(d, v, oldPoint.Item1, oldPoint.Item2);
        Check(hitNote == text && hitHandle == "label", "hit cache: text label is hit before editing");

        void ExpectInvalidated(Action mutate, string label)
        {
            var beforeBuilds = Painter.HitCacheBuilds;
            var beforeInvalidations = Painter.HitCacheInvalidations;
            mutate();
            AssertParity(d, v, points, "hit cache: " + label + " invalidates and stays exact");
            Check(Painter.HitCacheInvalidations > beforeInvalidations,
                "hit cache: " + label + " changes the signature");
            Check(Painter.HitCacheBuilds > beforeBuilds,
                "hit cache: " + label + " rebuilds layouts for the new geometry");
        }

        // Moving the note must stop the old point from hitting and make the new point hit.
        text.A.Time += 2;
        Painter.HitCacheEnabled = true;
        var moved = Painter.HitNote(d, v, oldPoint.Item1, oldPoint.Item2);
        Check(moved.Note != text || moved.Handle != "label", "hit cache: old point stops hitting after move");
        var newPoint = (X(text.A.Time) + 12, Y(text.A.Y));
        var atNew = Painter.HitNote(d, v, newPoint.Item1, newPoint.Item2);
        Check(atNew.Note == text && atNew.Handle == "label", "hit cache: moved annotation hits at its new point");
        AssertParity(d, v, points, "hit cache: anchor time edit matches rebuild");

        ExpectInvalidated(() => text.Dx += 25, "label offset");
        ExpectInvalidated(() => text.Text = "更长的标注文本", "label text");
        ExpectInvalidated(() => text.Size = 19, "label size");
        ExpectInvalidated(() => text.A.Y += 9, "anchor Y");

        var arrow = d.Notes.First(n => n.Kind == Tool.Arrow);
        ExpectInvalidated(() => arrow.B.Y += 14, "arrow endpoint");
        ExpectInvalidated(() => arrow.EndHead = !arrow.EndHead, "arrow head");

        var marker = d.Notes.First(n => n.Kind == Tool.Marker);
        ExpectInvalidated(() => marker.Text = "", "marker label removed");
        ExpectInvalidated(() => marker.Scope = d.Rows[1].Id, "marker scope");
        ExpectInvalidated(() => marker.HideBehindBus = true, "marker hides behind bus");

        var curve = d.Notes.First(n => n.Kind == Tool.Curve);
        ExpectInvalidated(() => curve.Cy -= 18, "curve handle");
        ExpectInvalidated(() => curve.C2x = 12, "legacy curve handle split");
        ExpectInvalidated(() => curve.StartHead = true, "curve start head");

        var group = d.Notes.First(n => n.Kind == Tool.Group);
        ExpectInvalidated(() => group.FlipSide = !group.FlipSide, "group side");
        ExpectInvalidated(() => group.BraceDepth = 14, "group brace depth");
        ExpectInvalidated(() => group.Axis = BraceAxis.Vertical, "group axis");

        var fixedNote = d.Notes.First(n => n.Fixed);
        ExpectInvalidated(() => fixedNote.FixedX += 30, "fixed note position");

        var setup = d.Notes.First(n => n.Kind == Tool.Setup);
        ExpectInvalidated(() => setup.Auto = false, "measure label mode");
        ExpectInvalidated(() => setup.Text = "Tsu", "measure label text");
        ExpectInvalidated(() => setup.Connector = false, "measure connector");
        ExpectInvalidated(() => setup.Ticks = true, "measure ticks");
        ExpectInvalidated(() => setup.Arrows = MeasureStyle.Outside, "measure arrows");
        ExpectInvalidated(() => setup.Tail += 6, "measure tail");
        ExpectInvalidated(() => setup.HeadSize = 11, "measure head size");
        ExpectInvalidated(() => setup.EndCap = false, "measure end cap");
        ExpectInvalidated(() => setup.StartHead = false, "measure start head");

        var clock = d.Rows[0];
        ExpectInvalidated(() => clock.Phase += 90, "clock phase");
        ExpectInvalidated(() => clock.Duty = 25, "clock duty");
        ExpectInvalidated(() => clock.Period = 8, "clock period");
        ExpectInvalidated(() => clock.Invert = true, "clock invert");

        var signal = d.Rows[1];
        ExpectInvalidated(() => signal.Edges[2].Time += 0.25m, "edge time");
        ExpectInvalidated(() => { (d.Rows[1], d.Rows[2]) = (d.Rows[2], d.Rows[1]); }, "row order");
        ExpectInvalidated(() => d.Header = true, "diagram header");
        ExpectInvalidated(() => d.Height += 6, "diagram height");
        ExpectInvalidated(() => d.Gap += 4, "diagram gap");
        ExpectInvalidated(() => d.NameWidth += 20, "name column width");
        ExpectInvalidated(() => d.Unit = "ps", "diagram unit");
    }

    static void ZoomPanUpdatesHit()
    {
        var d = new Diagram { Duration = 30, NameWidth = 90 };
        var row = Edit.Add(d, RowKind.Signal);
        Edit.Draw(d, row, 10, Level.High);
        var note = new Note { Kind = Tool.Text, Text = "缩放平移", A = new Anchor { Time = 6, Y = 70 }, Size = 14 };
        d.Notes.Add(note);
        var points = Grid();
        points.Add((100, 50));
        points.Add((400, 200));

        var v = new Viewport { Scale = 60, ScrollX = 0, ScrollY = 0 };
        Painter.ClearHitCache();
        Painter.HitCacheEnabled = true;

        (float X, float Y) LabelPoint() => (v.X(d, 6) + 14, d.PlotTop - v.ScrollY + 70);
        var p0 = LabelPoint();
        var hit0 = Painter.HitNote(d, v, p0.X, p0.Y);
        Check(hit0.Note == note && hit0.Handle == "label", "hit cache: hits label at default zoom");

        foreach (float scale in new[] { 15f, 30f, 120f, 240f, 60f })
        {
            v.Scale = scale;
            var p = LabelPoint();
            var old = Painter.HitNote(d, v, p0.X, p0.Y);
            var moved = Painter.HitNote(d, v, p.X, p.Y);
            if (scale != 60f)
                Check(old.Note != note || old.Handle != "label", $"hit cache: stale point misses at scale {scale}");
            Check(moved.Note == note && moved.Handle == "label", $"hit cache: label hit at scale {scale}");
            AssertParity(d, v, points, $"hit cache: zoom {scale} matches rebuild");
        }
        v.Scale = 90;
        foreach (var (dx, dy) in new[] { (70f, 0f), (40f, 25f), (-120f, -40f), (0f, 15f) })
        {
            var before = LabelPoint();
            v.ScrollX += dx;
            v.ScrollY += dy;
            var after = LabelPoint();
            var old = Painter.HitNote(d, v, before.X, before.Y);
            var moved = Painter.HitNote(d, v, after.X, after.Y);
            Check(old.Note != note || old.Handle != "label",
                $"hit cache: old point misses after pan {dx},{dy}");
            Check(moved.Note == note && moved.Handle == "label",
                $"hit cache: label hit after pan {dx},{dy}");
            AssertParity(d, v, points, $"hit cache: pan {dx},{dy} matches rebuild");
        }
    }

    static void ReplacedDocumentReturnsCurrentNote()
    {
        var d = TestDocument(out var hitPoints);
        var v = new Viewport { Scale = 60, ScrollX = 15, ScrollY = 8 };
        Painter.ClearHitCache();
        Painter.HitCacheEnabled = true;
        var point = hitPoints[0];
        var first = Painter.HitNote(d, v, point.X, point.Y);
        Check(first.Note != null, "hit cache: first document hit");
        // Second call builds and retains the cached layouts for this document geometry.
        Painter.HitNote(d, v, point.X, point.Y);
        Check(Painter.HitCacheBuilds > 0, "hit cache: layouts cached before document clone");

        // Undo/redo and reload create new Note instances with identical geometry.
        var copy = JsonSerializer.Deserialize<Diagram>(JsonSerializer.Serialize(d))!;
        bool sameKey = copy.Notes.Count == d.Notes.Count && copy.Rows.Count == d.Rows.Count;
        Check(sameKey, "hit cache: cloned document keeps structure");
        var copied = Painter.HitNote(copy, v, point.X, point.Y);
        Check(copied.Note != null && copy.Notes.Contains(copied.Note),
            "hit cache: identical geometry returns the current document note instance");
        Check(!d.Notes.Contains(copied.Note!), "hit cache: cached layout never leaks old note instance");

        copied.Note!.A.Time += 3;
        var moved = Painter.HitNote(copy, v, point.X, point.Y);
        Check(moved.Note != copied.Note || moved.Handle == "",
            "hit cache: editing the replaced note invalidates its layout");
    }

    static void Benchmark()
    {
        var d = BuildLargeDocument(out var hitQueries);
        var v = new Viewport { Scale = 42, ScrollX = 30, ScrollY = 120 };
        var queries = new List<(float X, float Y)>(hitQueries);
        // Grid points far from any annotation exercise the full scan / miss path.
        for (int i = 0; i < 80; i++)
            queries.Add((120 + (i * 137 % 1080), 60 + (i * 71 % 600)));
        var movingViews = new List<Viewport>();
        for (int qi = 0; qi < queries.Count; qi++)
            movingViews.Add(new Viewport { Scale = 40 + qi % 9, ScrollX = 20 + qi % 50, ScrollY = 100 + qi % 40 });

        var description = $"{d.Notes.Count} notes / {d.Rows.Count} rows / {d.Rows.Sum(row => row.Edges.Count)} edges";
        // Warm up both paths so JIT and font loading are out of the measurement.
        RunQueries(d, v, queries, true, 1);
        RunQueries(d, v, queries, false, 1);
        RunMoving(d, queries, movingViews, true);
        RunMoving(d, queries, movingViews, false);

        const int rounds = 4;
        var uncached = new List<double>();
        var cached = new List<double>();
        var uncachedMoving = new List<double>();
        var cachedMoving = new List<double>();
        int hits = 0;
        for (int trial = 0; trial < 5; trial++)
        {
            uncached.Add(TimeStationary(d, v, queries, false, rounds, ref hits));
            cached.Add(TimeStationary(d, v, queries, true, rounds, ref hits));
            uncachedMoving.Add(TimeMoving(d, queries, movingViews, false));
            cachedMoving.Add(TimeMoving(d, queries, movingViews, true));
        }
        double Median(List<double> values) => values.OrderBy(x => x).ElementAt(values.Count / 2);
        double calls = rounds * queries.Count;
        Console.WriteLine($"Hit benchmark: {description}, {calls:0} stationary calls, median over 5 trials: " +
            $"uncached {Median(uncached):F2} us/call, cached {Median(cached):F2} us/call, hits {hits / 5}/{calls:0}");
        Console.WriteLine($"Hit benchmark: {description}, {queries.Count * 2} moving-viewport calls, median over 5 trials: " +
            $"uncached {Median(uncachedMoving):F2} us/call, cached {Median(cachedMoving):F2} us/call");
    }

    static double TimeStationary(Diagram d, Viewport v, List<(float X, float Y)> queries, bool cached,
        int rounds, ref int hits)
    {
        Painter.HitCacheEnabled = cached;
        Painter.ClearHitCache();
        var sw = Stopwatch.StartNew();
        int count = 0;
        for (int r = 0; r < rounds; r++)
            foreach (var q in queries)
            {
                var (note, _) = Painter.HitNote(d, v, q.X, q.Y);
                if (note != null) count++;
            }
        sw.Stop();
        if (cached) hits += count;
        return sw.Elapsed.TotalMilliseconds * 1000 / (rounds * queries.Count);
    }

    static void RunQueries(Diagram d, Viewport v, List<(float X, float Y)> queries, bool cached, int rounds)
    {
        Painter.HitCacheEnabled = cached;
        Painter.ClearHitCache();
        for (int r = 0; r < rounds; r++)
            foreach (var q in queries) Painter.HitNote(d, v, q.X, q.Y);
    }

    static double TimeMoving(Diagram d, List<(float X, float Y)> queries, List<Viewport> views, bool cached)
    {
        Painter.HitCacheEnabled = cached;
        Painter.ClearHitCache();
        var sw = Stopwatch.StartNew();
        int count = 0;
        for (int r = 0; r < 2; r++)
            for (int qi = 0; qi < queries.Count; qi++)
            {
                var q = queries[qi];
                Painter.HitNote(d, views[qi], q.X, q.Y);
                count++;
            }
        sw.Stop();
        return sw.Elapsed.TotalMilliseconds * 1000 / count;
    }

    static void RunMoving(Diagram d, List<(float X, float Y)> queries, List<Viewport> views, bool cached)
    {
        Painter.HitCacheEnabled = cached;
        Painter.ClearHitCache();
        for (int qi = 0; qi < queries.Count; qi++) Painter.HitNote(d, views[qi], queries[qi].X, queries[qi].Y);
    }

    static Diagram BuildLargeDocument(out List<(float X, float Y)> hitQueries)
    {
        var v = new Viewport { Scale = 42, ScrollX = 30, ScrollY = 120 };
        var d = new Diagram { Duration = 120, NameWidth = 110 };
        var signals = new List<Row>();
        var clocks = new List<Row>();
        for (int i = 0; i < 60; i++)
        {
            RowKind kind = i % 10 == 0 ? RowKind.Clock : i % 10 == 5 ? RowKind.Bus : RowKind.Signal;
            var row = Edit.Add(d, kind);
            row.Name = "ROW_" + i;
            if (kind == RowKind.Clock)
            {
                row.Wave = ClockWave.Square;
                row.Period = 7;
                row.Phase = 90;
                row.Duty = 40;
                clocks.Add(row);
            }
            else if (kind == RowKind.Signal)
            {
                for (int j = 1; j <= 36; j++)
                    Edit.Draw(d, row, j * 3, j % 2 == 0 ? Level.Low : Level.High);
                signals.Add(row);
            }
            else
            {
                for (int j = 1; j <= 14; j++)
                {
                    var edge = Edit.Draw(d, row, j * 8, j % 2 == 0 ? Level.Z : Level.HL);
                    if (edge != null) edge.Text = "D" + j;
                }
            }
        }

        float X(decimal time) => v.X(d, time);
        float TopY(float y) => d.PlotTop - v.ScrollY + y;
        float BoundY(Row row, float offset = 0) => v.Y(d, d.Rows.IndexOf(row)) + offset;

        hitQueries = [];
        for (int i = 0; i < 160; i++)
        {
            decimal time = (i + 1) * 0.7m;
            float yOffset = 10 + i % 30;
            d.Notes.Add(new Note
            {
                Kind = Tool.Marker,
                A = new Anchor { Time = time, Y = yOffset },
                Text = "M" + (i % 7),
                Dashed = true
            });
            hitQueries.Add((X(time), TopY(yOffset + 60)));
        }

        for (int i = 0; i < 80; i++)
        {
            decimal time = (i + 1) * 1.4m;
            float yOffset = 30 + i % 200;
            d.Notes.Add(new Note
            {
                Kind = Tool.Text,
                A = new Anchor { Time = time, Y = yOffset },
                Text = "采样标注 " + (i % 5),
                Size = 12 + i % 4
            });
            hitQueries.Add((X(time) + 18, TopY(yOffset)));
        }

        for (int i = 0; i < 60; i++)
        {
            var r1 = signals[(i * 3) % signals.Count];
            var r2 = signals[(i * 5 + 2) % signals.Count];
            if (i % 2 == 0)
            {
                var edge = r1.Edges[(i * 7) % r1.Edges.Count];
                d.Notes.Add(new Note
                {
                    Kind = Tool.Setup,
                    A = new Anchor { RowId = r1.Id, EdgeId = edge.Id },
                    B = new Anchor { RowId = r2.Id, Time = 17m + i % 9 }
                });
                float ax = X(edge.Time), bx = X(17m + i % 9);
                float ay = BoundY(r1), by = BoundY(r2);
                hitQueries.Add(((ax + bx) / 2, (ay + by) / 2 - 22));
            }
            else
            {
                d.Notes.Add(new Note
                {
                    Kind = Tool.Hold,
                    A = new Anchor { RowId = r1.Id, Time = 21m + i % 8 },
                    B = new Anchor { RowId = r2.Id, Time = 25m + i % 8 }
                });
                float ax = X(21m + i % 8), bx = X(25m + i % 8);
                float ay = BoundY(r1), by = BoundY(r2);
                hitQueries.Add(((ax + bx) / 2, (ay + by) / 2 - 22));
            }
        }

        for (int i = 0; i < 60; i++)
        {
            decimal t1 = 5 + (i % 30);
            decimal t2 = t1 + 1.25m;
            float y1 = 40 + (i * 13) % 180;
            float y2 = y1 + 26;
            d.Notes.Add(new Note
            {
                Kind = Tool.Arrow,
                A = new Anchor { Time = t1, Y = y1 },
                B = new Anchor { Time = t2, Y = y2 },
                EndHead = i % 2 == 0
            });
            hitQueries.Add(((X(t1) + X(t2)) / 2, (TopY(y1) + TopY(y2)) / 2));
        }

        for (int i = 0; i < 20; i++)
        {
            var clock = clocks[i % clocks.Count];
            d.Notes.Add(new Note
            {
                Kind = Tool.Curve,
                A = new Anchor { RowId = clock.Id, Cycle = i % 3, Falling = false },
                B = new Anchor { RowId = clock.Id, Cycle = i % 3 + 1, Falling = true },
                Cx = 0,
                Cy = -35,
                C2x = 0,
                C2y = 35,
                Text = "C" + i
            });
            float ax = X(clock.ClockTime(i % 3, false));
            hitQueries.Add((ax, v.Y(d, d.Rows.IndexOf(clock))));
        }

        for (int i = 0; i < 20; i++)
        {
            var r1 = signals[(i * 2) % signals.Count];
            var r2 = signals[(i * 2 + 1) % signals.Count];
            decimal t1 = 8m, t2 = 16m + i % 4;
            d.Notes.Add(new Note
            {
                Kind = Tool.Group,
                A = new Anchor { RowId = r1.Id, Time = t1 },
                B = new Anchor { RowId = r2.Id, Time = t2 },
                Axis = i % 2 == 0 ? BraceAxis.Horizontal : BraceAxis.Vertical,
                Text = "G" + i
            });
            hitQueries.Add((X(t1), BoundY(r1)));
        }
        return d;
    }
}
