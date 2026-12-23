using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Xunit;

namespace Voucha.Client.Core.Tests.Content;

public sealed class UrlEmbedPlaybackTests
{
  private const string Source = "https://example.com/article";
  private const string Mp4 = "https://cdn.twit.tv/promo/episode.mp4";

  [Theory]
  [InlineData("https://www.youtube-nocookie.com/embed/video-1")]
  [InlineData("https://player.vimeo.com/video/123")]
  [InlineData("https://video.blender.org/videos/embed/2sPJnqdwDZ5ksKsUs2Sdau?p2p=0")]
  public void AuthorizedProviderPlayerWinsOverMp4(string player)
  {
    var playback = UrlEmbedPreviews.From(new UrlEmbed(SourceUrl: Source, PlayerUrl: player, Mp4Url: Mp4)).Playback;

    Assert.NotNull(playback);
    Assert.False(playback.IsDirectVideo);
    Assert.Equal(player, playback.MediaUrl.OriginalString);
    Assert.Equal(new Uri(Source), playback.SourceUrl);
  }

  [Theory]
  [InlineData(null, Mp4)]
  [InlineData("https://example.com/embed/video-1", Mp4)]
  [InlineData(null, "https://twit.cachefly.net/promo/episode.mp4")]
  public void Mp4PlaysWithoutAnAuthorizedProviderPlayer(string? player, string mp4)
  {
    var embed = JsonSerializer.Deserialize<UrlEmbed>(JsonSerializer.Serialize(
        new Dictionary<string, string?> { ["source_url"] = Source, ["player_url"] = player, ["mp4_url"] = mp4 }))!;

    var playback = UrlEmbedPreviews.From(embed).Playback;

    Assert.NotNull(playback);
    Assert.True(playback.IsDirectVideo);
    Assert.Equal(mp4, playback.MediaUrl.AbsoluteUri);
  }

  [Fact]
  public void NoOtherFieldBecomesAPlayerWithoutMp4Url()
  {
    var preview = UrlEmbedPreviews.From(new UrlEmbed(
        SourceUrl: "https://cdn.twit.tv/promo/link.mp4",
        MediaType: "video",
        EnclosureUrl: Mp4,
        EnclosureType: "video/mp4"));

    Assert.Null(preview.Playback);
    Assert.False(preview.CanPlay);
    Assert.True(preview.HasSource);
  }

  [Theory]
  [InlineData("http://cdn.twit.tv/episode.mp4")]
  [InlineData("https://cdn.twit.tv.example.com/episode.mp4")]
  [InlineData("https://user@cdn.twit.tv/episode.mp4")]
  [InlineData("https://cdn.twit.tv:8443/episode.mp4")]
  [InlineData("https://cdn.twit.tv/episode.mov")]
  [InlineData("https://cdn.twit.tv/promo/../episode.mp4")]
  [InlineData("https://example.com/episode.mp4")]
  public void RejectsMp4UrlsOutsideTheReviewedForm(string url)
  {
    Assert.Null(UrlEmbedPreviews.From(new UrlEmbed(SourceUrl: Source, Mp4Url: url)).Playback);
  }

  [Fact]
  public void PlaybackNeedsASafeSourceToFallBackTo()
  {
    Assert.Null(UrlEmbedPreviews.From(new UrlEmbed(SourceUrl: "http://example.com/a", Mp4Url: Mp4)).Playback);
  }

  [Fact]
  public void FailedPlaybackWithdrawsThePlayerAndKeepsTheOutboundLink()
  {
    // Failures outlive the preview, so each failing test uses media of its own.
    var preview = UrlEmbedPreviews.From(new UrlEmbed(SourceUrl: Source, Mp4Url: UniqueMp4()));
    var changes = new List<string?>();
    preview.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

    preview.Playback!.Fail();

    Assert.False(preview.CanPlay);
    Assert.Null(preview.Playback);
    Assert.True(preview.HasSource);
    Assert.Equal([nameof(UrlEmbedPreview.CanPlay)], changes);
  }

  [Fact]
  public void FailedMediaStaysWithdrawnWhenThePreviewIsBuiltAgain()
  {
    var embed = new UrlEmbed(SourceUrl: Source, Mp4Url: UniqueMp4());
    UrlEmbedPreviews.From(embed).Playback!.Fail();

    var rebuilt = UrlEmbedPreviews.From(embed);

    Assert.False(rebuilt.CanPlay);
    Assert.True(rebuilt.HasSource);
    Assert.True(UrlEmbedPreviews.From(new UrlEmbed(SourceUrl: Source, Mp4Url: UniqueMp4())).CanPlay);
  }

  [Fact]
  public void OnlyTheLatestHundredFailuresAreRemembered()
  {
    var embeds = Enumerable.Range(0, 101)
        .Select(_ => new UrlEmbed(SourceUrl: Source, Mp4Url: UniqueMp4()))
        .ToArray();

    foreach (var embed in embeds) UrlEmbedPreviews.From(embed).Playback!.Fail();

    Assert.True(UrlEmbedPreviews.From(embeds[0]).CanPlay);
    Assert.False(UrlEmbedPreviews.From(embeds[1]).CanPlay);
  }

  private static string UniqueMp4() => $"https://cdn.twit.tv/promo/{Guid.NewGuid():N}.mp4";
}
