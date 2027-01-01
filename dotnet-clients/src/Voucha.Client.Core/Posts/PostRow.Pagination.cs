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
    var interactions = current.DistinctBy(row => row.Id, StringComparer.Ordinal)
        .ToDictionary(row => row.Id, StringComparer.Ordinal);
    var incoming = page.DistinctBy(row => row.DeliveryKey)
        .ToDictionary(row => row.DeliveryKey, row => interactions.TryGetValue(row.Id, out var local)
            ? row with
            {
              VoteScoreNet = local.VoteScoreNet,
              VoteCountUp = local.VoteCountUp,
              VoteCountDown = local.VoteCountDown,
              CurrentVoteChoice = local.CurrentVoteChoice,
              IsSaved = local.IsSaved,
              IsHidden = local.IsHidden,
            }
            : row);
    return current.Concat(page).DistinctBy(row => row.DeliveryKey)
        .Select(row => incoming.GetValueOrDefault(row.DeliveryKey, row)).ToArray();
  }
}
