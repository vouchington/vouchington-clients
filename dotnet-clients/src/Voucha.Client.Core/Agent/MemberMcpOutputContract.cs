using System.Globalization;
using System.Text.Json;

namespace Voucha.Client.Core.Agent;

internal sealed class MemberMcpOutputContract
{
  private readonly JsonElement root;
  private readonly Dictionary<string, JsonElement>? options;
  private readonly Dictionary<string, int> rootAnyOfOptions = new(StringComparer.Ordinal);

  public MemberMcpOutputContract(JsonElement tool)
  {
    root = tool.GetProperty("outputSchema").Clone();
    MemberMcpInputSchema.Inspect(root, output: true);
    var names = MemberMcpOptionEnvelope.Read(tool.GetProperty("inputSchema"))?.Names;
    var hasMapping = tool.TryGetProperty("_meta", out var meta) && meta.ValueKind == JsonValueKind.Object &&
        meta.TryGetProperty("voucha/optionOutputPointers", out _);
    if (!hasMapping)
    {
      if (names is not null) throw new InvalidDataException("Missing MCP option output mapping.");
      if (tool.TryGetProperty("_meta", out meta) && meta.ValueKind != JsonValueKind.Object)
        throw new InvalidDataException("Invalid MCP tool metadata.");
      return;
    }
    var mapping = meta.GetProperty("voucha/optionOutputPointers");
    if (mapping.ValueKind != JsonValueKind.Object || names is null)
      throw new InvalidDataException("Invalid MCP option output mapping.");
    options = new(StringComparer.Ordinal);
    foreach (var entry in mapping.EnumerateObject())
    {
      if (entry.Value.ValueKind != JsonValueKind.String ||
          !options.TryAdd(entry.Name, Resolve(entry.Value.GetString()!)))
        throw new InvalidDataException("Invalid MCP option output pointer.");
      var pointer = entry.Value.GetString()!;
      if (pointer != "#") rootAnyOfOptions[entry.Name] = int.Parse(pointer.Split('/')[2], CultureInfo.InvariantCulture);
    }
    if (!names.SetEquals(options.Keys))
      throw new InvalidDataException("Incomplete MCP option output mapping.");
  }

  public void Validate(McpToolResult result, JsonElement arguments)
  {
    if (result.IsError == true) return;
    var selected = root;
    int? selectedIndex = null;
    if (options is not null)
    {
      if (!arguments.TryGetProperty("option", out var option) || option.ValueKind != JsonValueKind.String ||
          !options.TryGetValue(option.GetString()!, out selected))
        throw new InvalidDataException("Missing selected MCP output contract.");
      if (rootAnyOfOptions.TryGetValue(option.GetString()!, out var index)) selectedIndex = index;
    }
    if (result.StructuredContent is not { } value ||
        !MemberMcpInputSchema.AcceptsOutput(value, selected, root, selectedIndex))
      throw new InvalidDataException("Invalid MCP structured output.");
  }

  private JsonElement Resolve(string pointer)
  {
    if (pointer == "#") return root;
    var parts = pointer.Split('/');
    if (parts.Length != 3 || parts[0] != "#" || parts[1] != "anyOf" ||
        !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var index) ||
        index < 0 || index.ToString(CultureInfo.InvariantCulture) != parts[2] ||
        !root.TryGetProperty("anyOf", out var branches) || branches.ValueKind != JsonValueKind.Array ||
        index >= branches.GetArrayLength())
      throw new InvalidDataException("Invalid local MCP output pointer.");
    return branches[index];
  }
}
