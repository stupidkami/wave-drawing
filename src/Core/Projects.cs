using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace WaveSketch;

public static class Projects
{
    static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        RespectNullableAnnotations = true,
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers = { info =>
            {
                foreach (var field in info.Properties)
                    if (field.Name is "schemaVersion" or "rows" or "id" or "kind" or "initial" or "edges" or "a" or "b")
                        field.IsRequired = true;
            } }
        }
    };

    public static Diagram Load(string path)
    {
        using var input = File.OpenRead(path);
        try
        {
            var doc = JsonSerializer.Deserialize<Diagram>(input, Format)
                ?? throw new InvalidDataException(Lang.T("工程为空。"));
            Validate(doc);
            return doc;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(Lang.T("工程格式错误，请检查第 {0} 行（{1}）。",
                (ex.LineNumber ?? 0) + 1, ex.Path ?? ""), ex);
        }
    }

    public static void Save(Diagram d, string path)
    {
        Validate(d);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = File.Create(temp))
            {
                JsonSerializer.Serialize(output, d, Format);
                output.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    static void Validate(Diagram d)
    {
        if (d.SchemaVersion != 1)
            throw new InvalidDataException(Lang.T("不支持工程版本 {0}。", d.SchemaVersion));
        if (d.Duration is <= 0 or > 1_000_000 || d.Crop < 0 || d.Crop > d.Duration ||
            d.Snap < 0 || d.Height <= 0 || d.Gap < 0 || d.Margin < 0 || d.NameWidth <= 0 || d.Stroke <= 0 ||
            d.Labels.Values.Contains(null))
            throw new InvalidDataException(Lang.T("时间范围、裁切位置或画布尺寸无效。"));

        var ids = new HashSet<Guid>();
        var edges = new Dictionary<Guid, Guid>();
        var rows = new HashSet<Guid>();
        void Register(Guid id)
        {
            if (id == Guid.Empty || !ids.Add(id))
                throw new InvalidDataException(Lang.T("对象标识为空或重复。"));
        }

        void Color(string? value, string field)
        {
            if (ValidColor(value)) return;
            throw new InvalidDataException(Lang.T("颜色格式无效：{0}（{1}）。", field, value ?? "null"));
        }
        void CheckChart(ChartColors? colors, string path)
        {
            if (colors == null)
            {
                Color(null, path);
                return;
            }
            Color(colors.Background, path + ".background");
            Color(colors.Wave, path + ".wave");
            Color(colors.Text, path + ".text");
            Color(colors.Grid, path + ".grid");
            Color(colors.Accent, path + ".accent");
            Color(colors.Selection, path + ".selection");
        }
        void CheckSegment(Segment? segment, string path)
        {
            if (segment == null) return;
            Color(segment.Color, path + ".color");
            Color(segment.Fill, path + ".fill");
            Color(segment.TextStyle?.Color, path + ".textStyle.color");
        }

        CheckChart(d.LightColors, "lightColors");
        CheckChart(d.DarkColors, "darkColors");

        int rowIndex = 0;
        foreach (var row in d.Rows)
        {
            if (row == null || row.Period is <= 0 or > 1_000_000 || row.Duty is <= 0 or >= 100 ||
                row.Initial.Time != 0 || row.FontSize <= 0)
                throw new InvalidDataException(Lang.T("信号行或时钟参数无效。"));
            Color(row.Color, $"rows[{rowIndex}].color");
            Color(row.NameColor, $"rows[{rowIndex}].nameColor");
            CheckSegment(row.Initial, $"rows[{rowIndex}].initial");
            Register(row.Id);
            rows.Add(row.Id);
            Register(row.Initial.Id);
            decimal last = 0;
            int edgeIndex = 0;
            foreach (var edge in row.Edges)
            {
                if (edge == null || edge.Time <= last || edge.Time >= d.Duration || edge.FontSize <= 0)
                    throw new InvalidDataException(Lang.T("“{0}”的跳变顺序、时刻或字号无效。", row.Name));
                CheckSegment(edge, $"rows[{rowIndex}].edges[{edgeIndex}]");
                Register(edge.Id);
                edges.Add(edge.Id, row.Id);
                last = edge.Time;
                edgeIndex++;
            }
            int overrideIndex = 0;
            foreach (var over in row.ClockOverrides)
            {
                if (over != null) Color(over.Color, $"rows[{rowIndex}].clockOverrides[{overrideIndex}].color");
                overrideIndex++;
            }
            rowIndex++;
        }
        int noteIndex = 0;
        foreach (var n in d.Notes)
        {
            if (n == null || n.Kind == Tool.Select || n.Size <= 0)
                throw new InvalidDataException(Lang.T("标注类型或字号无效。"));
            Color(n.Color, $"notes[{noteIndex}].color");
            Color(n.TextColor, $"notes[{noteIndex}].textColor");
            Register(n.Id);
            if ((n.Scope is Guid scope && !rows.Contains(scope)) || !Valid(n.A) || !Valid(n.B))
                throw new InvalidDataException(Lang.T("标注引用的信号或跳变不存在。"));
            noteIndex++;
        }
        bool Valid(Anchor a) =>
            (a.RowId == null || rows.Contains(a.RowId.Value)) &&
            (a.EdgeId == null || (edges.TryGetValue(a.EdgeId.Value, out var id) && a.RowId == id));
    }

    static bool ValidColor(string? value) =>
        value != null && (value.Length == 0 ||
            (value.Length is 7 or 9 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit)));

    public static Diagram Example()
    {
        var doc = new Diagram { Gap = 36, Snap = 1, NameWidth = 100, Margin = 24 };
        var clock = Edit.Add(doc, RowKind.Clock);
        clock.Period = 10;
        clock.Color = "#10786A";
        clock.RiseGuide = true;

        var data = Edit.Add(doc, RowKind.Signal);
        data.Color = "#2659B8";
        var rising = Edit.Draw(doc, data, 8, Level.High)!;
        Edit.Draw(doc, data, 12, Level.Low);
        doc.Notes.Add(new Note
        {
            Kind = Tool.Setup,
            A = new Anchor { RowId = data.Id, EdgeId = rising.Id },
            B = new Anchor { RowId = clock.Id, Cycle = 1 },
            Color = "#AD520D",
            Height = 0
        });

        var bus = Edit.Add(doc, RowKind.Bus);
        bus.Name = "D[7:0]";
        bus.Color = "#6744AA";
        bus.Initial.Text = Lang.T("地址");
        Edit.Draw(doc, bus, 8, Level.HL)!.Text = "0x5A";
        return doc;
    }
}
