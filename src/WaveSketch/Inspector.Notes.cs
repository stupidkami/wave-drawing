using System.Windows;
using static WaveSketch.Lang;
namespace WaveSketch;

public sealed partial class Inspector
{
    void NoteSettings(Diagram d, Note n)
    {
        Title(MainWindow.ToolLabel(n.Kind));
        bool interval = n.Kind is Tool.Setup or Tool.Hold;
        bool line = n.Kind is Tool.Break or Tool.Marker;
        if (interval)
        {
            Check("自动显示时间差", () => n.Auto, b => n.Auto = b);
            Readout("当前标注", () => n.Label(d));
        }
        if (n.Kind != Tool.Break)
        {
            int limit = n.Kind == Tool.Text ? 5 : 3;
            Input(interval ? "自定义标签" : "标注文字", () => n.Text, text =>
            {
                n.Text = text;
                if (interval) n.Auto = false;
            }, "text", s => s.Count(c => c=='\n') < limit, T("最多 {0} 行", limit), limit);
            if (interval) Hint("输入文字可切换到自定义标签。");
            Hint("Shift + Enter 换行，t_{su} 为下标，x^{2} 为上标。");
            Number("字号", () => (decimal)n.Size, x => n.Size = (float)x, 6, 96);
        }

        if (line)
        {
            Input(T("时刻 ({0})", d.Unit), () => $"{n.A.Time:0.######}", s => n.A.Time=decimal.Parse(s), "time",
                s => decimal.TryParse(s,out var t) && t>=0 && t<=d.Duration && !n.Conflicts(d,t),
                n.Kind==Tool.Marker ? "超出画布或已有同位置的标记线。" : "超出画布范围。");
            Choice(n.Kind == Tool.Break ? "作用范围" : "终止行",
                ["所有行", .. d.Rows.Select((r, i) => $"{i + 1} · {r.Name}")],
                d.Rows.FindIndex(r => r.Id == n.Scope) + 1,
                i => n.Scope = i == 0 ? null : d.Rows[i - 1].Id);
            if (n.Kind == Tool.Marker)
                Check("隐藏穿过总线的部分", () => n.HideBehindBus, b => n.HideBehindBus = b);
        }
        else if (n.Kind == Tool.Text)
            TextAttachment(d,n);
        else
        {
            Check("端点吸附跳变沿", () => n.SnapToEdges, b =>
            {
                n.SnapToEdges = b;
                if (b) return;
                n.Release(d,n.A);
                n.Release(d,n.B);
                send("refresh");
            });
            if (interval)
            {
                Section("测量括号");
                Choice("箭头方向", ["向外", "向内", "外置", "无箭头"], (int)n.Arrows, i=>n.Arrows=(MeasureStyle)i,true);
                if (n.Arrows==MeasureStyle.Outside)
                    Number("尾线长度", ()=>(decimal)n.Tail, x=>n.Tail=(float)x,1,500);
                Choice("水平连线", ["实线","虚线","无连线"], !n.Connector ? 2 : n.Dashed==true ? 1 : 0,
                    i=>{ n.Connector=i!=2; n.Dashed=i==1; });
                Number("括号偏移", () => (decimal)n.Height, x => n.Height = (float)x, -10000, 10000);
                CheckPair(("起点竖线",()=>n.StartCap,b=>n.StartCap=b),
                          ("终点竖线",()=>n.EndCap,b=>n.EndCap=b));
                Check("水平刻痕",()=>n.Ticks,b=>n.Ticks=b);
            }
            if (n.Kind==Tool.Group)
            {
                Section("分组方向");
                Choice("括号方向",["自动","横向时间段","纵向信号组"], (int)n.Axis, i=>n.Axis=(BraceAxis)i);
                Number("括号深度",()=>(decimal)n.BraceDepth, x=>n.BraceDepth=(float)x,1,100);
                Check("反转括号方向",()=>n.FlipSide,b=>n.FlipSide=b);
            }
            else if (!interval || n.Arrows!=MeasureStyle.None)
            {
                CheckPair(("起点箭头",()=>n.StartHead ?? interval,b=>n.StartHead=b),
                          ("终点箭头",()=>n.EndHead,b=>n.EndHead=b));
                Number("箭头大小",()=>(decimal)n.HeadSize, x=>n.HeadSize=(float)x,1,50);
            }
            if (n.Kind==Tool.Curve) CurveSettings(d,n);
        }
        if (n.Kind!=Tool.Text)
        {
            Section("线条与颜色");
            Swatches("线条颜色", () => n.Color, s => n.Color = s);
            if (!interval)
                Check("虚线",()=>n.Dashed ?? n.Kind==Tool.Marker, b=>n.Dashed=b);
            Number("线宽", ()=>(decimal)(n.Stroke??d.AnnotationStroke),x=>n.Stroke=(float)x,.25m,20);
            Buttons(("继承全图线宽",()=>{apply(()=>n.Stroke=null);Preview();}));
        }
        if (n.Kind!=Tool.Break)
        {
            Section("文字样式",n.Kind==Tool.Text);
            if (n.Kind==Tool.Text) Swatches("颜色",()=>n.Color,s=>n.Color=s);
            else Swatches("文字颜色",()=>n.TextColor,s=>n.TextColor=s,"textColor");
            CheckPair(("粗体",()=>n.Bold,b=>n.Bold=b), ("斜体",()=>n.Italic,b=>n.Italic=b));
            Check("遮盖文字下的线条",()=>n.Opaque,b=>n.Opaque=b);
            Number("水平偏移", () => (decimal)n.Dx, x => n.Dx = (float)x, -10000, 10000);
            Number("垂直偏移", () => (decimal)n.Dy, x => n.Dy = (float)x, -10000, 10000);
            Buttons(("复位文字偏移",()=>{apply(()=>n.Dx=n.Dy=0);Preview();}));
        }
        if (!line && n.Kind!=Tool.Text)
        {
            Endpoint("起点", () => n.A, "time");
            Endpoint("终点", () => n.B, "end");
        }
        group=this;
        Buttons(("删除标注",()=>send("delete")));

        void Endpoint(string title, Func<Anchor> get, string key)
        {
            Section(title,false);
            if (get().RowId is not null)
            {
                Readout("吸附位置", () => $"{get().When(d):0.######} {d.Unit}");
                Buttons(("解除吸附", () =>
                {
                    apply(() => n.Release(d,get()));
                    send("refresh");
                }));
            }
            else
            {
                Number(T("时刻 ({0})", d.Unit), () => get().Time, x => get().Time = x, 0, d.Duration, key);
                Number("垂直位置", () => (decimal)get().Y, x => get().Y=(float)x, -10000, 1_000_000);
            }
        }
    }

    void CurveSettings(Diagram d, Note n)
    {
        Section("贝塞尔控制点");
        Number("起点侧 X", ()=>(decimal)n.Handles().X, x=>Update(x:(float)x), -10000, 10000);
        Number("起点侧 Y", ()=>(decimal)n.Handles().Y, y=>Update(y:(float)y), -10000, 10000);
        Number("终点侧 X", ()=>(decimal)n.Handles().X2, x=>Update(x2:(float)x), -10000, 10000);
        Number("终点侧 Y", ()=>(decimal)n.Handles().Y2, y=>Update(y2:(float)y), -10000, 10000);
        Buttons(("复位控制点",()=>{apply(()=>n.ResetHandles(d));Preview();}));
        void Update(float? x=null,float? y=null,float? x2=null,float? y2=null)
        {
            var h=n.Handles();
            n.SetHandles(x??h.X,y??h.Y,x2??h.X2,y2??h.Y2);
        }
    }

    void TextAttachment(Diagram d, Note n)
    {
        Section("位置");
        int index = n.Fixed ? 1 : n.A.RowId==null ? 0 : 2+d.Rows.FindIndex(r=>r.Id==n.A.RowId);
        Choice("附着对象", ["画布","固定在屏幕",..d.Rows.Select((r,i)=>$"{i+1} · {r.Name}")],index, i=>
        {
            var v=((MainWindow)Window.GetWindow(this)).view;
            float x=n.Fixed?n.FixedX:v.X(d,n.A.Time);
            float y=n.Fixed?n.FixedY:d.PlotTop-v.ScrollY+n.A.Top(d);
            n.Fixed=i==1;
            if (n.Fixed)
            {
                n.FixedX=x; n.FixedY=y;
                n.A=new Anchor();
            }
            else
            {
                n.A=new Anchor
                {
                    RowId=i<2?null:d.Rows[i-2].Id, RowOnly=i>=2,
                    Time=Math.Clamp(v.Time(d,x),0,d.Duration),
                    Y=i<2?Math.Max(0,y-d.PlotTop+v.ScrollY):0
                };
            }
        },true);
        if (n.Fixed)
        {
            Number("屏幕 X",()=>(decimal)n.FixedX,x=>n.FixedX=(float)x,0,100000);
            Number("屏幕 Y",()=>(decimal)n.FixedY,y=>n.FixedY=(float)y,0,100000);
        }
        else
        {
            Number(T("时刻 ({0})", d.Unit),() => n.A.Time,x => n.A.Time=x,0,d.Duration,"time");
            Number(n.A.RowId==null?"垂直位置":"距行中心",()=>(decimal)n.A.Y,y=>n.A.Y=(float)y,-10000,1000000);
        }
    }
}
