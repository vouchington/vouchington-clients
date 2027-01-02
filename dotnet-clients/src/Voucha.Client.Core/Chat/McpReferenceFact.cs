using System.Text.Json;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Chat;

internal sealed record McpReferenceFact(bool Countries, IReadOnlyList<string> Codes) : McpResultFact
{
  internal override IReadOnlyList<string> Lines(IUiLocalization localization) =>
      [localization.Localize(Countries ? UiMessageKey.NativeMcpFactsReferenceCountries :
          UiMessageKey.NativeMcpFactsReferenceCurrencies), localization.Resolve(UiText.ProtocolValue(string.Join(", ", Codes)))];

  internal static McpReferenceFact? Read(JsonElement content, bool countries)
  {
    if (!McpFactJson.Array(content, "results", out var rows)) return null;
    var codes = new List<string>();
    foreach (var row in rows.EnumerateArray())
    {
      if (!McpFactJson.Text(row, "code", out var code) ||
          code.Length != (countries ? 2 : 3) ||
          !code.All(c => countries ? char.IsAsciiLetterUpper(c) : char.IsAsciiLetterLower(c))) return null;
      codes.Add(code.ToUpperInvariant());
    }

    return codes.Count == 0 ? null : new McpReferenceFact(countries, codes);
  }
}
