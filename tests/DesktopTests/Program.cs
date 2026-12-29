using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SkiaSharp;
using WaveSketch;
partial class DesktopTests
{
    static MainWindow w=null!;
    static Diagram D=>w.Doc;
    static float X(decimal t)=>w.view.X(D,t);
    static float Y(int r)=>w.view.Y(D,r);
    static void Frame()=>w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
    static void Check(bool ok,string msg)
    {
        if(!ok)throw new Exception(msg);
        Console.WriteLine("PASS "+msg);
    }
    static void Pic(string name,double factor=1)
    {
        Frame();
        var root=(FrameworkElement)w.Content;
        var target=new RenderTargetBitmap((int)(root.ActualWidth*factor),(int)(root.ActualHeight*factor),96*factor,96*factor,PixelFormats.Pbgra32);
        target.Render(root);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(target));
        using var stream=File.Create("artifacts/"+name+".png");
        png.Save(stream);
    }

    [STAThread]
    static int Main()
    {
        Directory.CreateDirectory("artifacts");
        var app=new Application();
        w=new MainWindow{Left=-16000,Top=0,ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual};
        w.Show();
        try{
            w.Theme(false);w.Refresh();
            Pic("empty");
            Check(D.Rows.Count==0 && w.Welcome.IsVisible,"02 blank");
            Check(w.FirstRun.Visibility==Visibility.Collapsed,"02 first-run hint waits for the prompt");
            w.ShowThemePrompt();
            Check(w.FirstRun.Visibility==Visibility.Visible,"02 first run offers the theme choice");
            Pic("firstrun");
            w.ApplyTheme(true,false);
            Check(w.IsDark && w.FirstRun.Visibility==Visibility.Collapsed,"02 first-run theme applied");
            w.ApplyTheme(false,false);
            w.Run("clock");w.Run("signal");w.Run("bus");
            w.Change(()=>{D.Rows[0].Period=10;D.Snap=1;D.Gap=36;D.Rows[2].Name="D[7:0]";});
            w.Down(46,Y(0));w.Up();
            Pic("clock");
            w.Theme(true);w.Refresh();Pic("dark");w.Theme(false);
            w.Width=830;Pic("narrow");w.Width=1280;Frame();
            void Click(decimal t,int i,float dy=0,bool twice=false){
                w.Down(X(t),Y(i)+dy,twice);w.Up();
            }
            void Drag(decimal t,decimal to,int i,bool cancel=false){
                w.Down(X(t),Y(i));w.MovePointer(X(to),Y(i));if(cancel)w.CancelGesture();else w.Up();
            }
            Click(7,1,-18,true);Click(12,1,18,true);
            Check(D.Rows[1].Edges.Select(e=>e.Time).SequenceEqual([7m,12m]),"03 draw pulse");
            Drag(7,8,1);Drag(8,9,1,true);
            Check(D.Rows[1].Edges[0].Time==8,"03 cancel drag");
            Click(8,1,0,true);Check(D.Rows[1].Edges.Count==0,"03 delete paired redundant transition");
            w.Run("undo");w.Run("undo");
            Check(D.Rows[1].Edges[0].Time==7,"03 undo drag");
            Drag(3,5.5m,0);Check(D.Rows[0].Phase==90,"04 phase 90");
            w.Run("undo");
            Click(8,2,0,true);Frame();
            Check(D.Rows[2].Edges.Count==1 && w.pick.Part==Part.Segment,"04 bus split");
            w.Change(()=>{D.Rows[2].Initial.Text="地址";D.Rows[2].Edges[0].Text="0x5A";});
            w.Run("Setup");Click(7,1);Click(10,0);
            Check(D.Notes.Single().Label(D)=="3 ns","05 bound setup");
            Drag(7,8,1);
            Check(D.Notes[0].Label(D)=="2 ns","05 live annotation");
            w.Run("undo");Check(D.Notes[0].Label(D)=="3 ns","06 undo");
            w.Run("redo");Check(D.Notes[0].Label(D)=="2 ns","06 redo");
            w.Zoom(120,X(8));w.HScroll.Value+=70;
            Click(8,1);Check(w.pick.Part==Part.Edge && w.pick.Id==D.Rows[1].Edges[0].Id,"06 zoom/pan hit");
            Check(D.Rows[1].Edges[0].Time==8,"06 plain click preserves time");
            var temp=Directory.CreateDirectory("artifacts/时序 示例");
            var file=Path.Combine(temp.FullName,"中文 测试.wsketch");
            Projects.Save(D,file);w.history.SavePoint();w.Replace(new(),null);
            w.Open(file);
            Check(D.Notes[0].Label(D)=="2 ns","07 reopen");
            Drag(8,7,1);
            Check(D.Notes[0].Label(D)=="3 ns","07 bound after reload");
            w.Change(()=>D.Rows[0].Period=12);
            Check(D.Notes[0].Label(D)=="5 ns" && Projects.Load(file).Notes[0].Label(Projects.Load(file))=="2 ns","07 unsaved 5 ns / disk 2 ns");
            w.Run("fit");Pic("reopened");
            w.Replace(Projects.Example(),null);w.Run("fit");w.Down(40,Y(0));w.Up();
            Pic("sample");Pic("scale125",1.25);Pic("scale150",1.50);
            Directory.CreateDirectory("artifacts");
            Projects.Save(D,"artifacts/建立时间 2ns.wsketch");
            w.Change(()=>{D.Rows[1].Edges[0].Time=7;D.Rows[0].Period=12;});
            foreach(string ext in new[]{"png","pdf","svg"})Exporter.Write(D,"artifacts/修改后 5ns."+ext);
            var svg=File.ReadAllText("artifacts/修改后 5ns.svg");
            Check(svg.Contains("<path") && !svg.Contains("<image"),"08 SVG keeps real vector paths");
            Check(svg.Contains("地址") && svg.Contains("5 ns"),"08 SVG keeps Chinese labels");
            var pdf=File.ReadAllBytes("artifacts/修改后 5ns.pdf");
            Check(pdf.Length>2000 && pdf[0]=='%' && pdf[1]=='P' && pdf[2]=='D' && pdf[3]=='F',"08 PDF document");
            var png=File.ReadAllBytes("artifacts/修改后 5ns.png");
            Check(png[0]==0x89 && png[1]=='P' && png[2]=='N' && png[3]=='G',"08 PNG signature");

            // Fixed text in the header strip must survive the ruler clip in both the
            // window and the vector exports.
            var header=new Diagram();
            Edit.Add(header,RowKind.Signal);
            header.Notes.Add(new Note{Kind=Tool.Text,Text="采样时刻",Fixed=true,FixedX=40,FixedY=8,Size=18});
            using(var bitmap=SKBitmap.Decode(Exporter.Png(header,1))){
                bool ink=false;
                for(int y=0;y<40 && !ink;y++)for(int x=0;x<200 && !ink;x++)ink=bitmap.GetPixel(x,y).Red<200;
                Check(ink,"02 fixed text above the ruler is drawn");
            }
            D.Notes.Clear();
            foreach(string tool in new[]{"Arrow","Curve","Hold","Group"}){w.Run(tool);Click(3,1);Click(6,2);}
            foreach(string tool in new[]{"Marker","Break","Text"}){w.Run(tool);Click(9,1);}
            Frame();Check(D.Notes.Count==7,"05 annotation types");
            w.Replace(new(){Duration=120},null);
            w.Change(()=>{
                for(int i=0;i<100;i++){
                    var row=Edit.Add(D,RowKind.Signal);
                    for(int j=1;j<=100;j++) Edit.Draw(D,row,j,j%2==0?Level.Low:Level.High);
                }
            });
            Frame();
            w.VScroll.Value=1600;Frame();
            Check(w.view.ScrollY>0,"06 vertical scroll");
            using var bmp=new SKBitmap(1240,710);
            using var canvas=new SKCanvas(bmp);
            var sw=Stopwatch.StartNew();
            for(int i=0;i<120;i++){
                var v=new Viewport{Scale=40+i%40,ScrollX=10*i,ScrollY=i*25};
                Painter.Draw(canvas,D,v,1240,710,false,new Pick());
                canvas.Flush();
            }
            Console.WriteLine($"100 rows, 10000 transitions, 120 frames 1240x710 SKBitmap: {sw.Elapsed.TotalMilliseconds/120:F2} ms/frame");

            HitCacheTests.Run();
            MixedSignals();
            w.Replace(Projects.Example(),null);w.Run("fit");Frame();
            w.ApplyLanguage(true,false);
            Frame();
            Check(w.Brand.Text=="Timing Board" && w.PanelTitle.Text=="Properties","09 english chrome");
            Check(w.Title.EndsWith("Timing Board 2.1"),"09 english window title");
            Check(w.PropTitle.Text=="Diagram settings" && w.ExpandAll.Content is "Expand","09 english panel");
            Check(w.ToolName.Text=="Select","09 english status bar");
            Pic("english");
            w.ApplyLanguage(false,false);
            Frame();
            Check(w.Brand.Text=="时序画板" && w.PropTitle.Text=="全图设置","09 chinese restored");
            RobustnessTests.Run(w);
            CliExportTests.Run();
            WindowTests.Run(w);
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally{w.history.SavePoint();w.Close();app.Shutdown();}
    }
}
