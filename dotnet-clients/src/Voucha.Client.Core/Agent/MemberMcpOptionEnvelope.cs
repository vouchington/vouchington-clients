using System.Text.Json;

namespace Voucha.Client.Core.Agent;

/// <summary>
/// The <c>{ option, arguments }</c> input schema a merged MCP tool publishes. When options take
/// different arguments, each <c>anyOf</c> branch is titled with the options that take it.
/// </summary>
internal sealed class MemberMcpOptionEnvelope
{
  private const string TitleSeparator = " | ";
  private readonly JsonElement input;
  private readonly Dictionary<string, JsonElement> argumentSchemas = new(StringComparer.Ordinal);
  public HashSet<string> Names { get; }

  private MemberMcpOptionEnvelope(JsonElement input, HashSet<string> names)
  {
    this.input = input;
    Names = names;
  }

  /// <summary>Null for a tool that takes its arguments directly; throws for a malformed envelope.</summary>
  public static MemberMcpOptionEnvelope? Read(JsonElement input)
  {
    if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("properties", out var properties) ||
        properties.ValueKind != JsonValueKind.Object || !properties.TryGetProperty("option", out var option) ||
        !properties.TryGetProperty("arguments", out var arguments)) return null;
    if (!IsObjectSchema(input) || properties.EnumerateObject().Count() != 2 ||
        !input.TryGetProperty("additionalProperties", out var closed) || closed.ValueKind != JsonValueKind.False ||
        !input.TryGetProperty("required", out var required) || DistinctStrings(required) is not { } members ||
        !members.SetEquals(["option", "arguments"]) || option.ValueKind != JsonValueKind.Object ||
        !option.TryGetProperty("enum", out var choices) || DistinctStrings(choices) is not { Count: > 0 } names)
      throw Invalid();
    var envelope = new MemberMcpOptionEnvelope(input, names);
    envelope.ReadArguments(MemberMcpInputSchema.Dereference(arguments, input));
    return envelope;
  }

  /// <summary>Checks the arguments against the set titled with the chosen option.</summary>
  public bool Accepts(JsonElement call) =>
      !argumentSchemas.TryGetValue(call.GetProperty("option").GetString()!, out var schema) ||
      MemberMcpInputSchema.AcceptsBranch(call.GetProperty("arguments"), schema, input);

  private void ReadArguments(JsonElement arguments)
  {
    if (!arguments.TryGetProperty("anyOf", out var branches))
    {
      if (!IsObjectSchema(arguments)) throw Invalid();
      return;
    }
    if (branches.ValueKind != JsonValueKind.Array) throw Invalid();
    foreach (var branch in branches.EnumerateArray())
    {
      if (!IsObjectSchema(MemberMcpInputSchema.Dereference(branch, input)) ||
          !branch.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String)
        throw Invalid();
      foreach (var name in title.GetString()!.Split(TitleSeparator))
        if (!Names.Contains(name) || !argumentSchemas.TryAdd(name, branch)) throw Invalid();
    }
    if (argumentSchemas.Count != Names.Count) throw Invalid();
  }

  private static bool IsObjectSchema(JsonElement schema) =>
      schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("type", out var type) &&
      type.ValueKind == JsonValueKind.String && type.GetString() == "object";

  private static HashSet<string>? DistinctStrings(JsonElement array)
  {
    if (array.ValueKind != JsonValueKind.Array) return null;
    var values = new HashSet<string>(StringComparer.Ordinal);
    foreach (var item in array.EnumerateArray())
      if (item.ValueKind != JsonValueKind.String || !values.Add(item.GetString()!)) return null;
    return values;
  }

  private static InvalidDataException Invalid() => new("Invalid MCP option input schema.");
}
