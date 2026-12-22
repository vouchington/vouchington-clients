using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed class NewsFeedsViewModelVideoFeedTests
{
  private static readonly (string Id, string Field, string? Value)[] Sources =
  [
    ("youtube", "player_url", "https://www.youtube-nocookie.com/embed/video-1"),
    ("vimeo", "player_url", "https://player.vimeo.com/video/123"),
    ("peertube", "player_url", "https://video.blender.org/videos/embed/2sPJnqdwDZ5ksKsUs2Sdau?p2p=0"),
    ("mp4", "mp4_url", "https://cdn.twit.tv/episode.mp4"),
    ("outbound", "title", "Outbound only"),
  ];

  [Theory]
  [InlineData(NewsFeedScope.YourVideos, "/api/v1/feeds/rss_feed_items/any?limit=20&media_type=video")]
  [InlineData(NewsFeedScope.AllVideos, "/api/v1/rss-feed-items?limit=20&media_type=video")]
  public async Task VideoFeedsFollowTheCursorAndKeepEveryItem(NewsFeedScope scope, string firstPath)
  {
    var handler = new RecordingHandler(
    [
      new RecordedResponse(Page(Sources[..2], "next")),
      new RecordedResponse(Page(Sources[2..], null)),
    ]);
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    using var viewModel = new NewsFeedsViewModel(new ApiNewsFeedService(client), NewsFeedKind.Videos, scope);

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    await viewModel.LoadMoreAsync(TestContext.Current.CancellationToken);

    Assert.Equal(
        [firstPath, firstPath.Replace("?", "?after=next&", StringComparison.Ordinal)],
        handler.Requests.Select(request => request.PathAndQuery));
    Assert.Equal(Sources.Select(source => source.Id), viewModel.Items.Select(item => item.Id));
    Assert.False(viewModel.HasMore);
    Assert.Equal(
        [false, false, false, true, null],
        viewModel.Items.Select(item => item.EmbedPreview?.Playback?.IsDirectVideo));
    Assert.All(viewModel.Items, item => Assert.False(item.HasMediaPlayback));
    Assert.True(viewModel.Items[^1].EmbedPreview?.HasSource);
  }

  private static string Page((string Id, string Field, string? Value)[] sources, string? cursor) =>
      JsonSerializer.Serialize(new Dictionary<string, object?>
      {
        ["results"] = sources.Select(source => new Dictionary<string, string> { ["id"] = source.Id }),
        ["page_info"] = new Dictionary<string, object?> { ["has_next_page"] = cursor is not null, ["end_cursor"] = cursor },
        ["rss_feed_items"] = sources.ToDictionary(source => source.Id, source => new Dictionary<string, object>
        {
          ["id"] = source.Id,
          ["media_type"] = "video",
          ["published_at"] = "2026-06-28T10:00:00Z",
          ["rss_feed"] = new Dictionary<string, object> { ["id"] = "feed-1", ["title"] = "Channel", ["feed_type"] = "video" },
          ["rss_feed_sources"] = Array.Empty<object>(),
        }),
        ["rss_feed_item_embeds"] = sources.ToDictionary(source => source.Id, source => new Dictionary<string, string?>
        {
          ["source_url"] = $"https://example.com/{source.Id}",
          [source.Field] = source.Value,
        }),
      });
}
