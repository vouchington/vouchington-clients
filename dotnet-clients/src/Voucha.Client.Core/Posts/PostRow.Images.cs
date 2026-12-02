using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Posts;

public sealed partial record PostRow
{
  internal PostImagePlacement? InlineImageCandidate { get; init; }
  public PostImagePlacement? InlineImage => PostContentPolicy.CanShowInlineImages(ClearanceStatus, IsStaffViewer)
      ? InlineImageCandidate : null;
  public bool HasInlineImage => InlineImage is not null;
}
