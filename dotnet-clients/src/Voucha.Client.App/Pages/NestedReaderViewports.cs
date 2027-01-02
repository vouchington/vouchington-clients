using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.App.Pages;

public partial class ProfilePage
{
  private ReaderViewport? historyViewport;

  private void AttachHistoryViewport()
  {
    if (serviceProvider?.GetService(typeof(IProductSurfaceAnalytics)) is IReaderImpressionAnalytics signals)
      historyViewport = new(this, HistoryList, signals, () => viewModel.IsPostsScope ? viewModel.DisplayedHistory : null,
          item => (item as PostRow)?.Id, outer: ProfileScroll);
  }

  private void OnHistoryCardLoaded(object? sender, EventArgs args)
  {
    if (sender is VisualElement row) historyViewport?.Track(row);
  }
}

public partial class TopicExperiencesPage
{
  private ReaderViewport? experienceViewport;

  private void AttachExperienceViewport()
  {
    if (analytics is IReaderImpressionAnalytics signals)
      experienceViewport = new(this, ExperienceRows, () => viewModel.Rows, signals, () => viewModel.DisplayedList,
          item => (item as TopicExperienceRow)?.Id, outer: ExperienceScroll);
  }

  private void OnExperienceRowLoaded(object? sender, EventArgs args)
  {
    if (sender is VisualElement row) experienceViewport?.Track(row);
  }
}

public abstract partial class CommunitySectionPage
{
  private ReaderViewport? sectionViewport;

  private void AttachSectionViewport()
  {
    if (section is not (CommunityDetailSurfaceSection.News or CommunityDetailSurfaceSection.Posts) ||
        serviceProvider?.GetService(typeof(IProductSurfaceAnalytics)) is not IReaderImpressionAnalytics signals) return;
    var kind = section == CommunityDetailSurfaceSection.News ? "community_news" : "community_posts";
    sectionViewport = new(this, rowsView, signals,
        () => viewModel.Community is { } community ? new(new(kind, community.Id), section) : null,
        item => (item as CommunitySummaryRow)?.Id, outer: Content as ScrollView);
  }

  private View TrackedRow()
  {
    var row = RowTemplate();
    if (sectionViewport is { } viewport) row.Loaded += (_, _) => viewport.Track(row);
    return row;
  }
}
