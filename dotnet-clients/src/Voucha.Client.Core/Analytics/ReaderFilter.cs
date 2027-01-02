using System.Text;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Search;

namespace Voucha.Client.Core.Analytics;

public enum CommandTab { All, People, Sources, Lists, Domains }

/// <summary>Only explicit filter selections belong here. Search and draft text are never inputs.</summary>
public sealed class ReaderFilter
{
  private ReaderFilter(string kind, string name, string value)
  {
    ArgumentNullException.ThrowIfNull(value);
    Activity = new("filter", null, null, SearchKind: kind, FilterName: name,
          FilterValue: string.Concat(value.EnumerateRunes().Take(500)));
  }

  internal ProductEvent Activity { get; }

  public static ReaderFilter Feed(NewsFeedKind kind, NewsItemFeed feed)
  {
    ArgumentNullException.ThrowIfNull(feed);
    return new(NewsKind(kind), "feed_type", feed.FeedType);
  }

  public static ReaderFilter Command(CommandTab tab) => new("command", "tab", tab switch
  {
    CommandTab.All => "all",
    CommandTab.People => "people",
    CommandTab.Sources => "sources",
    CommandTab.Lists => "lists",
    CommandTab.Domains => "domains",
    _ => throw new ArgumentOutOfRangeException(nameof(tab)),
  });

  public static ReaderFilter CommunitySort(CommunityBrowseSort sort) => new("communities", "sort", sort.ApiValue());
  public static ReaderFilter PostFeed(string value) => new("posts", "feed_type", value);
  public static ReaderFilter SourceType(NewsFeedSourceType type) => new("sources", "feed_type", type.ApiValue());
  public static ReaderFilter HackerNews(bool enabled, NewsFeedKind? kind = null) =>
      new(kind is { } news ? NewsKind(news) : "posts", "hacker_news", enabled ? "1" : "0");

  public static ReaderFilter PostRange(string value) => new("posts", "time_range", value);
  public static ReaderFilter PostSort(bool hot) => new("posts", "sort", hot ? "hot" : "new");
  public static ReaderFilter Provider(FediverseProvider provider) => new("fediverse", "provider", provider.QueryValue() ?? "all");
  public static ReaderFilter Mapping(TopHashtagMapping mapping) => new("top-hashtags", "mapping", VouchaApiEndpoints.MappingValue(mapping));

  private static string NewsKind(NewsFeedKind kind) => kind switch
  {
    NewsFeedKind.News => "news",
    NewsFeedKind.Podcasts => "podcast-episodes",
    NewsFeedKind.Videos => "videos",
    _ => throw new ArgumentOutOfRangeException(nameof(kind)),
  };
}
