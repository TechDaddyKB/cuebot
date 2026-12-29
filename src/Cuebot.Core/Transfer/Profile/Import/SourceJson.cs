using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Cleaned fields of the source as JSON, for reading. What was taken out as a login is not in it.</summary>
internal static class SourceJson
{
    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Whole fields only, as many as fit.</summary>
    public static string Write(SourceFields fields, int most)
    {
        var text = new StringBuilder("{");
        foreach (var (name, value) in fields)
        {
            var part = $"{JsonSerializer.Serialize(name, Relaxed)}:{One(value)}";
            if (text.Length + part.Length + 40 > most)
            {
                part = "\"\":\"(more was too long to keep)\"";
                text.Append(text.Length > 1 ? "," : "").Append(part);
                break;
            }
            text.Append(text.Length > 1 ? "," : "").Append(part);
        }
        return text.Append('}').ToString();
    }

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string One(SourceValue value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options)) Value(writer, value);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private static void Value(Utf8JsonWriter writer, SourceValue value)
    {
        switch (value.Kind)
        {
            case SourceValueKind.Flag: writer.WriteBooleanValue(value.Flag == true); break;
            case SourceValueKind.Integer: writer.WriteNumberValue(value.Integer!.Value); break;
            case SourceValueKind.Decimal when double.IsFinite(value.Number!.Value): writer.WriteNumberValue(value.Number.Value); break;
            case SourceValueKind.Text: writer.WriteStringValue(value.Text); break;
            case SourceValueKind.Choice: writer.WriteStringValue(value.Choice!.ToString()); break;
            case SourceValueKind.List:
                writer.WriteStartArray();
                foreach (var item in value.Items) Value(writer, item);
                writer.WriteEndArray();
                break;
            case SourceValueKind.Map:
                writer.WriteStartObject();
                foreach (var (name, inner) in value.Fields)
                {
                    writer.WritePropertyName(name);
                    Value(writer, inner);
                }
                writer.WriteEndObject();
                break;
            case SourceValueKind.Command: writer.WriteStringValue($"({value.Command!.Steps.Count} steps)"); break;
            case SourceValueKind.Requirements: writer.WriteStringValue($"({value.Requirements.Count} rules)"); break;
            case SourceValueKind.Removed: writer.WriteStringValue("(taken out)"); break;
            default: writer.WriteNullValue(); break;
        }
    }
}
