using System.Text.Json;

namespace Voucha.Client.Core.Api;

/// <summary>Validate each reader setting separately against the server's bounds and defaults.</summary>
public sealed class ReaderPageSettings(ReaderLimits? reader = null)
{
  public int EmptyPageLimit { get; } = reader?.EmptyPageLimit is > 0 and <= 10 ? reader.EmptyPageLimit : 5;
  private readonly int compact = reader?.CompactPageSize is > 0 and <= 100 ? reader.CompactPageSize : 25;
  private readonly int inline = reader?.InlinePageSize is > 0 and <= 25 ? reader.InlinePageSize : 10;

  public int PageSize(bool inlineMode) => inlineMode ? inline : compact;

  public static async Task<ReaderPageSettings> LoadAsync(VouchaApiClient client, CancellationToken cancellationToken)
  {
    ArgumentNullException.ThrowIfNull(client);
    try
    {
      var limits = await client.GetContentLimitsAsync(cancellationToken).ConfigureAwait(false);
      return new(limits.Reader);
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
      return new();
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
    {
      return new();
    }
  }
}
