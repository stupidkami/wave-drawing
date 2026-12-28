using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using static WaveSketch.Lang;

[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("DesktopTests")]
namespace WaveSketch;

public partial class MainWindow : Window
{
    internal readonly History history = new();
    internal Diagram Doc => history.Doc;
    internal readonly Viewport view = new();
    internal Pick pick = new();
    Row? CurrentRow => Doc.Rows.FirstOrDefault(r=>r.Id == pick.RowId);
    Note? CurrentNote => Doc.Notes.FirstOrDefault(n=>n.Id == pick.Id);
    float W => (float)Surface.ActualWidth;
    float H => (float)Surface.ActualHeight;
    bool dark;
    public bool IsDark => dark;
    string? path;
    static readonly string Settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WaveSketch","theme");
    Tool tool;
    internal static string ToolLabel(Tool value) => T(value switch
    {
        Tool.Select => "选择", Tool.Text => "文字", Tool.Arrow => "直箭头", Tool.Curve => "贝塞尔曲线",
        Tool.Setup => "建立时间", Tool.Hold => "保持时间", Tool.Break => "时间断点", Tool.Group => "分组括号",
        _ => "标记线"
    });

    internal const string ExportUsage = "用法：WaveSketch --export <源工程.wsketch> <目标.png|.svg|.pdf>（--export 区分大小写）";

    // Console encoding follows the console code page when attached; CLI output
    // is written as UTF-8 so redirected callers always get the same bytes.
    static void ExportError(string message)
    {
        using var output = Console.OpenStandardError();
        byte[] bytes = Encoding.UTF8.GetBytes(message + Environment.NewLine);
        output.Write(bytes, 0, bytes.Length);
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--export"))
        {
            if (args is not ["--export",var source,var dest])
            {
                ExportError(ExportUsage);
                return 2;
            }
            try
            {
                Exporter.Write(Projects.Load(source),dest);
                return 0;
            }
            catch (Exception ex)
            {
                ExportError($"导出失败：{ex.GetType().Name}：{ex.Message.ReplaceLineEndings(" ")}");
                return 3;
            }
        }
        var app=new Application();
        CrashGuard.Install(app);
        Lang.Set(EnglishSaved());
        var window=new MainWindow();
        if(!File.Exists(Settings))window.ShowThemePrompt();
        if (args.Length==1) window.Open(args[0]);
        return app.Run(window);
    }

    public MainWindow()
    {
        InitializeComponent();
        ApplyText();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        Theme(ReadSetting(Settings)=="dark");
        PickLight.Click+=(_,_)=>ApplyTheme(false);
        PickDark.Click+=(_,_)=>ApplyTheme(true);
        BuildTools();
        ExpandAll.Click+=(_,_)=>Props.ExpandSections(true);
        CollapseAll.Click+=(_,_)=>Props.ExpandSections(false);
        CommandSpace.SizeChanged+=(_,_)=>ArrangeTools();
        BindWorkspace();
        Surface.PaintSurface+=Paint;
        Surface.SizeChanged+=(_,_)=>{LayoutCanvas();ToolState();};
        VScroll.ValueChanged+=(_,_)=>{view.ScrollY=(float)VScroll.Value;Surface.InvalidateVisual();};
        HScroll.ValueChanged+=(_,_)=>{view.ScrollX=(float)HScroll.Value;Surface.InvalidateVisual();};
        BindInput();
        TimeText.Text=T("时间  —");
        Info(T("双击信号行绘制  ·  拖动边沿调整时间"));
        Closing+=(_,e)=>{CancelGesture();Props.CommitInput();e.Cancel=!Leave();};
        AllowDrop=true;
        Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] files) Open(files[0]);};
        Loaded+=(_,_)=>{Surface.Focus();ArrangeTools();LayoutCanvas();};
        Refresh();
    }

    internal void Theme(bool night)
    {
        dark=night;
        void ColorPair(string key,string light,string deep)
            => Resources[key]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(night?deep:light));
        ColorPair("Ink","#1B2C47","#E3EBF7");
        ColorPair("Field","#FFFFFF","#202E45");
        ColorPair("Subtle","#EEF2F8","#23324A");
        ColorPair("InputEdge","#BCC9DB","#51647F");
        ColorPair("PrimaryFill","#245EDB","#3169D8");
        ColorPair("Teal","#0C9084","#57D6C0");
        ColorPair("Muted","#54647B","#ADBDD5");
        ColorPair("Paper","#FFFFFF","#101827");
        ColorPair("Panel","#F6F8FB","#162136");
        ColorPair("Line","#D8E0EB","#394861");
        ColorPair("Accent","#205BD2","#72BEFF");
        ColorPair("Soft","#E3EDFF","#223F64");
    }

    // First launch asks for the theme instead of silently picking one.
    internal void ShowThemePrompt() => FirstRun.Visibility=Visibility.Visible;

    internal void ApplyTheme(bool night,bool remember=true)
    {
        Theme(night);
        FirstRun.Visibility=Visibility.Collapsed;
        Refresh("",false);
        if(!remember)return;
        WriteSetting(Settings,dark?"dark":"light");
    }

    // Startup and theme switching must survive an unreadable or unwritable settings file.
    internal static string? ReadSetting(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch(Exception ex)
        {
            AppLog.Warn("设置",$"无法读取设置 {path}：{ex.Message}");
            return null;
        }
    }

    internal static void WriteSetting(string path,string value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,value);
        }
        catch(Exception ex)
        {
            AppLog.Warn("设置",$"无法写入设置 {path}：{ex.Message}");
        }
    }

    void Paint(object? sender, SKPaintSurfaceEventArgs e)
        => PaintSurface(e.Surface.Canvas,e.Info.Width,e.Info.Height);

    bool renderErrorShown;

    // A paint failure must never escape the render loop. Log it once, keep the
    // canvas restored and point the user at the log instead of crashing again.
    internal void PaintSurface(SKCanvas canvas,float pixelWidth,float pixelHeight)
    {
        try { Render(canvas,pixelWidth,pixelHeight); }
        catch(Exception ex)
        {
            var report=CrashGuard.Report("渲染",ex,notify:false);
            if(!report.First)return;
            if(report.Log!=null)
            {
                Info(T("渲染失败，日志：{0}",report.Log));
                if(!renderErrorShown)
                {
                    renderErrorShown=true;
                    Dispatcher.BeginInvoke(DispatcherPriority.Background,
                        new Action(()=>CrashGuard.Notify(T("渲染失败：{0}\n日志已写入：{1}",ex.Message,report.Log),report.Log)));
                }
            }
            else Info(T("渲染失败：{0}",ex.Message));
        }
    }

    void Render(SKCanvas c,float pixelWidth,float pixelHeight)
    {
        if(W<=0 || H<=0)return;
        int saved=c.Save();
        try
        {
            c.Scale(pixelWidth/W,pixelHeight/H);
            SKPoint? pointer=null;
            if(Surface.IsMouseOver && tool==Tool.Select && !measuring && drag is "" or "edge"){
                var p=Mouse.GetPosition(Surface);
                pointer=new SKPoint((float)p.X,(float)p.Y);
            }
            Painter.Draw(c,Doc,view,W,H,dark,pick,pointer);
            DrawHandles(c);
            DrawPreview(c);
            DrawMeasurement(c);
        }
        finally { c.RestoreToCount(saved); }
    }

    internal void Change(Action edit)
    {
        history.Begin();
        try
        {
            edit();
            history.Commit();
        }
        catch
        {
            history.Cancel();
            UpdateDoc();
            throw;
        }
        UpdateDoc();
    }

    void UpdateDoc()
    {
        DocumentName.Text=path==null?T("未命名"):Path.GetFileName(path);
        DocumentName.ToolTip=path;
        Modified.Visibility=history.Dirty?Visibility.Visible:Visibility.Collapsed;
        Modified.ToolTip=T("有未保存的更改");
        Title=$"{(history.Dirty?"*":"")}{DocumentName.Text}  ·  {T("时序画板")} 2.1";
        if(Doc.Rows.Count!=0 || Doc.Notes.Count!=0)FirstRun.Visibility=Visibility.Collapsed;
        if(SearchStrip.IsVisible)UpdateResults();
        GridInfo.Text=$"{T("吸附 {0}", Doc.Snap==0?T("关"):Doc.Snap.ToString("0.######"))}    ·    {Doc.Duration:0.######} {Doc.Unit}";
        SelectedName.Text=CurrentRow?.Name ?? (CurrentNote is Note note? ToolLabel(note.Kind):"");
        LayoutCanvas();
        ToolState();
    }

    internal void Refresh(string focus="",bool resetScroll=true)
    {
        if (pick.Part == Part.Note && CurrentNote==null) pick=new();
        if (pick.RowId != Guid.Empty)
        {
            var r=CurrentRow;
            if (r==null) pick=new();
            else if(pick.Part==Part.ClockEdge && r.Wave!=ClockWave.Square)pick=new(Part.Row,r.Id);
            else if (pick.Id!=Guid.Empty && pick.Id!=r.Initial.Id && !r.Edges.Any(e=>e.Id==pick.Id)) pick=new(Part.Row,r.Id);
        }
        if(focus!="" && InspectorPane.Visibility==Visibility.Collapsed)TogglePanel();
        if(resetScroll) Side.ScrollToTop();
        PropTitle.Text=T(pick.Part switch{Part.Note=>"标注",Part.Segment=>"分段",Part.Edge or Part.ClockEdge=>"跳变沿",Part.Tick or Part.Axis=>"标尺",Part.Row=>"行设置",_=>"全图设置"});
        Props.Show(Doc,pick,Change,Run,focus);
        UpdateDoc();
    }

    void LayoutCanvas()
    {
        if(W==0 || H==0)return;
        if(fitWidth)view.Scale=Math.Max(5,W-Doc.NameWidth-28)/(float)Doc.Duration;
        double end=Doc.Rows.Count*Doc.Pitch;
        foreach (var note in Doc.Notes) end=Math.Max(end,Math.Max(note.A.Top(Doc),note.B.Top(Doc))+Math.Abs(note.Dy)+30);
        void Range(System.Windows.Controls.Primitives.ScrollBar bar,double length,double visible,double position)
        {
            visible=Math.Max(1,visible);
            bar.ViewportSize=visible;
            bar.Maximum=Math.Max(0,length-visible);
            bar.Visibility=bar.Maximum>0?Visibility.Visible:Visibility.Collapsed;
            bar.SmallChange=30;
            bar.LargeChange=bar.ViewportSize*.85;
            bar.Value=Math.Clamp(position,0,bar.Maximum);
        }
        Range(HScroll,(double)Doc.Duration*view.Scale+18,W-Doc.NameWidth,view.ScrollX);
        Range(VScroll,end+18,H-Doc.PlotTop,view.ScrollY);
        view.ScrollX=(float)HScroll.Value;
        view.ScrollY=(float)VScroll.Value;
        Surface.InvalidateVisual();
    }

    internal void Zoom(float scale,float pivot)
    {
        var x=Math.Max(pivot,Doc.NameWidth)-Doc.NameWidth;
        view.ScrollX=(view.ScrollX+x)*scale/view.Scale-x;
        fitWidth=false;
        view.Scale=scale;
        LayoutCanvas();
        ToolState();
    }
    bool fitWidth;
    void Fit()
    {
        view.ScrollX=0;
        Zoom(Math.Max(5,W-Doc.NameWidth-28)/(float)Doc.Duration,Doc.NameWidth);
        fitWidth=true;
        VScroll.Value=0;
    }

    internal void Info(string msg) => Status.Text=msg;
}
