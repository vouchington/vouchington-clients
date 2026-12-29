using System.ComponentModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Content;

public sealed record UrlEmbedPreview(
    string? Title,
    string? Description,
    string? Provider,
    Uri? ThumbnailUrl,
    Uri? SourceUrl,
    Uri? PlayerUrl,
    Uri? Mp4Url = null,
    string? ArticleItemId = null) : INotifyPropertyChanged
{
  public event PropertyChangedEventHandler? PropertyChanged;

  /// <summary>An authorized provider player wins over <c>mp4_url</c>; nothing else can become a player.</summary>
  public UrlEmbedPlayback? Playback
  {
    get
    {
      if (SourceUrl is not { } source || !UrlEmbedPreviews.IsValidSource(source)) return null;
      var media = PlayerUrl ?? Mp4Url;
      if (media is null || FailedPlaybackMemory.Contains(media)) return null;
      return new(this, media, PlayerUrl is null, source);
    }
  }

  public bool CanPlay => Playback is not null;
  public bool HasPreview => Title is not null || Description is not null || Provider is not null ||
      ThumbnailUrl is not null || SourceUrl is not null || PlayerUrl is not null || Mp4Url is not null;
  public bool HasSource => SourceUrl is not null;

  internal void MarkPlaybackFailed(Uri mediaUrl)
  {
    FailedPlaybackMemory.Add(mediaUrl);
    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanPlay)));
  }

  public bool Equals(UrlEmbedPreview? other) =>
      other is not null &&
      (Title, Description, Provider, ThumbnailUrl, SourceUrl, PlayerUrl, Mp4Url, ArticleItemId) ==
      (other.Title, other.Description, other.Provider, other.ThumbnailUrl, other.SourceUrl, other.PlayerUrl, other.Mp4Url, other.ArticleItemId);

  public override int GetHashCode() =>
      HashCode.Combine(Title, Description, Provider, ThumbnailUrl, SourceUrl, PlayerUrl, Mp4Url, ArticleItemId);
}

/// <summary>A click-to-play source produced only by <see cref="UrlEmbedPreview.Playback"/>.</summary>
public sealed class UrlEmbedPlayback
{
  private readonly UrlEmbedPreview preview;

  internal UrlEmbedPlayback(UrlEmbedPreview preview, Uri mediaUrl, bool isDirectVideo, Uri sourceUrl)
  {
    this.preview = preview;
    MediaUrl = mediaUrl;
    IsDirectVideo = isDirectVideo;
    SourceUrl = sourceUrl;
  }

  public Uri MediaUrl { get; }
  public bool IsDirectVideo { get; }
  public Uri SourceUrl { get; }

  /// <summary>Withdraws playback so the card falls back to its outbound link.</summary>
  public void Fail() => preview.MarkPlaybackFailed(MediaUrl);
}

public static partial class UrlEmbedPreviews
{
  public static UrlEmbedPreview From(UrlEmbed? embed)
  {
    var tags = embed?.MetaTags;
    var source = SafeUri(embed?.SourceUrl);
    return new(
        First(embed?.Title, Tag(tags, "og:title"), Tag(tags, "twitter:title")),
        First(embed?.Description, Tag(tags, "og:description"), Tag(tags, "twitter:description")),
        First(embed?.ProviderName, Tag(tags, "og:site_name"), source?.Host),
        SafeUri(embed?.ThumbnailUrl),
        source,
        SafePlayer(embed?.PlayerUrl),
        SafeDirectVideo(embed?.Mp4Url),
        embed?.MediaType == "article" ? embed.RssFeedItemId : null);
  }

  public static bool IsApprovedPlayer(Uri? candidate) =>
      candidate is { IsAbsoluteUri: true, Scheme: "https", UserInfo: "", Host: not "" } &&
      HasExactHostAuthority(candidate) &&
      ((candidate.Host == "www.youtube-nocookie.com" && candidate.AbsolutePath.StartsWith("/embed/", StringComparison.Ordinal)) ||
       (candidate.Host == "player.vimeo.com" && candidate.AbsolutePath.StartsWith("/video/", StringComparison.Ordinal)) ||
       PeerTubePlayer().IsMatch(candidate.OriginalString));

  public static bool IsValidSource(Uri? candidate) =>
      candidate is { IsAbsoluteUri: true, Scheme: "https", UserInfo: "" } &&
      !string.IsNullOrEmpty(candidate.Host) &&
      HasExactHostAuthority(candidate);

  private static bool HasExactHostAuthority(Uri candidate)
  {
    var authority = candidate.OriginalString["https://".Length..].Split(['/', '?', '#'], 2)[0];
    return string.Equals(authority, candidate.Host, StringComparison.Ordinal);
  }

  private static Uri? SafePlayer(string? value)
  {
    if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !IsApprovedPlayer(uri)) return null;
    return uri;
  }

  // PeerTube players are accepted only in the exact form the server rebuilds, with P2P off.
  [GeneratedRegex(@"^https://video\.blender\.org/videos/embed/(?:[1-9A-HJ-NP-Za-km-z]{22}|[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12})\?p2p=0\z", RegexOptions.CultureInvariant)]
  private static partial Regex PeerTubePlayer();

  // Mirrors the web client's reviewed direct-video origins.
  private static Uri? SafeDirectVideo(string? value) =>
      value is not null &&
      (value.StartsWith("https://cdn.twit.tv/", StringComparison.Ordinal) ||
       value.StartsWith("https://twit.cachefly.net/", StringComparison.Ordinal)) &&
      Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
      string.Equals(uri.AbsoluteUri, value, StringComparison.Ordinal) &&
      uri.AbsolutePath.EndsWith(".mp4", StringComparison.Ordinal)
          ? uri
          : null;

  private static Uri? SafeUri(string? value) =>
      Uri.TryCreate(value, UriKind.Absolute, out var uri) && IsValidSource(uri) ? uri : null;

  private static string? Tag(IReadOnlyDictionary<string, JsonElement>? tags, string key)
  {
    if (tags is null) return null;
    foreach (var (candidate, value) in tags)
    {
      if (string.Equals(candidate, key, StringComparison.OrdinalIgnoreCase) && value.ValueKind == JsonValueKind.String)
        return value.GetString();
    }
    return null;
  }

  private static string? First(params string?[] values)
  {
    foreach (var value in values)
    {
      var trimmed = value?.Trim();
      if (!string.IsNullOrEmpty(trimmed)) return trimmed;
    }

    return null;
  }
}
