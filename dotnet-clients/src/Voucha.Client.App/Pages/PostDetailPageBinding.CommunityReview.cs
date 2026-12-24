using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public sealed partial class PostDetailPageBinding
{
  private CommunityReviewNoticeKeys? NoticeKeys =>
      viewModel.CommunityReviewState is { } state ? CommunityReviewNotice.KeysFor(state) : null;

  public bool ShowDiscussion => !viewModel.IsRootUnpublished;

  public bool HasCommunityReviewNotice => NoticeKeys is not null;

  public string? CommunityReviewNoticeTitle => NoticeKeys is { } keys ? localization.Localize(keys.Title) : null;

  public string? CommunityReviewNoticeDescription =>
      NoticeKeys is { } keys ? localization.Localize(keys.Description) : null;

  private void NotifyCommunityReview()
  {
    OnPropertyChanged(nameof(ShowDiscussion));
    OnPropertyChanged(nameof(HasCommunityReviewNotice));
    OnPropertyChanged(nameof(CommunityReviewNoticeTitle));
    OnPropertyChanged(nameof(CommunityReviewNoticeDescription));
  }
}
