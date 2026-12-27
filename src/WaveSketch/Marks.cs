using SkiaSharp;
using static WaveSketch.Lang;

namespace WaveSketch;

public partial class MainWindow
{
    Anchor FreePoint(float x, float y) => new()
    {
        Time = AtX(x), Y = y - Doc.PlotTop + view.ScrollY
    };

    Anchor PointAt(float x,float y) => tool is Tool.Text or Tool.Break or Tool.Marker || Control
        ? FreePoint(x,y) : Edit.Locate(Doc,view,x,y);

    void Place(float x,float y,bool shift)
    {
        Anchor p = PointAt(x,y);
        if (tool is Tool.Text or Tool.Break or Tool.Marker)
        {
            int i = IndexAt(y);
            AddNote(new()
            {
                Kind = tool, A = p, Text = tool==Tool.Text ? T("文字") : "",
                Fixed = tool==Tool.Text && (x<Doc.NameWidth || y<Doc.PlotTop),
                FixedX=x, FixedY=y,
                Scope = tool==Tool.Break && shift && i>=0 && i<Doc.Rows.Count ? Doc.Rows[i].Id : null
            });
        }
        else if (first==null)
        {
            first=p;
            Info(T("单击终点完成标注  ·  Ctrl 暂停吸附  ·  Esc 取消"));
            Surface.InvalidateVisual();
        }
        else AddNote(Pair(first,p));
    }

    Note Pair(Anchor a,Anchor b)
    {
        var note = new Note
        {
            Kind = tool, A = a, B = b, SnapToEdges = Doc.Magnet,
            Height = Math.Abs(a.Top(Doc)-b.Top(Doc)) < Doc.Height
               ? (a.Top(Doc)>Doc.Height+18 ? -Doc.Height : Doc.Height) : 0
        };
        if (tool == Tool.Curve) note.ResetHandles(Doc);
        if (tool == Tool.Group)
        {
            float span = Math.Abs(view.X(Doc,a.When(Doc)) - view.X(Doc,b.When(Doc)));
            note.Axis = span >= Math.Abs(a.Top(Doc)-b.Top(Doc)) ? BraceAxis.Horizontal : BraceAxis.Vertical;
            if (note.Axis == BraceAxis.Vertical)
            {
                foreach(var point in new[]{a,b})
                {
                    if (point.RowId != null) continue;
                    var index = (int)Math.Floor(point.Y/Doc.Pitch);
                    if (index<0 || index>=Doc.Rows.Count) continue;
                    point.RowId = Doc.Rows[index].Id;
                    point.RowOnly = true;
                    point.Y -= (index+.5f)*Doc.Pitch;
                }
            }
        }
        return note;
    }

    void AddNote(Note n)
    {
        Run("Select");
        var match = n.Kind == Tool.Marker ? Doc.Notes.FirstOrDefault(other => other.Kind == Tool.Marker && other.A.Time == n.A.Time) : null;
        if (match == null) Change(()=>Doc.Notes.Add(n));
        pick = new(Part.Note, Id:(match ?? n).Id);
        Refresh(n.Kind == Tool.Text ? "text" : "");
    }

    void DragNote(float x,float y,float dx,float dy)
    {
        var n = CurrentNote!;
        var start = original!;
        Anchor Target() => n.SnapToEdges ? PointAt(x,y) : FreePoint(x,y);
        switch(drag)
        {
            case "a": n.A=hover=Target();break;
            case "b": n.B=hover=Target();break;
            case "control":
            case "control2":
                var (x1,y1,x2,y2) = start.Handles();
                if (drag=="control") n.SetHandles(x1+dx,y1+dy,x2,y2);
                else n.SetHandles(x1,y1,x2+dx,y2+dy);
                break;
            case "height": n.Height=start.Height+dy;break;
            case "label": n.Dx=start.Dx+dx;n.Dy=start.Dy+dy;break;
            case "body" when n.Kind is Tool.Marker or Tool.Break:
                if (!n.Conflicts(Doc,AtX(x))) n.A=new(){Time=AtX(x)};
                break;
            case "body" when n.Kind is Tool.Setup or Tool.Hold:
                n.Height=start.Height+dy;break;
            default:
                Anchor ShiftPoint(Anchor p) => new()
                {
                    Time=Edit.Snap(Doc,p.When(Doc)+(decimal)(dx/view.Scale)),Y=p.Top(Doc)+dy
                };
                n.A=ShiftPoint(start.A);
                n.B=ShiftPoint(start.B);
                break;
        }
    }

    void DrawPreview(SKCanvas c)
    {
        if (hover==null) return;
        if (first!=null) Painter.Preview(c,Doc,view,W,H,dark,Pair(first,hover));
        using var paint=new SKPaint {Color=hover.RowId==null?new SKColor(110,140,178):new SKColor(20,120,255),IsAntialias=true};
        c.DrawCircle(view.X(Doc,hover.When(Doc)),Doc.PlotTop+hover.Top(Doc)-view.ScrollY,hover.RowId==null?3:6,paint);
    }

    void Nudge(Note n,float dx,float dy)
    {
        Change(()=>{
            if (n.Kind is Tool.Break or Tool.Marker)
            {
                var t = Math.Clamp(n.A.Time+(decimal)(dx/view.Scale),0,Doc.Duration);
                if (!n.Conflicts(Doc,t)) n.A.Time=t;
            }
            else if (n.Kind is Tool.Setup or Tool.Hold or Tool.Text || n.A.RowId!=null || n.B.RowId!=null)
            {
                n.Dx+=dx;
                n.Dy+=dy;
            }
            else foreach (var a in new[]{n.A,n.B})
            {
                a.Time=Math.Clamp(a.Time+(decimal)(dx/view.Scale),0,Doc.Duration);
                a.Y+=dy;
            }
        });
        Props.Preview();
    }
}
