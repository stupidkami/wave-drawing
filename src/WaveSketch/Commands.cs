using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static WaveSketch.Lang;
namespace WaveSketch;

public partial class MainWindow
{
    Row? rowCopy;
    internal void Run(string key)
    {
        if(key=="refresh"){ Refresh("",false);return; }
        if(Enum.TryParse<Tool>(key,out var next)){
            CancelGesture();
            tool=next;ToolState();
            Info(T(tool switch {
                Tool.Select=>"双击信号行绘制  ·  拖动边沿调整时间",
                Tool.Text=>"单击放置文字",
                Tool.Marker=>"单击放置标记线",
                Tool.Break=>"单击全部行  ·  Shift + 单击仅当前行",
                _=>"单击起点，再单击终点  ·  Esc 取消"
            }));
            return;
        }
        var row=CurrentRow;
        int index=row==null?-1:Doc.Rows.IndexOf(row);
        switch(key)
        {
            case "clock":case "signal":case "bus":case "separator":
                Run("Select");
                Change(()=>pick=new(Part.Row,Edit.Add(Doc,Enum.Parse<RowKind>(key,true)).Id));
                Refresh();
                VScroll.Value=VScroll.Maximum;
                return;
            case "new": if(Leave()) Replace(new(),null);return;
            case "open": var open=new OpenFileDialog{Filter=T("时序画板工程|*.wsketch|全部文件|*.*")};
                if(open.ShowDialog(this)==true)Open(open.FileName);return;
            case "save":case "saveas": Save(key=="saveas");return;
            case "find": ShowSearch();return;
            case "compact":forceCompact=!compact;LayoutHeader();return;
            case "cropSettings":Run("Select");pick=new();Refresh("crop");return;
            case "panel":TogglePanel();return;
            case "grid":Change(()=>Doc.Grid=!Doc.Grid);Props.Preview();return;
            case "measure":BeginMeasurement();return;
            case "mixed": if(Leave()){Replace(MixedExample.Create(),null);Fit();}return;
            case "example": if(Leave()){Replace(Projects.Example(),null);Fit();}return;
            case "quit":Close();return;
            case "png1":case "png2":case "png4":case "svg":case "pdf":case "copy":Export(key);return;
            case "minus":case "plus":Zoom(Math.Clamp(view.Scale*(key=="plus"?1.25f:.8f),.006f,6000),W*.55f);return;
            case "reset":Zoom(60,W*.55f);return;
            case "fit":Fit();return;
            case "settings":Run("Select");if(!InspectorPane.IsVisible)TogglePanel();pick=new();break;
            case "theme":
                ApplyTheme(!dark);return;
            case "help":
                MessageBox.Show(this,
                    T("添加时钟、信号、总线或分隔行。点击行名修改参数。\n\n")+
                    T("数字信号   双击上、中、下区域绘制 1、Z、0。Alt + 双击绘制 HL。\n双击已有边沿可删除。左右拖动边沿调整时间，拖动时钟改变相位。\n")+
                    T("总线   双击分段后直接输入，按 Enter 提交。Alt + 双击为高阻。\n")+
                    T("标注   选择工具后点击两个边沿。蓝点表示吸附。按 Esc 取消。\n")+
                    T("移动   中键拖动或按住空格拖动，Shift + 滚轮横移，Ctrl + 滚轮缩放。\n\n")+
                    T("Ctrl+N / O / S    新建 / 打开 / 保存      Ctrl+Shift+S    另存为\n")+
                    T("Ctrl+Z / Y    撤销 / 重做        Ctrl+C    复制图片        0    复位缩放\n\n")+
                    T("Ctrl+F 查找信号    M 测量时间差    F 适合全图    G 网格    F4 属性栏")+"\n\n"+
                    T("可从“文件 → 示例”打开一张带自动建立时间的时序图。"),T("时序画板  ·  操作说明"));return;
            case "undo":Run("Select");history.Undo();break;
            case "redo":Run("Select");history.Redo();break;
            case "marker":AddNote(new Note{Kind=Tool.Marker,A=new(){Time=pick.Tick}});return;
            case "duplicate":case "pasteRow":
                Change(()=>pick=new(Part.Row,Edit.Paste(Doc,key=="duplicate"?row!:rowCopy!,index<0?Doc.Rows.Count:index+1).Id));break;
            case "up":case "down":
            {
                int target=index+(key=="up"?-1:1);
                if(row==null || index<0 || target<0 || target>=Doc.Rows.Count)return;
                Change(()=>{var moved=Doc.Rows[index];Doc.Rows[index]=Doc.Rows[target];Doc.Rows[target]=moved;});
                break;
            }
            case "invert":Change(()=>Edit.Flip(row!));break;
            case "delete":
                Run("Select");
                Change(()=>{
                    switch(pick.Part){
                        case Part.Row:Edit.RemoveRow(Doc,row!);break;
                        case Part.Note:Doc.Notes.Remove(CurrentNote!);break;
                        case Part.Edge:case Part.Segment:
                            if(row!.Initial.Id!=pick.Id)Edit.RemoveEdge(Doc,row,row.Find(pick.Id));
                            else if(row.Kind==RowKind.Bus)row.Initial.Text="";
                            break;
                        case Part.Tick:Doc.Labels.Remove(pick.Tick);break;
                    }
                });
                pick=new();break;
        }
        Refresh();
    }

    internal void Replace(Diagram d,string? file)
    {
        CancelGesture();
        CloseFind();
        fitWidth=false;
        history.Reset(d);path=file;pick=new();
        TimeText.Text=T("时间  —");
        view.Scale=60;view.ScrollX=view.ScrollY=0;
        Refresh();
        Info(file==null?T("双击信号行绘制  ·  拖动边沿调整时间"):T("已打开 {0}",Path.GetFileName(file)));
    }

    const string ProjectFilter="时序画板工程 (*.wsketch)|*.wsketch";
    bool Leave()
    {
        Props.CommitInput();
        if(!history.Dirty)return true;
        var choice=MessageBox.Show(this,T("保存对当前工程的修改吗？\n选择“否”将放弃未保存的修改。"),T("时序画板"),MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
        return choice==MessageBoxResult.No || (choice==MessageBoxResult.Yes && Save(false));
    }

    internal void Open(string file)
    {
        try{
            var next=Projects.Load(file);
            if(Leave())Replace(next,file);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException){Report(ex);}
    }

    bool Save(bool ask)
    {
        Props.CommitInput();
        string? dest=path;
        if(ask || dest==null){
            var dialog=new SaveFileDialog{Filter=T(ProjectFilter),DefaultExt=".wsketch",FileName=Path.GetFileName(path)??T("时序图.wsketch")};
            if(dialog.ShowDialog(this)!=true)return false;
            dest=dialog.FileName;
        }
        try {
            Projects.Save(Doc,dest);path=dest;history.SavePoint();UpdateDoc();
            Info(T("已保存  {0}",Path.GetFileName(dest)));return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException){Report(ex);return false;}
    }

    void Report(Exception e)=>MessageBox.Show(this,e.Message,T("未能完成操作"),MessageBoxButton.OK,MessageBoxImage.Warning);

    void Export(string key)
    {
        try{
            if(key=="copy"){
                using var stream=new MemoryStream(Exporter.Png(Doc));
                var img=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Clipboard.SetImage(img);
                Info(T("已复制到剪贴板"));return;
            }
            string ext=key[..3];
            var dialog=new SaveFileDialog{Filter=T("{0} 图形|*.{1}",ext.ToUpper(),ext),DefaultExt="."+ext,
                FileName=(Path.GetFileNameWithoutExtension(path)??T("时序图"))+"."+ext};
            if(dialog.ShowDialog(this)!=true)return;
            Exporter.Write(Doc,dialog.FileName,key.StartsWith("png")?key[3]-'0':1);
            Info(T("已导出  {0}",Path.GetFileName(dialog.FileName)));
        }
        catch(System.Runtime.InteropServices.ExternalException){Info(T("剪贴板正忙，请重试"));}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException){Report(ex);}
    }
}
