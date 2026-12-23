namespace Voucha.Client.Core.Content;

/// <summary>
/// Media that failed to play, so a rebuilt preview does not offer it again. Kept in memory until the
/// app quits, which is also the retry. A failure describes the media and not the viewer, so signing
/// out or switching accounts keeps it.
/// </summary>
internal static class FailedPlaybackMemory
{
  private const int Capacity = 100;
  private static readonly Lock Gate = new();
  private static readonly Queue<string> Oldest = new();
  private static readonly HashSet<string> Failed = new(StringComparer.Ordinal);

  public static bool Contains(Uri mediaUrl)
  {
    lock (Gate) return Failed.Contains(mediaUrl.AbsoluteUri);
  }

  public static void Add(Uri mediaUrl)
  {
    lock (Gate)
    {
      if (!Failed.Add(mediaUrl.AbsoluteUri)) return;
      Oldest.Enqueue(mediaUrl.AbsoluteUri);
      if (Oldest.Count > Capacity) Failed.Remove(Oldest.Dequeue());
    }
  }
}
