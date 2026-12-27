using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using static WaveSketch.Lang;

namespace WaveSketch;

public partial class MainWindow
{
    record Entry(string Key,string Name,Button Button,Border Box,TextBlock? Label);
    TextBlock zoomText = null!;
    readonly List<Entry> items=[];
    readonly Dictionary<string,Button> buttons=[];
    static readonly Dictionary<string,string> Icons = new(){
        ["save"]="M3,3 H16 L20,7 V19 H3 Z M7,3 V9 H15 V3 M7,19 V13 H16 V19",
        ["find"]="M9,2 A7,7 0 1 0 9.01,2 M14,14 L20,20",
        ["fit"]="M2,8 V4 H7 M15,4 H20 V8 M20,14 V18 H15 M7,18 H2 V14 M6,11 H16 M9,8 L6,11 L9,14 M13,8 L16,11 L13,14",
        ["panel"]="M2,4 H20 V18 H2 Z M13,4 V18 M16,8 H17 M16,11 H17",
        ["grid"]="M3,3 H19 V19 H3 Z M3,11 H19 M11,3 V19",
        ["measure"]="M2,6 V16 M20,6 V16 M2,11 H20 M6,7 V9 M11,5 V9 M16,7 V9",
        ["Select"]="M4,2 L19,12 L12,13 L8,20 Z",
        ["Text"]="M3,6 V3 H19 V6 M11,3 V19 M7,19 H15",
        ["clock"]="M1,16 H5 V5 H11 V16 H17 V5 H21",
        ["signal"]="M1,16 H7 V6 H15 V16 H21",
        ["bus"]="M1,5 H8 L14,17 H21 M1,17 H8 L14,5 H21",
        ["separator"]="M2,5 H20 M2,11 H6 M9,11 H13 M16,11 H20 M2,17 H20",
        ["Arrow"]="M2,18 L19,4 M11,4 H19 V12",
        ["Curve"]="M2,17 C17,17 5,5 20,5 M15,1 L20,5 L15,9",
        ["Setup"]="M2,5 V17 M20,5 V17 M2,11 H20 M7,7 L3,11 L7,15 M15,7 L19,11 L15,15",
        ["Hold"]="M3,4 V18 M3,11 H19 M14,6 L19,11 L14,16",
        ["Break"]="M10,2 L5,9 L10,13 L5,20 M17,2 L12,9 L17,13 L12,20",
        ["Marker"]="M5,3 H17 L11,9 Z M11,9 V13 M11,16 V20",
        ["Group"]="M15,2 Q11,2 11,6 Q11,11 6,11 Q11,11 11,16 Q11,20 15,20",
        ["undo"]="M9,4 L3,10 L9,16 M4,10 H14 Q20,10 19,18",
        ["redo"]="M13,4 L19,10 L13,16 M18,10 H8 Q2,10 3,18",
        ["minus"]="M3,11 H19",["plus"]="M3,11 H19 M11,3 V19",
        ["export"]="M11,2 V14 M6,9 L11,14 L16,9 M3,14 V19 H19 V14",
        ["settings"]="M2,6 H8 M13,6 H20 M2,16 H11 M16,16 H20 M8,3 H13 V9 H8 Z M11,13 H16 V19 H11 Z",
        ["theme"]="M15,3 A9,9 0 1 0 20,14 A8,8 0 0 1 15,3 Z",
        ["help"]="M11,2 A9,9 0 1 0 11.01,2 M8,8 C8,4 16,5 14,9 Q11,11 11,13 M11,16 V16.5"
    };

    static Canvas Symbol(string key,Button owner)
    {
        var shape=new Path {Data=Geometry.Parse(Icons[key]),StrokeThickness=1.85,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,RenderTransform=new ScaleTransform(.82,.82)};
        shape.SetBinding(Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){Source=owner});
        var icon=new Canvas{Width=18,Height=18,VerticalAlignment=VerticalAlignment.Center};
        icon.Children.Add(shape);
        return icon;
    }

    void BuildTools()
    {
        void Item(Panel host,string key,string description,string title="",bool split=false)
        {
            var wrap=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            var b=new Button{Content=wrap,MinWidth=32,Height=32,Padding=new(7,0,7,0),ToolTip=description,
                BorderThickness=new(0),Focusable=false};
            if(key=="export"){
                b.Style=(Style)FindResource("Primary");
                b.Padding=new(12,0,12,0);
            }else b.Background=Brushes.Transparent;
            if(Icons.ContainsKey(key))wrap.Children.Add(Symbol(key,b));
            TextBlock? label=null;
            if(title!=""){
                label=new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,Margin=new(wrap.Children.Count>0?5:0,0,0,0)};
                wrap.Children.Add(label);
                if(key=="zoom"){
                    zoomText=label;
                    label.Width=65;
                    label.TextAlignment=TextAlignment.Center;
                    b.Padding=new(1,0,1,0);
                }
            }
            AutomationProperties.SetName(b,description);
            ToolTipService.SetInitialShowDelay(b,300);
            b.Click+=(_,_)=>{Surface.Focus();ActionFor(key,b);};
            var box=new Border{Child=b,Padding=new(split?8:0,0,0,0),Margin=new(split?8:1,0,1,0),BorderThickness=new(split?1:0,0,0,0),VerticalAlignment=VerticalAlignment.Center};
            box.SetResourceReference(Border.BorderBrushProperty,"Line");
            if(host==Commands)items.Add(new(key,description,b,box,label));
            buttons[key]=b;
            host.Children.Add(box);
        }
        Item(FileTools,"file",T("文件"),T("文件 ▾"),true);
        Item(FileTools,"save",T("保存")+"  Ctrl+S");
        Item(FileTools,"undo",T("撤销  Ctrl+Z"),split:true);
        Item(FileTools,"redo",T("重做  Ctrl+Y"));
        Item(Actions,"find",T("查找信号")+"  Ctrl+F",T("查找信号"));
        Item(Actions,"settings",T("全图设置"),split:true);
        Item(Actions,"theme",T("切换深浅主题"));
        Item(Actions,"help",T("操作说明  F1"));
        Item(Actions,"export",T("导出与复制"),T("导出 ▾"),true);

        Item(Commands,"Select",T("选择与拖动  Esc"),T("选择"));
        Item(Commands,"clock",T("添加时钟"),T("时钟"),true);
        Item(Commands,"signal",T("添加信号"),T("信号"));
        Item(Commands,"bus",T("添加总线"),T("总线"));
        Item(Commands,"separator",T("添加分隔行"),T("分隔"));
        Item(Commands,"Text",T("放置文字"),T("文字"),true);
        Item(Commands,"Arrow",T("直箭头"),T("箭头"));
        Item(Commands,"Curve",T("贝塞尔曲线"),T("曲线"));
        Item(Commands,"Setup",T("建立时间"),T("建立"),true);
        Item(Commands,"Hold",T("保持时间"),T("保持"));
        Item(Commands,"Marker",T("标记线"),T("标记"));
        Item(Commands,"Break",T("时间断点 · Shift 单行"),T("断点"));
        Item(Commands,"Group",T("分组括号"),T("分组"));
        Item(Commands,"measure",T("测量时间差")+"  M",T("测量"),true);
        Item(Commands,"more",T("更多工具"),T("更多 ▾"));

        Item(ViewTools,"grid",T("显示时间网格")+"  G");
        Item(ViewTools,"minus",T("缩小  −"),split:true);
        Item(ViewTools,"zoom",T("缩放比例"),"100% ▾");
        Item(ViewTools,"plus",T("放大  +"));
        Item(ViewTools,"fit",T("适合全图")+"  F");
        Item(ViewTools,"panel",T("显示或隐藏属性栏")+"  F4",split:true);

        foreach(var key in new[]{"clock","signal","bus"}){
            var starter=new Button{Margin=new(4,0,4,0),Height=38};
            var content=new StackPanel{Orientation=Orientation.Horizontal};
            content.Children.Add(Symbol(key,starter));
            content.Children.Add(new TextBlock{Text=(string)buttons[key].ToolTip,Margin=new(7,0,0,0),VerticalAlignment=VerticalAlignment.Center});
            starter.Content=content;
            if(key=="clock")starter.Style=(Style)FindResource("Primary");
            starter.Click+=(_,_)=>{Surface.Focus();Run(key);};
            Starters.Children.Add(starter);
        }
    }

    internal void RebuildTools()
    {
        items.Clear();
        buttons.Clear();
        foreach(var host in new Panel[]{FileTools,Actions,Commands,ViewTools,Starters,CompactActions})host.Children.Clear();
        BuildTools();
        LayoutHeader();
        ArrangeTools();
        ToolState();
    }

    // Prefer removing secondary labels to hiding tools. Only overflow at very narrow widths.
    void ArrangeTools()
    {
        double available=CommandSpace.ActualWidth;
        var more=items[^1];
        var constraint=new Size(double.PositiveInfinity,double.PositiveInfinity);
        foreach(var item in items){
            item.Box.Visibility=Visibility.Visible;
            item.Label!.Visibility=Visibility.Visible;
            item.Label.Measure(constraint);
        }
        double Wanted(Entry item){
            var b=item.Box;
            double icon=Icons.ContainsKey(item.Key)?18:0;
            double title=item.Label!.Visibility==Visibility.Visible?item.Label.DesiredSize.Width:0;
            return Math.Max(item.Button.MinWidth,icon+title+item.Button.Padding.Left+item.Button.Padding.Right)
                +b.BorderThickness.Left+b.Padding.Left+b.Margin.Left+b.Margin.Right;
        }
        double used=items[..^1].Sum(Wanted);
        foreach(var key in new[]{"Group","Break","Marker","Curve","Arrow","Text","separator","Select","Hold","Setup","measure","bus","signal","clock"}){
            if(used<=available)break;
            var item=items.First(i=>i.Key==key);
            used-=Wanted(item);
            item.Label!.Visibility=Visibility.Collapsed;
            used+=Wanted(item);
        }
        if(used<=available){more.Box.Visibility=Visibility.Collapsed;return;}
        used+=Wanted(more);
        for(int i=items.Count-2;i>0 && used>available;i--){
            used-=Wanted(items[i]);
            items[i].Box.Visibility=Visibility.Collapsed;
        }
    }

    void ToolState()
    {
        buttons["undo"].IsEnabled=history.CanUndo;
        buttons["redo"].IsEnabled=history.CanRedo;
        zoomText.Text=$"{view.Scale/0.6f:0.##}% ▾";
        ToolName.Text=measuring?T("测量"):ToolLabel(tool);
        void Active(string key,bool active){
            var b=buttons[key];
            if(active)b.SetResourceReference(BackgroundProperty,"Soft");else b.Background=Brushes.Transparent;
            b.SetResourceReference(ForegroundProperty,active?"Accent":"Ink");
        }
        foreach(Tool t in Enum.GetValues<Tool>())Active(t.ToString(),!measuring && t==tool);
        Active("measure",measuring);
        Active("panel",InspectorPane.Visibility==Visibility.Visible);
        Active("grid",Doc.Grid);
        Active("find",SearchStrip.Visibility==Visibility.Visible);
        Welcome.Visibility=Doc.Rows.Count==0 && Doc.Notes.Count==0 && tool==Tool.Select && !measuring
            ? Visibility.Visible:Visibility.Collapsed;
    }

    static void Option(ContextMenu m,string label,Action action,string shortcut="",bool active=true)
    {
        var option=new MenuItem{Header=T(label),InputGestureText=shortcut,IsEnabled=active,Padding=new(8,5,8,5)};
        option.Click+=(_,_)=>action();
        m.Items.Add(option);
    }
    internal ContextMenu Menu(FrameworkElement owner)
    {
        var menu=new ContextMenu{
            PlacementTarget=owner, Placement=owner is Button?PlacementMode.Bottom:PlacementMode.MousePoint,
            FontFamily=FontFamily,FontSize=13,MaxHeight=SystemParameters.WorkArea.Height-32
        };
        menu.Resources.MergedDictionaries.Add(Resources);
        menu.Style=(Style)FindResource(typeof(ContextMenu));
        return menu;
    }

    void ActionFor(string key,Button btn)
    {
        if(key is not ("file" or "zoom" or "export" or "more")){Run(key);return;}
        ContextMenu m=Menu(btn);
        void O(string label,string command,string shortcut="") => Option(m,label,()=>Run(command),shortcut);
        switch(key){
            case "file":
                O("新建","new","Ctrl+N");O("打开工程…","open","Ctrl+O");O("保存","save","Ctrl+S");O("另存为…","saveas","Ctrl+Shift+S");
                m.Items.Add(new Separator());O("示例 · 建立时间","example"); O("示例 · 混合信号","mixed");
                m.Items.Add(new Separator());
                O("查找信号","find","Ctrl+F");O("全图设置","settings","");O("切换深浅主题","theme");
                O(compact?"双行工具栏":"单行工具栏","compact","F11");
                O("操作说明","help","F1");
                var language=new MenuItem{Header=T("语言")};
                foreach((string label,bool english) in new[]{("中文",false),("English",true)}){
                    var choice=new MenuItem{Header=label,IsChecked=Lang.English==english};
                    choice.Click+=(_,_)=>ApplyLanguage(english);
                    language.Items.Add(choice);
                }
                m.Items.Add(language);
                O("退出","quit");break;
            case "export":
                O("PNG   ·   原始尺寸","png1");O("PNG   ·   2 倍","png2");O("PNG   ·   4 倍","png4");O("SVG   ·   矢量图","svg");O("PDF   ·   矢量文档","pdf");
                m.Items.Add(new Separator());O("复制图片","copy","Ctrl+C");O("裁切与边距设置","cropSettings");break;
            case "zoom":
                var box=new TextBox{Text=$"{view.Scale/.6f:0.##}",Width=108,Margin=new(6),ToolTip=T("输入百分比，按 Enter 确认")};
                m.Items.Add(box);
                box.KeyDown+=(_,e)=>{if(e.Key==Key.Enter && float.TryParse(box.Text.TrimEnd('%'),out float value)&&value is >=.01f and <=10000){Zoom(value*.6f,W/2);m.IsOpen=false;Surface.Focus();}};
                foreach(int p in new[]{25,50,75,100,150,200,300,400})Option(m,$"{p}%",()=>Zoom(p*.6f,W/2));
                O("适合全图","fit","F");O("复位","reset","0");break;
            case "more":
                foreach(var item in items.Where(i=>i.Key!="more" && i.Box.Visibility==Visibility.Collapsed))
                    Option(m,item.Name,()=>Dispatcher.InvokeAsync(()=>ActionFor(item.Key,btn)),"",item.Button.IsEnabled);
                break;
        }
        m.IsOpen=true;
    }
}
