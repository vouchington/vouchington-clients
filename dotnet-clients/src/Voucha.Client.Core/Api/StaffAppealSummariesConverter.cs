using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

/// <summary>
/// Staff appeal rows carry the appellant fields even when null. Member reads share
/// <see cref="ModerationAppealSummary"/> without them, so the requirement lives on the staff list.
/// </summary>
internal sealed class StaffAppealSummariesConverter : JsonConverter<IReadOnlyList<ModerationAppealSummary>>
{
  private static readonly string[] Required = ["appellant_user_id", "appellant"];

  public override IReadOnlyList<ModerationAppealSummary> Read(
      ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
  {
    using var document = JsonDocument.ParseValue(ref reader);
    var rows = document.RootElement;
    if (rows.ValueKind != JsonValueKind.Array ||
        rows.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Object ||
            Required.Any(field => !row.TryGetProperty(field, out _))))
    {
      throw new JsonException("A staff appeal row requires its appellant fields.");
    }
    return rows.Deserialize<ModerationAppealSummary[]>(options)!;
  }

  public override void Write(
      Utf8JsonWriter writer, IReadOnlyList<ModerationAppealSummary> value, JsonSerializerOptions options)
  {
    writer.WriteStartArray();
    foreach (var summary in value)
    {
      var row = JsonSerializer.SerializeToNode(summary, options)!.AsObject();
      foreach (var field in Required)
      {
        if (!row.ContainsKey(field)) row[field] = null;
      }
      row.WriteTo(writer, options);
    }
    writer.WriteEndArray();
  }
}
