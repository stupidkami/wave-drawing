using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SkiaSharp;
using static WaveSketch.Lang;
namespace WaveSketch;

public partial class MainWindow
{
    string drag="";
    bool moved;
    float startX,startY,sx,sy;
    decimal startPhase;
    Note? original;
    Anchor? first,hover;
    Guid editableNote;
    static bool Shift => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
    static bool Control => Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
    static bool Alt => Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
    int IndexAt(float y) => (int)MathF.Floor((y-Doc.PlotTop+view.ScrollY)/Doc.Pitch);
    decimal AtX(float x) => Edit.Snap(Doc,view.Time(Doc,x));

    void BindInput()
    {
        Surface.MouseDown+=(_,e)=>{
            var p=e.GetPosition(Surface);
            Surface.Focus();
            if(e.ChangedButton==MouseButton.Right) Context((float)p.X,(float)p.Y);
            else Down((float)p.X,(float)p.Y,e.ClickCount==2,Alt,Shift,e.ChangedButton==MouseButton.Middle||Keyboard.IsKeyDown(Key.Space));
            e.Handled=true;
        };
        Surface.MouseMove+=(_,e)=>{var p=e.GetPosition(Surface);MovePointer((float)p.X,(float)p.Y,Alt);};
        Surface.MouseUp+=(_,e)=>{if(e.ChangedButton!=MouseButton.Right)Up();};
        Surface.LostMouseCapture+=(_,_)=>{if(drag!="")CancelGesture();};
        Surface.MouseLeave+=(_,_)=>{HideTip();hover=null;measureHover=null;Surface.InvalidateVisual();TimeText.Text=T("时间  —");};
        Surface.MouseWheel+=(_,e)=>{
            HideTip();
            if(Control) Zoom(Math.Clamp(view.Scale*MathF.Pow(1.2f,e.Delta/120f),.006f,6000),(float)e.GetPosition(Surface).X);
            else if(Shift || VScroll.Maximum==0)HScroll.Value-=e.Delta*.75;
            else VScroll.Value-=e.Delta*.75;
            e.Handled=true;
        };
        PreviewKeyDown+=OnKey;
    }

    (Pick pick,string handle) Hit(float x,float y)
    {
        if(EffectHandle.At(Doc,view,pick) is { } handleAt &&
           Math.Abs(handleAt.X-x)<7 && Math.Abs(handleAt.Y-y)<6) return (pick,"effect");
        if(Doc.Crop>0 && Math.Abs(view.X(Doc,Doc.Crop)-x)<=5 && x>=Doc.NameWidth && y>=Doc.HeaderHeight) return (new(),"crop");
        var (note,handle)=Painter.HitNote(Doc,view,x,y);
        if (note?.Fixed==true) return (new(Part.Note,Id:note.Id),handle);
        if(y<Doc.PlotTop){
            // Notes may now reach above the ruler, so they win over the axis there.
            if(note!=null)return (new(Part.Note,Id:note.Id),handle);
            if(x<Doc.NameWidth || !Doc.ShowAxis || y<Doc.HeaderHeight)return (new(),"");
            int tick=(int)Math.Round(view.Time(Doc,x));
            return x>=Doc.NameWidth && tick>=0 && tick<=Doc.Duration && Math.Abs(view.X(Doc,tick)-x)<14
                ? (new(Part.Tick,Tick:tick),"") : (new(Part.Axis),"");
        }
        int i=IndexAt(y);
        Row? r=i>=0 && i<Doc.Rows.Count?Doc.Rows[i]:null;
        if(x<Doc.NameWidth)return r==null?(new(),""):(new(Part.Row,r.Id),"row");
        if(note!=null && (editableNote==note.Id || handle=="label" || handle=="height" || note.Kind is Tool.Break or Tool.Marker))
            return (new(Part.Note,Id:note.Id),handle);
        decimal t=view.Time(Doc,x);
        if(r!=null && t<=Doc.Duration){
            if(r.Kind is RowKind.Signal or RowKind.Bus){
                var edge=r.Edges.MinBy(e=>Math.Abs(e.Time-t));
                if(edge!=null && Math.Abs(view.X(Doc,edge.Time)-x)<=6)return (new(Part.Edge,r.Id,edge.Id),"edge");
            }
            if(note==null || (r.Kind==RowKind.Clock && handle is "a" or "b")){
                if(r.Kind==RowKind.Clock && r.Wave==ClockWave.Square)
                {
                    var edge=Edit.ClockAnchor(r,t);
                    if(Math.Abs(view.X(Doc,edge.When(Doc))-x)<=5)
                        return (new(Part.ClockEdge,r.Id,Cycle:edge.Cycle,Falling:edge.Falling),"clock");
                }
                return r.Kind switch {
                    RowKind.Clock=>(new(Part.Row,r.Id),"clock"),
                    RowKind.Separator=>(new(Part.Row,r.Id),""),
                    _=>(new(Part.Segment,r.Id,r.At(t).Id),"")
                };
            }
        }
        return note==null?(new(),""):(new(Part.Note,Id:note.Id),handle);
    }

    Level ValueAt(Row r,float y,bool alt)
    {
        if(r.Kind==RowKind.Bus)return alt?Level.Z:Level.HL;
        if(alt)return Level.HL;
        var dy=y-view.Y(Doc,Doc.Rows.IndexOf(r));
        return dy < -Doc.Pitch/6?Level.High:dy>Doc.Pitch/6?Level.Low:Level.Z;
    }

    void DrawAt(Row row,decimal time,Level value)
    {
        Segment? seg=null;
        Change(()=>seg=Edit.Draw(Doc,row,time,value));
        pick=seg==null?new(Part.Row,row.Id):new(Part.Segment,row.Id,seg.Id);
        Refresh(row.Kind==RowKind.Bus && value==Level.HL?"text":"");
    }

    internal void Down(float x,float y,bool twice=false,bool alt=false,bool shift=false,bool pan=false)
    {
        HideTip();
        startX=x;startY=y;
        moved=false;
        if(pan){
            drag="pan";sx=view.ScrollX;sy=view.ScrollY;
            Surface.CaptureMouse();Surface.Cursor=Cursors.ScrollAll;return;
        }
        if(measuring){PlaceCursor(x,y);return;}
        if(tool!=Tool.Select){
            if(tool==Tool.Text || (x>=Doc.NameWidth && y>=Doc.PlotTop)) Place(x,y,shift);
            return;
        }
        (pick,drag)=Hit(x,y);
        editableNote=pick.Part==Part.Note ? pick.Id : Guid.Empty;
        if(twice && drag!="effect" && pick.Part is Part.Edge or Part.Segment){
            drag="";
            if(pick.Part==Part.Edge)Run("delete");
            else DrawAt(CurrentRow!,AtX(x),ValueAt(CurrentRow!,y,alt));
            return;
        }
        string focus=pick.Part switch{
            Part.Segment when CurrentRow!.Kind==RowKind.Bus=>"text",
            Part.Tick=>"text",
            Part.Note when twice=>"text",
            _=>""
        };
        Refresh(focus);
        if(drag=="")return;
        if(drag=="clock")startPhase=CurrentRow!.Phase;
        if(pick.Part==Part.Note) original=CurrentNote!.Copy();
        if(Mouse.LeftButton==MouseButtonState.Pressed)Surface.CaptureMouse();
    }

    internal void MovePointer(float x,float y,bool alt=false)
    {
        var t=AtX(x);
        TimeText.Text=T("时间  {0} {1}",t.ToString("0.######"),Doc.Unit);
        if(drag==""){
            if(measuring){MoveCursor(x,y);return;}
            if(tool!=Tool.Select){
                hover=PointAt(x,y);
                Surface.Cursor=Cursors.Cross;
                Surface.InvalidateVisual();
            }else {Describe(x,y,alt);Surface.InvalidateVisual();}
            return;
        }
        float dx=x-startX,dy=y-startY;
        if(drag=="pan"){
            HScroll.Value=sx-dx;VScroll.Value=sy-dy;return;
        }
        if(!moved){
            if(drag=="row" ? Math.Abs(dy)<5 : Math.Abs(dx)<3 && Math.Abs(dy)<3)return;
            history.Begin();moved=true;
        }
        switch(drag){
            case "row":
                Surface.Cursor=Cursors.SizeNS;
                if(y<Doc.PlotTop+10)VScroll.Value-=Doc.Pitch/3;
                else if(y>H-10)VScroll.Value+=Doc.Pitch/3;
                int target=Math.Clamp(IndexAt(y),0,Doc.Rows.Count-1);
                var moving=CurrentRow!;
                if(Doc.Rows[target]!=moving){
                    Doc.Rows.Remove(moving);
                    Doc.Rows.Insert(target,moving);
                }
                ShowTip(x,y,T("移动到第 {0} 行",target+1));
                break;
            case "effect":
                EffectHandle.Drag(Doc,view,pick,x);break;
            case "crop":
                Doc.Crop=Math.Max(.000001m,t);
                ShowTip(x,y,T("裁切  {0} {1}",Doc.Crop.ToString("0.######"),Doc.Unit));break;
            case "edge":
                var row=CurrentRow!;
                var edge=row.Find(pick.Id);
                Edit.Move(row,edge,t,Doc.Duration);
                ShowTip(x,y,$"{edge.Time:0.######} {Doc.Unit}");break;
            case "clock":
                var clk=CurrentRow!;
                clk.Phase=startPhase+(decimal)(dx/view.Scale)*360/clk.Period;
                ShowTip(x,y,$"{(clk.Phase%360+360)%360:0.##}°");break;
            default:DragNote(x,y,dx,dy);break;
        }
        Props.Preview();
        Surface.InvalidateVisual();
    }

    internal void Up()
    {
        if(drag=="")return;
        bool nameClick=drag=="row" && !moved;
        drag="";Surface.ReleaseMouseCapture();
        Surface.Cursor=Cursors.Arrow;HideTip();
        if(nameClick)Refresh("name",false);
        if(moved){
            moved=false;hover=null;
            history.Commit();
            Refresh("",false);
        }
    }

    internal void CancelGesture()
    {
        measuring=false;
        measureA=measureB=measureHover=null;
        drag="";first=hover=null;
        editableNote=Guid.Empty;
        Surface.ReleaseMouseCapture();Surface.Cursor=Cursors.Arrow;HideTip();
        if(moved){moved=false;history.Cancel();Refresh();}
        tool=Tool.Select;ToolState();Surface.InvalidateVisual();
    }

    void DrawHandles(SKCanvas canvas)
    {
        void Triangle(float x,float y,SKColor color)
        {
            if(x<Doc.NameWidth || x>W || y<Doc.HeaderHeight)return;
            using var pen=new SKPaint { Color=color, IsAntialias=true };
            using var b=new SKPathBuilder();
            b.MoveTo(x-6,y-5);b.LineTo(x+6,y-5);b.LineTo(x,y+4);b.Close();
            using var shape=b.Detach();
            canvas.DrawPath(shape,pen);
        }
        if(Doc.Crop>0)Triangle(view.X(Doc,Doc.Crop),Doc.PlotTop-5,new SKColor(225,111,18));
        if(EffectHandle.At(Doc,view,pick) is { } h && h.Y>=Doc.PlotTop-5)Triangle(h.X,h.Y,new SKColor(29,123,245));
    }

    void ShowTip(float x,float y,string text)
    {
        Tip.Text=text;
        Hint.Visibility=Visibility.Visible;
        Hint.Measure(new(double.PositiveInfinity,double.PositiveInfinity));
        Canvas.SetLeft(Hint, Math.Max(0,Math.Min(x+13,W-Hint.DesiredSize.Width-4)));
        Canvas.SetTop(Hint,y+32<H?y+9:y-30);
    }
    void HideTip()=>Hint.Visibility=Visibility.Collapsed;
    void Describe(float x,float y,bool alt)
    {
        var (hit,handle)=Hit(x,y);
        Surface.Cursor=handle switch{"row"=>Cursors.Hand,"edge" or "clock" or "crop" or "effect"=>Cursors.SizeWE,""=>Cursors.Arrow,_=>Cursors.SizeAll};
        if(handle=="row"){ShowTip(x,y,T("单击改名 · 上下拖动排序"));return;}
        if(handle=="crop"){ShowTip(x,y,T("拖动调整导出范围"));return;}
        if(handle=="effect"){ShowTip(x,y,T("拖动调整过渡宽度"));return;}
        if(hit.Part==Part.ClockEdge){ShowTip(x,y,T("单击编辑此沿 · 拖动调整相位"));return;}
        if(hit.Part==Part.Edge){ShowTip(x,y,T("拖动调整 · 双击删除"));return;}
        if(hit.Part!=Part.Segment){HideTip();return;}
        var r=Doc.Rows[IndexAt(y)];
        var val=ValueAt(r,y,alt);
        var current=r.Find(hit.Id).Value;
        string message=val switch{
            Level.HL=>r.Kind==RowKind.Bus?T("总线分段"):T("HL 双轨"),
            Level.Z=>T("Z 高阻"),
            _ when current==val && Doc.Glitches=>val==Level.High?T("向下毛刺"):T("向上毛刺"),
            _=>val==Level.High?T("↑ 高电平"):T("↓ 低电平")
        };
        ShowTip(x,y,T("双击  {0}",message));
    }
}
