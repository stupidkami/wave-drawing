using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using SkiaSharp;
using static WaveSketch.Lang;

namespace WaveSketch;

public partial class MainWindow
{
    double panelWidth;
    readonly List<int> matches=[];

    bool compact;
    bool? forceCompact;
    bool UseSingleBar()=>forceCompact??(ActualHeight>0 && ActualHeight<=720);

    void LayoutHeader()
    {
        compact=UseSingleBar();
        HeaderHeight.Height=new GridLength(compact?0:51);
        Header.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        var export=(Border)buttons["export"].Parent;
        ((Panel)export.Parent).Children.Remove(export);
        (compact?CompactActions:Actions).Children.Add(export);
        ((Panel)FileTools.Parent).Children.Remove(FileTools);
        if(compact)CompactFile.Children.Add(FileTools);
        else HeaderBar.Children.Insert(1,FileTools);
        var file=(Border)buttons["file"].Parent;
        file.Padding=new Thickness(compact?0:8,0,0,0);
        file.Margin=new Thickness(compact?0:8,0,1,0);
        file.BorderThickness=new Thickness(compact?0:1,0,0,0);
    }

    void BindWorkspace()
    {
        OpenProject.Click+=(_,_)=>Run("open");
        SetupExample.Click+=(_,_)=>Run("example");
        MixedDemo.Click+=(_,_)=>Run("mixed");
        Query.TextChanged+=(_,_)=>FindRow(0);
        NextMatch.Click+=(_,_)=>FindRow(1);
        PreviousMatch.Click+=(_,_)=>FindRow(-1);
        CloseSearch.Click+=(_,_)=>CloseFind();
        SizeChanged+=(_,_)=>{
            UpdatePanel();
            if(compact!=UseSingleBar())LayoutHeader();
        };
        Divider.DragDelta+=(_,e)=>{
            panelWidth=Math.Clamp(SidePanel.ActualWidth-e.HorizontalChange,English?314:242,MaxWidthForPanel());
            UpdatePanel();
        };
        Divider.MouseDoubleClick+=(_,_)=>{panelWidth=English?334:282;UpdatePanel();};
    }

    double MaxWidthForPanel()=>Math.Clamp(ActualWidth-450,340,560);

    void UpdatePanel()
    {
        bool open=InspectorPane.Visibility==Visibility.Visible;
        SidePanel.Width=new GridLength(open?Math.Min(panelWidth,MaxWidthForPanel()):0);
        Divider.Visibility=InspectorPane.Visibility;
        DocumentName.MaxWidth=Math.Clamp(ActualWidth-(English?740:660),0,250);
    }

    void TogglePanel()
    {
        if(InspectorPane.IsKeyboardFocusWithin)Surface.Focus();
        InspectorPane.Visibility=InspectorPane.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
        UpdatePanel();
        ToolState();
    }

    void ShowSearch()
    {
        Run("Select");
        SearchStrip.Visibility=Visibility.Visible;
        Query.Focus();
        Query.SelectAll();
        UpdateResults();
        ToolState();
    }

    void CloseFind()
    {
        SearchStrip.Visibility=Visibility.Collapsed;
        Query.Clear();
        Surface.Focus();
        ToolState();
    }

    int UpdateResults()
    {
        string query=Query.Text.Trim();
        matches.Clear();
        if(query.Length>0)
            for(int i=0;i<Doc.Rows.Count;i++)
                if(Doc.Rows[i].Name.Contains(query,StringComparison.OrdinalIgnoreCase))matches.Add(i);
        var position=matches.FindIndex(i=>Doc.Rows[i].Id==pick.RowId);
        PreviousMatch.IsEnabled=NextMatch.IsEnabled=matches.Count>0;
        ResultCount.Text=query==""?"":matches.Count==0?T("无匹配项"):$"{position+1} / {matches.Count}";
        return position;
    }

    void FindRow(int direction)
    {
        if(SearchStrip.Visibility!=Visibility.Visible)return;
        int current=UpdateResults();
        if(matches.Count==0)return;
        int position=direction==0 ? 0 : current<0 ? (direction<0?matches.Count-1:0)
            : (current+direction+matches.Count)%matches.Count;
        int row=matches[position];
        Run("Select");
        pick=new(Part.Row,Doc.Rows[row].Id);
        Refresh();
        VScroll.Value=(row+.5)*Doc.Pitch-(H-Doc.PlotTop)/2;
        Query.Focus();
    }

    // Measuring is a view operation. Neither the cursors nor the helper band enter the document.
    bool measuring;
    decimal? measureA,measureB,measureHover;
    internal decimal? Interval=>measureA is decimal a && measureB is decimal b ? Math.Abs(b-a) : null;

    void BeginMeasurement()
    {
        bool start=!measuring;
        Run("Select");
        if(!start)return;
        measuring=true;
        ToolState();
        Surface.Cursor=Cursors.Cross;
        Info(T("单击起点和终点测量时间差，按 Esc 退出"));
    }

    decimal CursorTime(float x,float y)
    {
        if(Control || y<Doc.PlotTop)return AtX(x);
        var p=Edit.Locate(Doc,view,x,y);
        return Math.Clamp(p.When(Doc),0,Doc.Duration);
    }

    void PlaceCursor(float x,float y)
    {
        if(x<Doc.NameWidth || x>view.X(Doc,Doc.Duration))return;
        decimal value=CursorTime(x,y);
        measureHover=null;
        if(measureA==null || measureB!=null){
            measureA=value;
            measureB=null;
            Info(T("单击终点，按住 Ctrl 暂停边沿吸附"));
        }else{
            measureB=value;
            Info($"A  {measureA:0.######}    B  {measureB:0.######}    Δt  {Interval:0.######} {Doc.Unit}");
        }
        Surface.InvalidateVisual();
    }

    void MoveCursor(float x,float y)
    {
        Surface.Cursor=Cursors.Cross;
        measureHover=x>=Doc.NameWidth && x<=view.X(Doc,Doc.Duration)?CursorTime(x,y):null;
        if(measureHover!=null && measureB==null)
            ShowTip(x,y,$"{measureHover:0.######} {Doc.Unit}");
        else HideTip();
        Surface.InvalidateVisual();
    }

    void DrawMeasurement(SKCanvas canvas)
    {
        if(!measuring || W<=Doc.NameWidth)return;
        decimal? a=measureA??measureHover;
        decimal? b=measureA==null?null:measureB??measureHover;
        if(a==null)return;
        float x=view.X(Doc,a.Value),y=Doc.PlotTop;
        using var paint=new SKPaint{IsAntialias=true};
        var blue=dark?new SKColor(121,179,255):new SKColor(35,93,214);
        var teal=dark?new SKColor(67,217,191):new SKColor(0,132,118);
        canvas.Save();
        canvas.ClipRect(new(Doc.NameWidth,0,W,H));
        if(b!=null){
            float x2=view.X(Doc,b.Value);
            float left=Math.Min(x,x2),right=Math.Max(x,x2);
            paint.Color=blue.WithAlpha(dark?(byte)34:(byte)20);
            canvas.DrawRect(left,y,right-left,H-y,paint);
            paint.Color=teal;
            canvas.DrawLine(x2,y-4,x2,H,paint);
            canvas.DrawCircle(x2,y,3.5f,paint);
            using var face=SKTypeface.FromFamilyName("Microsoft YaHei",SKFontStyle.Bold);
            using var font=new SKFont(face,13);
            var label=$"Δt  {Math.Abs(b.Value-a.Value):0.######} {Doc.Unit}";
            float half=font.MeasureText(label)/2+12;
            float middle=Math.Clamp((left+right)/2,Doc.NameWidth+half+4,Math.Max(Doc.NameWidth+half+4,W-half-4));
            paint.Color=new SKColor(33,62,115);
            canvas.DrawRoundRect(new SKRect(middle-half,y-30,middle+half,y-5),6,6,paint);
            paint.Color=SKColors.White;
            canvas.DrawText(label,middle,y-13,SKTextAlign.Center,font,paint);
        }
        paint.Color=blue;
        canvas.DrawLine(x,y-4,x,H,paint);
        canvas.DrawCircle(x,y,3.5f,paint);
        canvas.Restore();
    }
}
