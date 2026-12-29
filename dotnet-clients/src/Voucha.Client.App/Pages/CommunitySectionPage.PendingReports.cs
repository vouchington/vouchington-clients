using Voucha.Client.App.Controls;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Content;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private readonly CollectionView pendingReportsView = new()
  {
    ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
  };
  private readonly HybridPaginationControl pendingReportsPaginationControl = new()
  {
    PaginationId = "community-pending-reports",
  };
  private readonly VerticalStackLayout pendingReportsPanel = new() { Spacing = 8 };

  private void InitializePendingReportsPagination()
  {
    pendingReportsView.ItemTemplate = new DataTemplate(PendingReportTemplate);
    pendingReportsView.RemainingItemsThreshold = 2;
    pendingReportsView.RemainingItemsThresholdReached += (_, _) =>
    {
      if (viewModel.CanAutomaticallyLoadPendingReports)
        pendingReportsPaginationControl.TryLoadAutomatically();
    };
    pendingReportsPaginationControl.LoadNextPageRequested += async (_, _) =>
    {
      await viewModel.LoadMorePendingReportsAsync().ConfigureAwait(true);
      RenderPendingReports();
    };
    pendingReportsPanel.Children.Add(pendingReportsView);
    pendingReportsPanel.Children.Add(pendingReportsPaginationControl);
  }

  private View PendingReportTemplate()
  {
    var excerpt = new Label { AutomationId = "report-excerpt" };
    excerpt.SetBinding(Label.TextProperty, nameof(CommunityModerationRow.Excerpt));
    excerpt.BindingContextChanged += (_, _) =>
    {
      var preview = (excerpt.BindingContext as CommunityModerationRow)?.TargetContent?.Preview;
      excerpt.FlowDirection = AuthoredContentLanguage.Resolve(preview?.DeclaredLanguage, preview?.LinguaRsDetectedLanguage).Direction switch
      {
        AuthoredTextDirection.RightToLeft => FlowDirection.RightToLeft,
        AuthoredTextDirection.LeftToRight => FlowDirection.LeftToRight,
        _ => FlowDirection.MatchParent,
      };
    };
    excerpt.SetBinding(IsVisibleProperty, nameof(CommunityModerationRow.HasExcerpt));
    var open = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetModerationRebasedOpenTarget);
    open.SetBinding(IsVisibleProperty, nameof(CommunityModerationRow.CanOpenExcerpt));
    open.SetBinding(Button.CommandParameterProperty, nameof(CommunityModerationRow.TargetPath));
    open.Clicked += async (_, _) =>
    {
      if (open.CommandParameter is string path && Shell.Current is AppShell shell)
        await shell.OpenNativePathAsync(path).ConfigureAwait(true);
    };
    return new VerticalStackLayout { Spacing = 4, Children = { RowTemplate(), excerpt, open } };
  }

  private void RenderPendingReports()
  {
    pendingReportsPanel.IsVisible = section == CommunityDetailSurfaceSection.Moderation;
    if (!pendingReportsPanel.IsVisible) return;
    pendingReportsView.ItemsSource = viewModel.PendingReportRows;
    pendingReportsPaginationControl.HasMore = viewModel.HasMorePendingReports;
    pendingReportsPaginationControl.IsLoading = viewModel.IsLoadingMorePendingReports;
    pendingReportsPaginationControl.HasError = viewModel.HasPendingReportPaginationError;
  }

  private static bool AffectsPendingReports(string? propertyName) => propertyName is null or
      nameof(CommunityDetailViewModel.PendingReportRows) or
      nameof(CommunityDetailViewModel.HasMorePendingReports) or
      nameof(CommunityDetailViewModel.IsLoadingMorePendingReports) or
      nameof(CommunityDetailViewModel.HasPendingReportPaginationError);
}
