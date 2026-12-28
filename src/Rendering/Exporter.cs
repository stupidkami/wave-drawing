using SkiaSharp;
namespace WaveSketch;

public static class Exporter
{
    public static void Write(Diagram d, string path, int scale = 2)
    {
        var page = new Page(d);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".png":
                    File.WriteAllBytes(temp, page.Png(scale));
                    break;
                case ".svg":
                    using (var stream = File.Create(temp))
                    {
                        using (var canvas = SKSvgCanvas.Create(new SKRect(0, 0, page.Width, page.Height), stream))
                            page.Render(canvas, 1);
                        stream.Flush(true);
                    }
                    break;
                case ".pdf":
                    const float points = 72f / 96f;
                    using (var pdf = SKDocument.CreatePdf(temp))
                    {
                        page.Render(pdf.BeginPage(page.Width * points, page.Height * points), points);
                        pdf.EndPage();
                        pdf.Close();
                    }
                    break;
                default:
                    throw new ArgumentException(Lang.T("请选择 PNG、SVG 或 PDF 格式。"));
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    public static byte[] Png(Diagram d, int scale = 2) => new Page(d).Png(scale);

    sealed class Page
    {
        readonly Diagram diagram;
        readonly Viewport view = new();
        readonly float extraLeft;
        public readonly int Width, Height;

        public Page(Diagram d)
        {
            diagram = d;
            using var font = new SKFont(Frame.Face);
            foreach (var row in d.Rows)
            {
                font.Size = d.NameSizeOf(row);
                var textWidth = row.Name.Replace("\r", "").Split('\n').Max(s=>RichText.Width(s,font));
                extraLeft = Math.Max(extraLeft, textWidth + (row.Markers.Count>0 ? 38:0) + 24 - d.NameWidth);
            }
            var end = d.Crop > 0 ? d.Crop : d.Duration;
            float right = view.X(d, end);
            float bottom = d.PlotTop + Math.Max(1, d.Rows.Count) * d.Pitch;
            float top = d.PlotTop;
            if (d.Crop == 0) right += 16;
            foreach (var n in d.Notes)
            {
                using var shape = new Annotation(d, view, n, font);
                void Extend(SKRect box)
                {
                    if (d.Crop > 0 && box.Left > right) return;
                    if(!n.Fixed) top = Math.Min(top, box.Top - 4);
                    bottom = Math.Max(bottom, box.Bottom + 4);
                    if (d.Crop == 0) right = Math.Max(right, box.Right + 4);
                }
                if (n.Kind != Tool.Text) Extend(shape.Path.Bounds);
                if (shape.Lines.Length > 0) Extend(shape.Box);
            }
            view.ScrollY = top - d.PlotTop;
            Width = (int)Math.Ceiling(right + extraLeft + 2 * d.Margin);
            Height = (int)Math.Ceiling(bottom - view.ScrollY + 2 * d.Margin);
        }

        public void Render(SKCanvas canvas, float scale)
        {
            canvas.Save();
            canvas.Scale(scale);
            using var paint = new SKPaint { Color = SKColors.White };
            canvas.DrawRect(0, 0, Width, Height, paint);
            canvas.Translate(diagram.Margin, diagram.Margin);
            float w = Width - 2*diagram.Margin, h = Height - 2*diagram.Margin;
            using var frame = new Frame(canvas, diagram, view, w - extraLeft, h, false, new Pick(), true, extraLeft);
            frame.Draw();
            if (diagram.Border)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = 1;
                paint.Color = new SKColor(123, 139, 161);
                canvas.DrawRect(.5f, diagram.HeaderHeight+.5f, w-1, h-diagram.HeaderHeight-1, paint);
            }
            canvas.Restore();
            canvas.Flush();
        }

        public byte[] Png(int scale)
        {
            if ((long)Width * Height * scale * scale > 64_000_000)
                throw new InvalidOperationException(Lang.T("PNG 图像超过 6400 万像素，请降低倍率、调整裁切位置或导出矢量图。"));
            using var bitmap = new SKBitmap(Width * scale, Height * scale);
            using var canvas = new SKCanvas(bitmap);
            Render(canvas, scale);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }
    }
}
