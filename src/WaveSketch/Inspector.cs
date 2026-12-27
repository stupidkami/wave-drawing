using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;
using static WaveSketch.Lang;

namespace WaveSketch;

public sealed partial class Inspector : StackPanel
{
    readonly Dictionary<string, bool> expanded = [];
    readonly List<Action<bool>> sections = [];
    public void ExpandSections(bool open)
    {
        foreach (var set in sections) set(open);
    }
    readonly List<Action> previews = [];
    readonly Dictionary<TextBox, Action> inputCommits = [];
    StackPanel group;
    Action<Action> apply = null!;
    Action<string> send = null!;
    string requested = "";

    public Inspector()
    {
        Margin = new(12, 6, 12, 16);
        group = this;
    }

    public void Show(Diagram d, Pick pick, Action<Action> edit, Action<string> command, string focus = "")
    {
        Children.Clear();
        sections.Clear();
        previews.Clear();
        inputCommits.Clear();
        group = this;
        apply = edit;
        send = command;
        requested = focus;
        switch (pick.Part)
        {
            case Part.Row:
                RowSettings(d, d.Rows.First(r => r.Id == pick.RowId));
                break;
            case Part.ClockEdge:
                ClockEdge(d,d.Rows.First(r=>r.Id==pick.RowId),pick);
                break;
            case Part.Edge:
            case Part.Segment:
                var row = d.Rows.First(r => r.Id == pick.RowId);
                SegmentSettings(d, row, row.Find(pick.Id), pick.Part == Part.Edge);
                break;
            case Part.Tick:
                TickSettings(d, pick.Tick);
                break;
            case Part.Axis:
                Title("时间轴");
                AxisSettings(d, true);
                break;
            case Part.Note:
                NoteSettings(d, d.Notes.First(n => n.Id == pick.Id));
                break;
            default:
                DiagramSettings(d);
                break;
        }
    }

    public void Preview()
    {
        foreach (var update in previews) update();
    }

    public void CommitInput()
    {
        if (Keyboard.FocusedElement is TextBox box && inputCommits.TryGetValue(box, out var commit))
            commit();
    }

    static TextBlock Caption(string text, string color = "Ink") 
    {
        var caption = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap };
        caption.SetResourceReference(TextBlock.ForegroundProperty, color);
        return caption;
    }

    void Title(string text)
    {
        var title = Caption(T(text));
        title.FontWeight = FontWeights.SemiBold;
        title.FontSize = 15;
        title.Margin = new(0, 3, 0, 5);
        Children.Add(title);
    }

    void Hint(string text)
    {
        var hint = Caption(T(text), "Muted");
        hint.FontSize = 12;
        hint.Margin = new(0, 3, 0, 4);
        hint.LineHeight = 18;
        group.Children.Add(hint);
    }

    static readonly Geometry DownArrow = Geometry.Parse("M1,3 L5,7 L9,3");
    static readonly Geometry RightArrow = Geometry.Parse("M3,1 L7,5 L3,9");
    static readonly Geometry CheckMark = Geometry.Parse("M1,5 L4,8 L10,2");
    static readonly Geometry ResetMark = Geometry.Parse("M2,2 L9,9 M9,2 L2,9");
    static readonly Geometry EmptyColor = Geometry.Parse("M0,11 L11,0");

    void Section(string text, bool open = true)
    {
        string title = T(text);
        var section = new StackPanel { Margin = new(0, 0, 0, 5) };
        var icon = new Path { Width = 10, Height = 10, StrokeThickness = 1.5,
            VerticalAlignment = VerticalAlignment.Center, Margin = new(5, 0, 3, 0),
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round };
        icon.SetResourceReference(Path.StrokeProperty, "Muted");
        DockPanel.SetDock(icon, Dock.Right);
        var name = Caption(title);
        name.FontWeight = FontWeights.SemiBold;
        var label = new DockPanel { Children = { icon, name } };
        var toggle = new Button { Content = label, Background = Brushes.Transparent,
            BorderThickness = new(1), BorderBrush = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new(3, 5, 3, 5), Cursor = Cursors.Hand };
        AutomationProperties.SetName(toggle, title);
        var border = new Border { BorderThickness = new(0, 1, 0, 0),
            Margin = new(-4, sections.Count == 0 ? 6 : 2, -4, 0), Child = toggle };
        border.SetResourceReference(Border.BorderBrushProperty, "Line");
        Children.Add(border);
        Children.Add(section);
        void Expand(bool value)
        {
            section.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            icon.Data = value ? DownArrow : RightArrow;
            AutomationProperties.SetHelpText(toggle, T(value ? "折叠" : "展开"));
        }
        Expand(expanded.GetValueOrDefault(text, open));
        sections.Add(b => Expand(expanded[text] = b));
        toggle.Click += (_, _) => Expand(expanded[text] = section.Visibility != Visibility.Visible);
        group = section;
    }

    void Field(string text, FrameworkElement element, bool stacked = false, FrameworkElement? prefix = null)
    {
        string title = T(text);
        AutomationProperties.SetName(element, title);
        var line = new DockPanel { Margin = new(0, 3, 0, 3) };
        var caption = Caption(title, "Muted");
        if (stacked)
        {
            DockPanel.SetDock(caption, Dock.Top);
            caption.Margin = new(0, 0, 0, 4);
        }
        else
        {
            caption.Width = English ? 95 : 78;
            caption.Margin = new(0, 0, 6, 0);
        }
        line.Children.Add(caption);
        if (prefix != null) line.Children.Add(prefix);
        line.Children.Add(element);
        group.Children.Add(line);
    }

    void Readout(string title, Func<string> read)
    {
        var label = Caption(read(), "Accent");
        Field(title, label);
        previews.Add(() => label.Text = read());
    }

    TextBox Input(string title, Func<string> read, Action<string> write, string key = "",
        Func<string, bool>? valid = null, string error = "", int lines = 1, FrameworkElement? prefix = null)
    {
        var box = new TextBox { Text = read(), AcceptsReturn = lines > 1,
            VerticalContentAlignment = VerticalAlignment.Center, MaxLines = lines,
            MinLines = lines > 1 && key != "name" ? 2 : 1,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden };
        if (key == "name") box.ToolTip = T("Shift + Enter 换行，最多三行。下标写作 T_{clk}。");
        Field(title, box, lines > 1 && key != "name", prefix);
        var warning = Caption(T(error));
        warning.Foreground = new SolidColorBrush(Color.FromRgb(222, 84, 62));
        warning.FontSize = 12;
        warning.Visibility = Visibility.Collapsed;
        if (valid != null) group.Children.Add(warning);
        box.TextChanged += (_, _) => warning.Visibility = Visibility.Collapsed;

        void Commit()
        {
            if (box.Text == read()) return;
            if (valid != null && !valid(box.Text))
            {
                if (!box.IsKeyboardFocused) box.Text = read();
                warning.Visibility = Visibility.Visible;
                return;
            }
            apply(() => write(box.Text));
            if (box.Text != read()) box.Text = read();
            Preview();
        }
        inputCommits.Add(box, Commit);
        box.LostKeyboardFocus += (_, _) => Commit();
        box.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                box.Text = read();
                box.SelectAll();
                args.Handled = true;
            }
            if (args.Key == Key.Enter && !(box.AcceptsReturn && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)))
            {
                Commit();
                box.SelectAll();
                args.Handled = true;
            }
        };
        previews.Add(() =>
        {
            if (!box.IsKeyboardFocused && box.Text != read()) box.Text = read();
        });
        if (requested != "" && requested == key)
        {
            if (group!=this) sections[^1](true);
            Dispatcher.InvokeAsync(() =>
            {
                if (!box.IsVisible) return;
                box.BringIntoView();
                box.Focus();
                box.SelectAll();
            }, DispatcherPriority.Input);
        }
        return box;
    }

    void Number(string label, Func<decimal> read, Action<decimal> write, decimal min, decimal max,
        string key = "", bool whole = false)
    {
        bool Valid(string text) => decimal.TryParse(text, out var n) && n >= min && n <= max &&
            (!whole || n == Math.Truncate(n));
        var box = Input(label, () => $"{read():0.######}", t => write(decimal.Parse(t)), key, Valid,
            T(whole ? "请输入 {0} 至 {1} 的整数" : "请输入 {0} 至 {1} 的数值", min, max));
        box.ToolTip = T(whole ? "↑ ↓ 调整整数，Shift 步长 10" : "↑ ↓ 调整数值，Shift 步长 10，Ctrl 步长 0.1");
        box.PreviewKeyDown += (_, args) =>
        {
            if (args.Key is not (Key.Up or Key.Down) || !Valid(box.Text)) return;
            decimal step = Keyboard.Modifiers switch
            {
                ModifierKeys.Shift => 10,
                ModifierKeys.Control when !whole => .1m,
                _ => 1
            };
            decimal next = Math.Clamp(decimal.Parse(box.Text) + (args.Key == Key.Up ? step : -step), min, max);
            box.Text = next.ToString("0.######");
            inputCommits[box]();
            box.SelectAll();
            args.Handled = true;
        };
    }

    void Check(string title, Func<bool> read, Action<bool> write, Panel? parent = null)
    {
        string text = T(title);
        var box = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
            IsChecked = read(), Margin = new(0, 4, 0, 4), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, text);
        box.Click += (_, _) => { apply(() => write(box.IsChecked == true)); Preview(); };
        previews.Add(() => box.IsChecked = read());
        (parent ?? group).Children.Add(box);
    }

    void CheckPair((string Title, Func<bool> Read, Action<bool> Write) left,
                   (string Title, Func<bool> Read, Action<bool> Write) right)
    {
        var row = new UniformGrid { Columns = 2 };
        Check(left.Title, left.Read, left.Write, row);
        Check(right.Title, right.Read, right.Write, row);
        group.Children.Add(row);
    }

    void Choice(string name, string[] choices, int selected, Action<int> change, bool rebuild = false)
    {
        var select = new ComboBox { ItemsSource = choices.Select(T).ToArray(), SelectedIndex = selected,
            VerticalContentAlignment = VerticalAlignment.Center };
        Field(name, select);
        select.SelectionChanged += (_, _) =>
        {
            apply(() => change(select.SelectedIndex));
            if (rebuild) send("refresh");
        };
    }

    void Buttons(params (string Title, Action Click)[] actions)
    {
        var row = new UniformGrid { Rows = 1, Margin = new(-2, 4, -2, 0) };
        foreach (var item in actions)
        {
            string title = T(item.Title);
            var caption = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center };
            var button = new Button { Content = caption, Margin = new(2), MinHeight = 28,
                Padding = new(2, 3, 2, 3) };
            AutomationProperties.SetName(button, title);
            button.Click += (_, _) => item.Click();
            row.Children.Add(button);
        }
        group.Children.Add(row);
    }

    void Swatches(string title, Func<string> read, Action<string> write, string key = "color")
    {
        bool Valid(string value) => value.Length == 0 ||
            (value.Length is 7 or 9 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit));
        static SolidColorBrush BrushFor(string code) =>
            new((Color)ColorConverter.ConvertFromString(code));
        var sample = new Border { Width = 17, Height = 17, CornerRadius = new(4),
            BorderThickness = new(1), Margin = new(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        sample.SetResourceReference(Border.BorderBrushProperty, "Line");
        var slash = new Path { Data = EmptyColor, Width = 11, Height = 11,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            StrokeThickness = 1.5 };
        slash.SetResourceReference(Path.StrokeProperty, "Muted");
        sample.Child = slash;
        var input = Input(title, read, write, key, Valid, "例 #1768D0，留空恢复默认", prefix: sample);
        input.FontFamily = new FontFamily("Consolas");
        input.ToolTip = T("输入 #RRGGBB，留空恢复默认");
        string[] colors = ["", "#1E293B", "#2659B8", "#0891B2", "#10786A", "#65A30D",
            "#D97706", "#DC454B", "#B451B5", "#6744AA"];
        var palette = new UniformGrid { Rows = 1, Margin = new(-2, 0, -2, 3) };
        KeyboardNavigation.SetTabNavigation(palette, KeyboardNavigationMode.Once);
        var checks = new List<Path>();
        foreach (var code in colors)
        {
            var tile = new Border { Height = 18, CornerRadius = new(4), Margin = new(1, 0, 1, 0) };
            var check = new Path { Data = CheckMark, Stroke = Brushes.White,
                Width = 11, Height = 10, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            checks.Add(check);
            if (code == "")
            {
                tile.SetResourceReference(Border.BackgroundProperty, "Field");
                tile.SetResourceReference(Border.BorderBrushProperty, "Line");
                tile.BorderThickness = new(1);
                check.SetResourceReference(Path.StrokeProperty, "Accent");
            }
            else tile.Background = BrushFor(code);
            tile.Child = check;
            string label = code == "" ? T("恢复默认") : code;
            var swatch = new Button { Content = tile, ToolTip = label, Height = 24,
                Padding = new(0), BorderThickness = new(1), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent,
                HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(swatch, label);
            swatch.Click += (_, _) =>
            {
                input.Text = code;
                inputCommits[input]();
            };
            palette.Children.Add(swatch);
        }
        group.Children.Add(palette);
        void RefreshColor()
        {
            string value = input.Text;
            bool custom = value.Length > 0 && Valid(value);
            sample.Background = custom ? BrushFor(value) : Brushes.Transparent;
            slash.Visibility = custom ? Visibility.Hidden : Visibility.Visible;
            for (int i = 0; i < colors.Length; i++)
            {
                bool selected = string.Equals(value, colors[i], StringComparison.OrdinalIgnoreCase);
                var mark = checks[i];
                if (i == 0) mark.Data = selected ? CheckMark : ResetMark;
                else mark.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
            }
        }
        input.TextChanged += (_, _) => RefreshColor();
        RefreshColor();
    }
}
