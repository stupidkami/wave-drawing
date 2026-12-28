using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
using WaveSketch;

internal static class WindowTests
{
    static IEnumerable<T> Descendants<T>(DependencyObject parent) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is T target)yield return target;
            foreach(var nested in Descendants<T>(child))yield return nested;
        }
    }

    static void Check(bool ok,string message)
    {
        if(!ok)throw new Exception(message);
        Console.WriteLine("PASS "+message);
    }

    internal static void Run(MainWindow w)
    {
        void Frame()=>w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        void Screenshot(string name)
        {
            Frame();
            var root=(FrameworkElement)w.Content;
            var target=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
            target.Render(root);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(target));
            using var stream=File.Create("artifacts/"+name+".png");
            png.Save(stream);
        }
        float X(decimal time)=>w.view.X(w.Doc,time);
        float Y(int row)=>w.view.Y(w.Doc,row);
        w.Replace(new Diagram(),null);
        w.Run("Text");
        Check(!w.Welcome.IsVisible,"10 welcome yields canvas for free annotations");
        w.Run("Select");
        w.MixedDemo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Frame();
        Check(w.Doc.Rows.Count==7 && !w.Welcome.IsVisible,"10 mixed example from welcome");
        var menu=w.Menu(w.Surface);
        menu.Items.Add(new MenuItem{Header="测试",InputGestureText="Ctrl+F"});
        menu.Items.Add(new Separator());
        var sub=new MenuItem{Header="语言"};
        sub.Items.Add(new MenuItem{Header="English"});
        menu.Items.Add(sub);
        menu.Measure(new Size(400,500));
        menu.Arrange(new Rect(0,0,menu.DesiredSize.Width,menu.DesiredSize.Height));
        Check(menu.ActualWidth>=180 && menu.ActualHeight>50,"11 context menu template");
        Check(Edit.Locate(w.Doc,w.view,X(11),Y(0)).RowId==null,"11 no phantom anchors on a sine wave");
        var bus=w.Doc.Rows[5];
        var setup=w.Doc.Notes.First(n=>n.Kind==Tool.Setup);
        w.Down(50,Y(5));w.MovePointer(53,Y(2));w.Up();
        Check(w.Doc.Rows[2]==bus && setup.A.RowId==bus.Id && setup.Label(w.Doc)=="2 ns","11 drag row retains timing annotation");
        w.Run("undo");Frame();
        Check(w.Doc.Rows[5].Id==bus.Id && !w.history.Dirty,"11 one undo restores row order");
        w.Down(50,Y(5));w.MovePointer(53,Y(1));w.CancelGesture();
        Check(w.Doc.Rows[5].Id==bus.Id && !w.history.Dirty,"11 cancel reorder");
        w.Run("settings");
        var png=Exporter.Png(w.Doc);
        w.Run("measure");
        w.Down(X(9.04m),5+Y(5));w.Up();
        w.MovePointer(X(11.1m),Y(6));w.Down(X(11.1m),Y(6));w.Up();
        Check(w.Interval==2 && !w.history.Dirty && !w.history.CanUndo,"10 view-only measurement snaps to actual edges");
        Screenshot("measurement");
        Check(Exporter.Png(w.Doc).SequenceEqual(png),"10 view tools do not affect export");
        w.Run("Select");
        Check(w.Interval==null,"10 cursor reset");
        w.Run("panel");Frame();
        Check(!w.InspectorPane.IsVisible && w.HScroll.Maximum==0,"10 fit follows hidden panel");
        w.Run("settings");Frame();
        Check(w.InspectorPane.IsVisible && w.HScroll.Maximum==0,"10 settings restores panel and fit");
        w.Run("grid");Check(!w.Doc.Grid,"10 toggle time grid");w.Run("undo");Check(w.Doc.Grid,"10 undo grid");
        w.Run("find");w.Query.Text="clk";Frame();
        Check(w.ResultCount.Text=="1 / 2" && w.pick.RowId==w.Doc.Rows[1].Id,"10 name lookup ignores case");
        w.NextMatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(w.pick.RowId==w.Doc.Rows[6].Id,"10 next matching row");
        w.NextMatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(w.pick.RowId==w.Doc.Rows[1].Id,"10 wrap around");
        w.PreviousMatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(w.pick.RowId==w.Doc.Rows[6].Id,"10 reverse match");
        w.Query.Text="unknown";
        Check(!w.NextMatch.IsEnabled,"10 no matches");
        w.CloseSearch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.Down(40,Y(0));w.Up();Frame();
        var slider=Descendants<Slider>(w.Props).Single();
        slider.Value=-1;
        Check(w.Doc.Rows[0].Period==10,"10 analog slider immediate update");
        w.Run("undo");Frame();
        var swatch=Descendants<Button>(w.Props).First(b=>b.ToolTip as string=="#2659B8");
        swatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(w.Doc.Rows[0].Color=="#2659B8","10 palette selection");
        w.Run("undo");Frame();
        // 布局不变量而非绝对像素宽度：字体与 DPI 只影响字符宽度，
        // 可见工具必须在容器内、按顺序互不重叠，隐藏工具必须由“更多”入口承载。
        void CheckToolbar(string label)
        {
            w.UpdateLayout();
            var problems=new List<string>();
            void Require(bool ok,string reason){if(!ok)problems.Add(reason);}
            double tolerance=1/Math.Max(VisualTreeHelper.GetDpi(w).DpiScaleX,0.1)+0.01;
            double space=w.CommandSpace.ActualWidth,height=w.CommandSpace.ActualHeight;
            var boxes=w.Commands.Children.OfType<Border>().ToList();
            Require(boxes.Count>1,"commands toolbar is missing tools");
            var visible=new List<(int Index,double Left,double Right)>();
            for(int i=0;i<boxes.Count;i++){
                if(boxes[i].Visibility!=Visibility.Visible)continue;
                var box=boxes[i];
                var start=box.TransformToAncestor(w.CommandSpace).Transform(new Point(0,0));
                var end=box.TransformToAncestor(w.CommandSpace).Transform(new Point(box.ActualWidth,box.ActualHeight));
                if(start.X<-tolerance || end.X>space+tolerance || start.Y<-tolerance || end.Y>height+tolerance)
                    problems.Add($"tool {i} clipped ({start.X:F1},{start.Y:F1})-({end.X:F1},{end.Y:F1}) in {space:F1}x{height:F1}");
                visible.Add((i,start.X,end.X));
            }
            Require(visible.Count>0,"no visible command tool");
            for(int i=1;i<visible.Count;i++){
                Require(visible[i].Index>visible[i-1].Index,$"tool order broken at {visible[i-1].Index}->{visible[i].Index}");
                Require(visible[i].Left>=visible[i-1].Right-tolerance,$"tools {visible[i-1].Index} and {visible[i].Index} overlap");
            }
            Require(boxes[0].Visibility==Visibility.Visible,"primary tool hidden");
            bool anyHidden=boxes.Take(boxes.Count-1).Any(b=>b.Visibility!=Visibility.Visible);
            Require((boxes[^1].Visibility==Visibility.Visible)==anyHidden,"overflow menu does not match hidden tools");
            if(w.Header.IsVisible){
                var root=(FrameworkElement)w.Content;
                var left=w.Actions.TransformToAncestor(root).Transform(new Point(0,0)).X;
                var right=w.Actions.TransformToAncestor(root).Transform(new Point(w.Actions.ActualWidth,0)).X;
                Require(left>=-tolerance && right<=root.ActualWidth+tolerance,
                    $"header actions outside window ({left:F1}..{right:F1} vs {root.ActualWidth:F1})");
            }
            Check(problems.Count==0,problems.Count==0?label:$"{label}: {string.Join("; ",problems)}");
        }
        foreach(var en in new[]{true,false}){
            w.ApplyLanguage(en,false);
            foreach(double width in new double[]{820,1024,1130,1280,1440}){
                w.Width=width;Frame();
                CheckToolbar($"10 tools fit {width}, en={en}");
                if(width==820 && en)Screenshot("english-small");
            }
        }
        w.Width=1280;w.Height=720;Frame();
        Check(!w.Header.IsVisible && w.FileTools.IsVisible && w.CompactActions.IsVisible, "11 single toolbar on short screens");
        Screenshot("compact");
        w.Run("compact");Frame();
        Check(w.Header.IsVisible && w.Actions.IsVisible,"11 restore two rows");
        w.Run("compact");w.ApplyLanguage(true,false);w.Width=820;Frame();
        CheckToolbar("11 compact English tools fit");
        Screenshot("compact-en");
        w.ApplyLanguage(false,false);w.Run("compact");
        w.Run("cropSettings");Frame();
        Check(w.Side.VerticalOffset>0,"11 crop settings scroll to input");
        w.Width=1250;w.Height=570;
        var longDoc=new Diagram();
        for(int i=0;i<80;i++)Edit.Add(longDoc,RowKind.Signal);
        w.Replace(longDoc,null);Frame();
        w.Run("find");w.Query.Text="DATA75";Frame();
        Check(w.VScroll.Value>0 && Y(74)>w.Doc.PlotTop && Y(74)<w.Surface.ActualHeight,"10 find scrolls row into view");
        w.Run("new");Frame();
        Check(!w.SearchStrip.IsVisible && w.Welcome.IsVisible,"10 new clears search");
    }
}
