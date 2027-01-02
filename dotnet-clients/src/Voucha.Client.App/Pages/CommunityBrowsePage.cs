using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public sealed class CommunityBrowsePage : ContentPage
{
  private readonly CommunityBrowseViewModel viewModel;
  private readonly ISessionStore sessionStore;
  private readonly AppConfig config;
  private readonly EventHandler<SessionChangedEventArgs> sessionChangedHandler;
  private readonly Entry queryEntry = UiCopy.Bind(new Entry(), Entry.PlaceholderProperty, UiMessageKey.NativeSwiftCommunitiesSearchCommunities);
  private readonly Picker sortPicker = UiCopy.Bind(new Picker(), Picker.TitleProperty, UiMessageKey.NativeSwiftModerationReportsSort);
  private readonly Label errorLabel = new() { TextColor = Colors.Red };
  private readonly Button searchButton = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetCsharpSearch);
  private readonly CollectionView resultsView = new() { ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems };
  private bool lastSearchWasStaff;
  private string? viewerId;

  public CommunityBrowsePage(CommunityBrowseViewModel viewModel, ISessionStore sessionStore, AppConfig? config = null,
      Core.Analytics.IProductSurfaceAnalytics? signals = null)
  {
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    this.sessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
    this.config = config ?? AppConfig.FromAssembly(typeof(CommunityBrowsePage).Assembly);
    lastSearchWasStaff = IsStaffViewer();
    viewerId = sessionStore.Current.Identity?.Id;
    sessionChangedHandler = (_, _) => Dispatcher.Dispatch(() => _ = RefreshAfterSessionChangedAsync());
    BindingContext = viewModel;
    SetDynamicResource(TitleProperty, UiMessageKey.NativeDotnetCsharpCommunitiesCommunities.Value);
    viewModel.PropertyChanged += OnPropertyChanged;
    searchButton.Clicked += async (_, _) => await RunSearchAsync().ConfigureAwait(true);

    ReaderViewport? viewport = signals is Core.Analytics.IReaderImpressionAnalytics sink
        ? new(this, resultsView, sink, () => viewModel.DisplayedList, item => (item as CommunityBrowseRow)?.Id) : null;
    resultsView.ItemTemplate = new DataTemplate(() =>
    {
      var avatar = new Image
      {
        WidthRequest = 56,
        HeightRequest = 56,
        Aspect = Aspect.AspectFill,
        AutomationId = "community-profile-image",
      };
      avatar.SetBinding(Image.SourceProperty, new Binding(
          nameof(CommunityBrowseRow.ProfileImagePlacement),
          converter: new PlacementImageSourceConverter(this.config, 96)));
      avatar.SetBinding(IsVisibleProperty, nameof(CommunityBrowseRow.HasProfileImage));
      AutomationProperties.SetIsInAccessibleTree(avatar, false);
      var title = new Label { FontAttributes = FontAttributes.Bold };
      title.SetBinding(Label.TextProperty, nameof(CommunityBrowseRow.Name));
      var subtitle = new Label();
      subtitle.SetBinding(Label.TextProperty, nameof(CommunityBrowseRow.Slug));
      var provenance = new Label { FontSize = 12, AutomationId = "CommunityPublicProvenance" };
      provenance.SetBinding(Label.TextProperty, nameof(CommunityBrowseRow.LocalizedProvenanceLabel));
      provenance.SetBinding(IsVisibleProperty, nameof(CommunityBrowseRow.HasProvenance));
      var staffChannel = new Label { FontSize = 12, AutomationId = "CommunityStaffChannel" };
      staffChannel.SetBinding(Label.TextProperty, nameof(CommunityBrowseRow.StaffChannelLabel));
      staffChannel.SetBinding(IsVisibleProperty, nameof(CommunityBrowseRow.HasStaffChannel));
      var personalBans = CommunityBanLink.Create();
      personalBans.SetBinding(IsVisibleProperty, nameof(CommunityBrowseRow.HasActiveBan));
      var counts = new Label();
      counts.SetBinding(Label.TextProperty, new Binding(nameof(CommunityBrowseRow.MemberCount), stringFormat: "{0} members"));
      var postCount = new Label();
      postCount.SetBinding(Label.TextProperty, new Binding(nameof(CommunityBrowseRow.PostCount), stringFormat: "{0} posts"));
      var card = new VerticalStackLayout
      {
        Spacing = 4,
        Padding = 0,
        Children =
        {
          new HorizontalStackLayout { Spacing = 8, Children = { avatar, new VerticalStackLayout { Children = { title, subtitle } } } },
          provenance,
          staffChannel,
          counts,
          postCount,
          personalBans,
        },
      };
      if (viewport is not null) card.Loaded += (_, _) => viewport.Track(card);
      return card;
    });

    Content = new VerticalStackLayout
    {
      Padding = 16,
      Spacing = 12,
      Children =
      {
        queryEntry,
        SortPicker(),
        searchButton,
        errorLabel,
        resultsView,
      },
    };
  }

  private Picker SortPicker()
  {
    RefreshSortLabels();
    sortPicker.SelectedIndexChanged += async (_, _) =>
    {
      if (sortPicker.SelectedIndex >= 0 && sortPicker.SelectedIndex != (int)viewModel.Sort)
        await RunSearchAsync((CommunityBrowseSort)sortPicker.SelectedIndex).ConfigureAwait(true);
    };
    return sortPicker;
  }

  private void RefreshSortLabels()
  {
    sortPicker.ItemsSource = viewModel.SortLabels.ToArray();
    sortPicker.SelectedIndex = (int)viewModel.Sort;
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    sessionStore.SessionChanged += sessionChangedHandler;
    var changed = ClearChangedViewer();
    Render();
    if (changed || viewModel.Results.Count == 0 || lastSearchWasStaff != IsStaffViewer())
    {
      await RunSearchAsync().ConfigureAwait(true);
    }
  }

  protected override void OnDisappearing()
  {
    sessionStore.SessionChanged -= sessionChangedHandler;
    base.OnDisappearing();
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Native page search failures are displayed in page state.")]
  private async Task RunSearchAsync(CommunityBrowseSort? sort = null)
  {
    try
    {
      await SearchAsync(sort).ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      errorLabel.Text = ex.Message;
      errorLabel.IsVisible = true;
    }
  }

  private async Task SearchAsync(CommunityBrowseSort? sort)
  {
    var requestedAsStaff = IsStaffViewer();
    viewModel.Query = queryEntry.Text ?? string.Empty;
    if (sort.HasValue) await viewModel.ChangeSortAsync(sort.Value).ConfigureAwait(true);
    else await viewModel.SearchAsync().ConfigureAwait(true);
    if (viewModel.State == LoadState.Loaded && requestedAsStaff == IsStaffViewer()) lastSearchWasStaff = requestedAsStaff;
    Render();
  }

  private async Task RefreshAfterSessionChangedAsync()
  {
    var changed = ClearChangedViewer();
    Render();
    if (changed || lastSearchWasStaff != IsStaffViewer()) await RunSearchAsync().ConfigureAwait(true);
  }

  private bool ClearChangedViewer()
  {
    var next = sessionStore.Current.Identity?.Id;
    if (next == viewerId) return false;
    viewerId = next;
    viewModel.ResetForViewerChange();
    return true;
  }

  private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName == nameof(CommunityBrowseViewModel.SortLabels)) RefreshSortLabels();
    else Render();
  }

  private void Render()
  {
    errorLabel.Text = viewModel.ErrorMessage ?? string.Empty;
    errorLabel.IsVisible = viewModel.HasError;
    var isStaffViewer = IsStaffViewer();
    resultsView.ItemsSource = viewModel.Results.Select(row => row with
    {
      IsStaffViewer = isStaffViewer,
      HasActiveBan = row.HasActiveBan && viewerId is not null && viewerId == sessionStore.Current.Identity?.Id,
    }).ToArray();
  }

  private bool IsStaffViewer() => sessionStore.Current.Identity?.Roles?.Any(role =>
      role is "administrator" or "moderator") == true;
}
