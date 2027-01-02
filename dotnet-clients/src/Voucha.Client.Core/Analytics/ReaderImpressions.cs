using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Analytics;

public readonly record struct ReaderList(string Kind, string? Id = null)
{
  internal string? ItemKind => (Kind, Id) switch
  {
    ("news" or "feed_news", null) => "rss_feed_item",
    ("topic_news" or "community_news", _) when Scoped => "rss_feed_item",
    ("posts" or "feed_posts", null) => "post",
    ("community_posts" or "topic_posts" or "profile_posts", _) when Scoped => "post",
    ("topics", null) => "topic",
    ("sources", null) => "rss_feed",
    ("communities", null) => "community",
    _ => null,
  };

  private bool Scoped => Guid.TryParseExact(Id, "D", out _);
}

// Only List is handed to the event transport. The opaque key keeps refreshes
// and page continuations in one observation without sending filter text.
public sealed class ReaderContext
{
  private readonly object query;

  public ReaderContext(ReaderList list, object query)
  {
    List = list;
    this.query = query;
  }

  public ReaderList List { get; }

  public bool Matches(ReaderContext? previous) => previous?.List == List && Equals(query, previous.query);
}

public interface IReaderImpressionAnalytics
{
  ReaderImpressions? BeginList(ReaderList list);
}

// One instance per mounted query. Pagination and refresh can move the cards
// without invalidating the set of entities the viewer has already seen.
public sealed class ReaderImpressions
{
  private readonly HashSet<string> seen = new(StringComparer.Ordinal);
  private readonly Action<string, int> emit;

  private readonly Func<bool> current;

  internal ReaderImpressions(Action<string, int> emit, Func<bool> current)
  {
    this.emit = emit;
    this.current = current;
  }

  public bool IsCurrent => current();

  public void Intersect(string itemId, int position)
  {
    if (position >= 0 && Guid.TryParseExact(itemId, "D", out _) && seen.Add(itemId)) emit(itemId, position);
  }
}

public sealed partial class SessionProductSurfaceAnalytics
{
  public ReaderImpressions? BeginList(ReaderList list)
  {
    var owner = sessionStore.Current;
    if (!owner.IsAuthenticated || client.GlobalPrivacyControlEnabled || list.ItemKind is not { } kind) return null;
    return new ReaderImpressions((itemId, position) =>
        Dispatch(new ProductEvent("impression", null, null, ListKind: list.Kind, ListId: list.Id,
            ItemKind: kind, ItemId: itemId, Position: position), owner),
        () => owner.MemberBinding == sessionStore.Current.MemberBinding);
  }
}
