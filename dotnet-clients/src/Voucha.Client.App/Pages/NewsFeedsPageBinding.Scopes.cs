namespace Voucha.Client.App.Pages;

public sealed partial class NewsFeedsPageBinding
{
  public string PrimaryScopeLabel => viewModel.PrimaryScopeLabel;

  public string AllItemsScopeLabel => viewModel.AllItemsScopeLabel;

  public string SourcesScopeLabel => viewModel.SourcesScopeLabel;

  public string AllSourcesScopeLabel => viewModel.AllSourcesScopeLabel;

  public bool IsYourFeedSelected => viewModel.IsYourFeedSelected;

  public bool IsAllNewsSelected => viewModel.IsAllNewsSelected;

  public bool IsYourSourcesSelected => viewModel.IsYourSourcesSelected;

  public bool IsAllSourcesSelected => viewModel.IsAllSourcesSelected;

  public bool IsSourceScopeSelected => viewModel.IsSourceScopeSelected;

  public bool IsArticleSourceFeedTypeSelected => viewModel.IsArticleSourceFeedTypeSelected;

  public bool IsPodcastSourceFeedTypeSelected => viewModel.IsPodcastSourceFeedTypeSelected;

  public bool IsVideoSourceFeedTypeSelected => viewModel.IsVideoSourceFeedTypeSelected;
}
