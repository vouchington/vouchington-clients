using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed partial record PostRow
{
  internal string? ShareDeliveryId { get; init; }
  internal UiText? ShareNoteText { get; init; }
  public bool HasShareNote => ShareNoteText.HasValue;
  public string? ShareNote => ShareNoteText is { } note ? L.Resolve(note) : null;
  private (string Post, string? Share) DeliveryKey => (Id, ShareDeliveryId);

  // Keep the first position and local interactions, but take content and its visibility
  // from the latest page together. A missing placement revokes the previous thumbnail.
  internal static PostRow[] AppendPage(IReadOnlyList<PostRow> current, IReadOnlyList<PostRow> page)
  {
    var incoming = page.DistinctBy(row => row.DeliveryKey)
        .ToDictionary(row => row.DeliveryKey);
    var rows = new List<PostRow>(current.Count + incoming.Count);
    var seen = new HashSet<(string Post, string? Share)>();
    foreach (var row in current)
    {
      if (!seen.Add(row.DeliveryKey)) continue;
      rows.Add(incoming.TryGetValue(row.DeliveryKey, out var latest)
          ? latest with
          {
            VoteScoreNet = row.VoteScoreNet,
            VoteCountUp = row.VoteCountUp,
            VoteCountDown = row.VoteCountDown,
            CurrentVoteChoice = row.CurrentVoteChoice,
            IsSaved = row.IsSaved,
            IsHidden = row.IsHidden,
          }
          : row);
    }
    rows.AddRange(page.Where(row => seen.Add(row.DeliveryKey)));
    return rows.ToArray();
  }
}
