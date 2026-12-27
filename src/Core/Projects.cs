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

        foreach (var row in d.Rows)
        {
            if (row == null || row.Period is <= 0 or > 1_000_000 || row.Duty is <= 0 or >= 100 ||
                row.Initial.Time != 0 || row.FontSize <= 0)
                throw new InvalidDataException(Lang.T("信号行或时钟参数无效。"));
            Register(row.Id);
            rows.Add(row.Id);
            Register(row.Initial.Id);
            decimal last = 0;
            foreach (var edge in row.Edges)
            {
                if (edge == null || edge.Time <= last || edge.Time >= d.Duration || edge.FontSize <= 0)
                    throw new InvalidDataException(Lang.T("“{0}”的跳变顺序、时刻或字号无效。", row.Name));
                Register(edge.Id);
                edges.Add(edge.Id, row.Id);
                last = edge.Time;
            }
        }
        foreach (var n in d.Notes)
        {
            if (n == null || n.Kind == Tool.Select || n.Size <= 0)
                throw new InvalidDataException(Lang.T("标注类型或字号无效。"));
            Register(n.Id);
            if ((n.Scope is Guid scope && !rows.Contains(scope)) || !Valid(n.A) || !Valid(n.B))
                throw new InvalidDataException(Lang.T("标注引用的信号或跳变不存在。"));
        }
        bool Valid(Anchor a) =>
            (a.RowId == null || rows.Contains(a.RowId.Value)) &&
            (a.EdgeId == null || (edges.TryGetValue(a.EdgeId.Value, out var id) && a.RowId == id));
    }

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
