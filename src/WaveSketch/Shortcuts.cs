using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using static WaveSketch.Lang;
namespace WaveSketch;

public partial class MainWindow
{
    void OnKey(object sender,KeyEventArgs e)
    {
        var key=e.Key;
        if(key==Key.ImeProcessed)return;
        if(Control && key is Key.S or Key.O or Key.N){
            Props.CommitInput();
            CancelGesture();
            Run(key==Key.N?"new":key==Key.O?"open":Shift?"saveas":"save");e.Handled=true;return;
        }
        if(key==Key.F && Control && drag==""){ShowSearch();e.Handled=true;return;}
        if(SearchStrip.IsVisible && key==Key.Escape){CloseFind();e.Handled=true;return;}
        if(Query.IsKeyboardFocused && key==Key.Enter){FindRow(Shift?-1:1);e.Handled=true;return;}
        if(key==Key.F11){Run("compact");e.Handled=true;return;}
        if(key==Key.F4 && !Control && !Alt && Keyboard.FocusedElement is not ComboBox){TogglePanel();e.Handled=true;return;}
        if(Keyboard.FocusedElement is TextBoxBase or ComboBox)return;
        if(key==Key.Escape){Run("Select");Surface.Focus();e.Handled=true;return;}
        if(drag!="")return;
        if(Surface.IsKeyboardFocused && CurrentRow is Row row && key==Key.F2){
            pick=new(Part.Row,row.Id);Refresh("name");e.Handled=true;return;
        }
        string cmd=key switch{
            Key.Z when Control=>Shift?"redo":"undo",Key.Y when Control=>"redo",
            Key.C when Control=>"copy",
            Key.D when Control && CurrentRow!=null=>"duplicate",
            Key.F when !Control && !Alt=>"fit",
            Key.G when !Control && !Alt=>"grid",
            Key.M when !Control && !Alt=>"measure",
            Key.Delete or Key.Back=>"delete",
            Key.OemPlus or Key.Add=>"plus",Key.Subtract or Key.OemMinus=>"minus",
            Key.D0 or Key.NumPad0=>"reset", Key.F1=>"help", _=>""
        };
        if(cmd!=""){Run(cmd); e.Handled=true;return;}
        if(Surface.IsKeyboardFocused && CurrentNote is Note n && key is Key.Left or Key.Right or Key.Up or Key.Down){
            int step=Shift?10:1;
            Nudge(n,key==Key.Left?-step:key==Key.Right?step:0,key==Key.Up?-step:key==Key.Down?step:0);
            e.Handled=true;
        }
    }

    void Context(float x,float y)
    {
        CancelGesture();
        pick=Hit(x,y).pick;
        Refresh();
        var menu=Menu(Surface);
        void Add(string label,Action click,bool enabled=true)=>Option(menu,label,click,"",enabled);
        var time=AtX(x);
        var row=CurrentRow;
        if(row!=null){
            int i=Doc.Rows.IndexOf(row);
            void SelectRow(string focus){pick=new(Part.Row,row.Id);Refresh(focus);}
            if(pick.Part==Part.Edge)Add("删除跳变沿",()=>Run("delete"));
            if(pick.Part==Part.Segment){
                Add("编辑分段",()=>Refresh("text"));
                if(row.Kind==RowKind.Bus)
                    Add("在此处分段",()=>DrawAt(row,time,Level.HL));
                else{
                    Add("在此添加跳变",()=>DrawAt(row,time,row.At(time).Value==Level.High?Level.Low:Level.High));
                    Add("从此处设为高阻",()=>DrawAt(row,time,Level.Z));
                }
                if(row.Initial.Id!=pick.Id)Add("删除分段起始沿",()=>Run("delete"));
            }
            Add("重命名",()=>SelectRow("name"));Add("更改颜色",()=>SelectRow("color"));
            if(row.Kind is RowKind.Clock or RowKind.Signal)Add("反相",()=>Run("invert"));
            Add("复制行",()=>{rowCopy=JsonSerializer.Deserialize<Row>(JsonSerializer.Serialize(row));Info(T("已复制行  {0}",row.Name));});
            Add("复制一行",()=>Run("duplicate"));
            Add("上移",()=>Run("up"),i>0);Add("下移",()=>Run("down"),i<Doc.Rows.Count-1);
            Add("删除行",()=>{pick=new(Part.Row,row.Id);Run("delete");});
        }
        if(CurrentNote is Note n){
            if(n.Kind==Tool.Break && n.Scope!=null)
                Add("扩展到所有行",()=>{Change(()=>n.Scope=null);Refresh();});
            if(n.Kind!=Tool.Break)Add("编辑文字",()=>Refresh("text"));
            Add("删除标注",()=>Run("delete"));
        }
        if(rowCopy!=null)Add("粘贴行",()=>Run("pasteRow"));
        if(pick.Part==Part.Tick)Add("编辑刻度",()=>Refresh("text"));
        if(x>=Doc.NameWidth)Add("在此处添加标记线",()=>AddNote(new Note{Kind=Tool.Marker,A=new(){Time=time}}));
        menu.Items.Add(new Separator());
        Add("全图设置",()=>Run("settings"));
        Add("适合全图",Fit);
        Add("复制图片",()=>Run("copy"));
        menu.IsOpen=true;
    }
}
