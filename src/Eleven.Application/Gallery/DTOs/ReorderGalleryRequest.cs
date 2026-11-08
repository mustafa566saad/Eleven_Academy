using System.Text.Json;
using System.Text.Json.Serialization;

namespace Eleven.Application.Gallery.DTOs;

/// <summary>
/// Request to reorder gallery items in the specified sequence.
/// Supports both raw JSON array format: ["guid1", "guid2"]
/// and wrapped JSON object format: { "ids": ["guid1", "guid2"] }.
/// </summary>
[JsonConverter(typeof(ReorderGalleryRequestJsonConverter))]
public record ReorderGalleryRequest(IReadOnlyList<Guid> Ids);

public class ReorderGalleryRequestJsonConverter : JsonConverter<ReorderGalleryRequest>
{
    public override ReorderGalleryRequest Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var ids = JsonSerializer.Deserialize<List<Guid>>(ref reader, options) ?? new List<Guid>();
            return new ReorderGalleryRequest(ids);
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            if (doc.RootElement.TryGetProperty("ids", out var idsProp) && idsProp.ValueKind == JsonValueKind.Array)
            {
                var ids = JsonSerializer.Deserialize<List<Guid>>(idsProp.GetRawText(), options) ?? new List<Guid>();
                return new ReorderGalleryRequest(ids);
            }

            if (doc.RootElement.TryGetProperty("Ids", out var idsPropUpper) && idsPropUpper.ValueKind == JsonValueKind.Array)
            {
                var ids = JsonSerializer.Deserialize<List<Guid>>(idsPropUpper.GetRawText(), options) ?? new List<Guid>();
                return new ReorderGalleryRequest(ids);
            }
        }

        throw new JsonException("Expected an array of GUIDs or an object with an 'ids' array.");
    }

    public override void Write(Utf8JsonWriter writer, ReorderGalleryRequest value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value.Ids, options);
    }
}
