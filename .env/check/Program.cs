using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;
using SkiaSharp.Views.WPF;

class Program
{
    static void Draw(SKCanvas c)
    {
        c.Clear(SKColors.White);
        using var face = SKTypeface.FromFamilyName("Microsoft YaHei");
        using var font = new SKFont(face, 20);
        if (!font.ContainsGlyphs("时钟数据")) throw new Exception("Missing CJK glyphs");
        using var paint = new SKPaint { Color = SKColors.MidnightBlue, IsAntialias = true };
        c.DrawText("时钟 CLK", 20, 55, SKTextAlign.Left, font, paint);
        c.DrawText("数据 DATA", 20, 126, SKTextAlign.Left, font, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 3;
        paint.Color = SKColors.Teal;
        using var path = new SKPathBuilder();
        path.MoveTo(150,70);
        for (int x=150; x<630; x+=120) {
            path.LineTo(x,28); path.LineTo(x+60,28);
            path.LineTo(x+60,70); path.LineTo(x+120,70);
        }
        using var clockPath = path.Detach();
        c.DrawPath(clockPath, paint);
        paint.Color = SKColors.RoyalBlue;
        using var data = new SKPathBuilder();
        data.MoveTo(150,142); data.LineTo(230,142); data.LineTo(230,100);
        data.LineTo(465,100); data.LineTo(465,142); data.LineTo(630,142);
        using var dataPath = data.Detach();
        c.DrawPath(dataPath,paint);
        c.Flush();
    }

    [STAThread]
    static void Main()
    {
        const int w=660,h=170;
        var view = new SKElement { Width=w, Height=h, IgnorePixelScaling=true };
        var host = new Window { Content=view, Left=-20000, Top=-20000,
            WindowStyle=WindowStyle.None, ShowInTaskbar=false, ShowActivated=false,
            SizeToContent=SizeToContent.WidthAndHeight };
        bool painted = false;
        view.PaintSurface += (_, e) => { Draw(e.Surface.Canvas); painted=true; };
        host.Show();
        view.Dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        view.InvalidateVisual();
        host.UpdateLayout();
        var target = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        target.Render(view);
        host.Close();
        if (!painted) throw new Exception("WPF did not paint");
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(target));
        using (var file = File.Create("check.png")) png.Save(file);
        using (var bmp = SKBitmap.Decode("check.png")) {
            if (bmp.Width != w || bmp.GetPixel(175,28).Green < 60 ||
                bmp.GetPixel(175,28).Red > 60 || bmp.GetPixel(330,100).Blue < 150 ||
                bmp.GetPixel(330,100).Red > 150) throw new Exception("Unexpected waveform pixels");
        }
        using (var file = File.Create("check.svg"))
        using (var canvas = SKSvgCanvas.Create(new SKRect(0,0,w,h),file)) Draw(canvas);
        if (!File.ReadAllText("check.svg").Contains("<path")) throw new Exception("Missing SVG paths");
        using (var pdf = SKDocument.CreatePdf("check.pdf")) {
            var page = pdf.BeginPage(w*.75f,h*.75f);
            page.Scale(.75f);
            Draw(page);
            pdf.EndPage(); pdf.Close();
        }
        if (!File.ReadAllText("check.pdf").StartsWith("%PDF-")) throw new Exception("Invalid PDF");
        Console.WriteLine($"PASS .NET {Environment.Version} | WPF SKElement | CJK | PNG pixels | SVG paths | PDF");
    }
}
