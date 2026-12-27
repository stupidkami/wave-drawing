using System.IO;
using static WaveSketch.Lang;

namespace WaveSketch;

public partial class MainWindow
{
    static readonly string LanguageFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveSketch", "language");

    internal static bool EnglishSaved() =>
        File.Exists(LanguageFile) && File.ReadAllText(LanguageFile).Trim() == "en";

    // Labels that live in the XAML need refreshing whenever the language changes.
    void ApplyText()
    {
        // English labels are longer, so the property panel gets more room.
        panelWidth = English ? 334 : 282;
        UpdatePanel();
        Brand.Text = T("时序画板");
        WelcomeLabel.Text = T("新建时序图");
        Intro.Text = T("选择第一行波形，或从下方的示例开始");
        OpenProject.Content = T("打开工程…");
        SetupExample.Content = T("建立时间示例");
        MixedDemo.Content = T("混合信号示例");
        SearchLabel.Text = T("查找信号");
        Query.ToolTip=T("输入名称，按 Enter 查找下一行");
        System.Windows.Automation.AutomationProperties.SetName(Query,SearchLabel.Text);
        PreviousMatch.ToolTip=T("上一个")+"  Shift+Enter";
        NextMatch.ToolTip=T("下一个")+"  Enter";
        CloseSearch.ToolTip=T("关闭查找")+"  Esc";
        Divider.ToolTip=T("拖动调整属性栏宽度，双击恢复");
        FirstRunLabel.Text = T("首次启动，选择界面主题");
        PickLight.Content = T("浅色");
        PickDark.Content = T("深色");
        PanelTitle.Text = T("属性");
        ExpandAll.Content = T("展开");
        ExpandAll.ToolTip = T("展开所有属性组");
        CollapseAll.Content = T("折叠");
        CollapseAll.ToolTip = T("折叠所有属性组");
    }

    // Chinese stays the default; the choice is remembered between launches.
    internal void ApplyLanguage(bool english,bool remember=true)
    {
        if (!Lang.Set(english)) return;
        if(remember){
            Directory.CreateDirectory(Path.GetDirectoryName(LanguageFile)!);
            File.WriteAllText(LanguageFile, english ? "en" : "zh");
        }
        ApplyText();
        RebuildTools();
        TimeText.Text = T("时间  —");
        Refresh();
        Info(T("双击信号行绘制  ·  拖动边沿调整时间"));
    }
}
