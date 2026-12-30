using System.Text.Json;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

// Only these staff lists require has_next_page. Other endpoints can use has_more instead.
internal sealed class StaffPageInfoConverter : JsonConverter<PageInfo>
{
  public override PageInfo Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
  {
    using var page = JsonDocument.ParseValue(ref reader);
    if (page.RootElement.ValueKind != JsonValueKind.Object || !page.RootElement.TryGetProperty("has_next_page", out _))
      throw new JsonException("Missing has_next_page.");
    return page.RootElement.Deserialize<PageInfo>(options)!;
  }

  public override void Write(Utf8JsonWriter writer, PageInfo value, JsonSerializerOptions options) =>
      JsonSerializer.Serialize(writer, value, options);
}
