using System.Text.Json.Serialization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.NewsFeeds;

public interface IInlineReadService
{
  Task<IReadOnlyList<string>> MarkReadAsync(IReadOnlyList<string> ids, SessionSnapshot viewer);
}

public sealed partial class ApiNewsFeedService : IInlineReadService
{
  private sealed record ReadReceipt([property: JsonPropertyName("entity_ids")] IReadOnlyList<string> Ids);

  public async Task<IReadOnlyList<string>> MarkReadAsync(IReadOnlyList<string> ids, SessionSnapshot viewer)
  {
    ArgumentNullException.ThrowIfNull(viewer);
    if (viewer.Identity is not { SuspendedAt: null, Id.Length: > 0 } identity) return [];
    var request = VouchaApiEndpoints.MarkArticlesRead(ids, identity.Id, viewer.NativeSessionEpoch);
    return (await client.SendAsync<ReadReceipt>(request).ConfigureAwait(false)).Ids ?? [];
  }
}
