namespace Voucha.Client.Core.NewsFeeds;

/// <summary>Identifies one position report: the player that made it and its order within that player.</summary>
public readonly record struct PodcastPlaybackReport(Guid PlaybackSessionId, long Sequence);

/// <summary>
/// Held in memory by one player. The server ignores a report whose sequence is not newer than the
/// last saved one from the same session, so take the report together with the position it describes.
/// </summary>
public sealed class PodcastPlaybackSession
{
  private readonly Guid id = Guid.NewGuid();
  private long lastSequence;

  public PodcastPlaybackReport NextReport() => new(id, ++lastSequence);
}
