using System.IO;
using System.Windows;
using System.Windows.Controls;
using SkiaSharp;
using SkiaSharp.Views.WPF;
using WaveSketch;

class Bootstrap
{
    [STAThread]
    static void Main()
    {
        var history = new History();
        var add = new Button{Content = "添加信号"};
        var view = new SKElement{Height=140, Width=360};
        var host = new Window{Title="时序画板", Left=-15000, ShowActivated=false, ShowInTaskbar=false,
            SizeToContent=SizeToContent.WidthAndHeight, Content=new StackPanel{Children={add,view}}};
        int rows=-1;
        view.PaintSurface += (_,args)=>{
            var c=args.Surface.Canvas;
            c.Clear(SKColors.White);
            using var paint=new SKPaint{Color=SKColors.Navy,StrokeWidth=2};
            using var f=new SKFont(SKTypeface.Default,15);
            rows=history.Doc.Rows.Count;
            for (int i=0;i<rows;i++){
                c.DrawText(history.Doc.Rows[i].Name,5,30+i*40,SKTextAlign.Left,f,paint);
                c.DrawLine(80,40+i*40,300,40+i*40,paint);
            }
        };
        add.Click+=(_,_)=>{history.Begin();Edit.Add(history.Doc,RowKind.Signal);history.Commit();view.InvalidateVisual();};
        host.Show();
        void Verify(int expected)
        {
            view.InvalidateVisual();
            host.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            if(rows!=expected)throw new Exception($"Draw {rows}/{expected}");
        }
        Verify(0);
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verify(1);
        history.Undo();
        Verify(0);
        host.Close();
        Console.WriteLine("PASS WPF add, paint, undo");
        using var icon=new BinaryWriter(File.Create("src/WaveSketch/WaveSketch.ico"));
        int[] sizes=[16,24,32,48,64,128,256];
        icon.Write((short)0);icon.Write((short)1);icon.Write((short)sizes.Length);
        int offset=6+sizes.Length*16;
        foreach(int size in sizes){
            using var bitmap=new SKBitmap(size,size);
            using var c=new SKCanvas(bitmap);
            c.Clear(SKColors.Transparent);
            c.Scale(size/64f);
            using var p=new SKPaint{IsAntialias=true,Color=new SKColor(25,93,206)};
            c.DrawRoundRect(0,0,64,64,14,14,p);
            p.Color=new SKColor(85,246,206);
            c.DrawCircle(46,18,5,p);
            p.Color=SKColors.White;p.IsStroke=true;p.StrokeWidth=5;p.StrokeJoin=SKStrokeJoin.Round;p.StrokeCap=SKStrokeCap.Round;
            using var b=new SKPathBuilder();
            b.MoveTo(9,39); b.LineTo(19,39); b.LineTo(19,18); b.LineTo(32,18); b.LineTo(32,46); b.LineTo(46,46); b.LineTo(46,32); b.LineTo(55,32);
            using var path=b.Detach();c.DrawPath(path,p);
            using var png=bitmap.Encode(SKEncodedImageFormat.Png,100);
            icon.Write((byte)size);icon.Write((byte)size);icon.Write((short)0);
            icon.Write((short)1);icon.Write((short)32);icon.Write((int)png.Size);icon.Write(offset);
            var next=icon.BaseStream.Position;
            icon.BaseStream.Seek(offset,SeekOrigin.Begin);icon.Write(png.ToArray());offset+=(int)png.Size;
            icon.BaseStream.Seek(next,SeekOrigin.Begin);
        }
    }
}
