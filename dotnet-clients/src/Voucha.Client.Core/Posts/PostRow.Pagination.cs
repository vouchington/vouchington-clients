namespace Voucha.Client.Core.Posts;

public sealed partial record PostRow
{
  // Keep the first position and local interactions, but take content and its visibility
  // from the latest page together. A missing placement revokes the previous thumbnail.
  internal static PostRow[] AppendPage(IReadOnlyList<PostRow> current, IReadOnlyList<PostRow> page)
  {
    var incoming = page.DistinctBy(row => row.Id, StringComparer.Ordinal)
        .ToDictionary(row => row.Id, StringComparer.Ordinal);
    var rows = new List<PostRow>(current.Count + incoming.Count);
    var seen = new HashSet<string>(StringComparer.Ordinal);
    foreach (var row in current)
    {
      if (!seen.Add(row.Id)) continue;
      rows.Add(incoming.TryGetValue(row.Id, out var latest)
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
    rows.AddRange(page.Where(row => seen.Add(row.Id)));
    return rows.ToArray();
  }
}
