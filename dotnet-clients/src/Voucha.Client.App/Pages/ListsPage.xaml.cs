using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.App.Pages;

public partial class ListsPage : ContentPage
{
  private static readonly BindableProperty LocaleVersionProperty = BindableProperty.Create(
      "LocaleVersion", typeof(int), typeof(ListsPage), 0,
      propertyChanged: static (page, _, _) =>
      {
        if (page is ListsPage { follows: { Busy: false } model } lists) _ = lists.RefreshAsync(model, Task.CompletedTask);
      });
  private readonly ListsViewModel viewModel;

  private readonly ISessionStore session;
  private ListFollows? follows;
  private int generation;

  public ListsPage(ListsViewModel viewModel, ISessionStore sessionStore)
  {
    InitializeComponent();
    this.viewModel = viewModel;
    session = sessionStore;
    var binding = new ListsPageBinding(viewModel, sessionStore);
    binding.ViewerChanged += () =>
    {
      if (follows?.Active != true) _ = LoadFollowsAsync(session.Current);
    };
    BindingContext = binding;
    if (UiCopy.LocaleVersion is { } version)
      SetBinding(LocaleVersionProperty, new Binding(nameof(UiLocaleVersion.Version), source: version));
    ListsPaginationControl.LoadNextPageRequested += OnLoadMoreListsRequested;
    ItemsPaginationControl.LoadNextPageRequested += OnLoadMoreItemsRequested;
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    await LoadPageAsync();
  }

  internal async Task LoadPageAsync()
  {
    ((ListsPageBinding)BindingContext).AttachSessionChanged();
    var initial = ++generation;
    await viewModel.LoadAsync();
    if (initial == generation && follows?.Active != true) await LoadFollowsAsync(session.Current);
  }

  protected override void OnDisappearing()
  {
    generation++;
    follows = null;
    FollowControls.Children.Clear();
    ((ListsPageBinding)BindingContext).DetachSessionChanged();
    base.OnDisappearing();
  }

  internal async Task LoadFollowsAsync(SessionSnapshot viewer)
  {
    follows = viewModel.CreateFollows(session, viewer);
    FollowControls.Children.Clear();
    if (follows is { } model) await RefreshAsync(model, model.LoadAsync()).ConfigureAwait(true);
  }

  private async Task RefreshAsync(ListFollows model, Task update)
  {
    FollowControls.IsEnabled = false;
    await update.ConfigureAwait(true);
    if (follows != model) return;
    FollowControls.IsEnabled = true;
    FollowControls.Children.Clear();
    if (!model.Active) return;
    if (model.Error is { } error)
      FollowControls.Children.Add(UiCopy.Bind(new Label(), Label.TextProperty, error));
    if (model.PublicId is { } id)
    {
      if (model.Followed is { } followed)
        FollowControls.Children.Add(ChangeButton(model, id, !followed));
    }
    else
    {
      FollowControls.Children.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.ExtractedListsMyListsListsYouFollow));
      var number = 0;
      foreach (var row in model.Rows)
      {
        if (row.Name is { } name)
        {
          var open = new Button { Text = UiCopy.Resolve(name), LineBreakMode = LineBreakMode.WordWrap };
          open.Clicked += (_, _) =>
          {
            if (model.Active && follows == model && !model.Busy)
              _ = Navigation.PushAsync(new ListsPage(viewModel.OpenPublicList(row.Id), session));
          };
          var line = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
          line.Add(open);
          line.Add(ChangeButton(model, row.Id, false), 1);
          FollowControls.Children.Add(line);
        }
        else
        {
          var remove = new Button { Text = UiCopy.Format(UiMessageKey.ExtractedListsMyListsUnfollowUnavailable, ("number", ++number)) };
          remove.Clicked += (_, _) => Change(model, row.Id, false);
          FollowControls.Children.Add(remove);
        }
      }
    }
    if (model.CanLoad)
    {
      var more = UiCopy.Bind(new Button(), Button.TextProperty,
          model.Error is null ? UiMessageKey.NativeSwiftCommonLoadMore : UiMessageKey.NativeCommonRetry);
      more.Clicked += (_, _) =>
      {
        if (follows == model && !model.Busy) _ = RefreshAsync(model, model.LoadAsync());
      };
      FollowControls.Children.Add(more);
    }
  }

  private Button ChangeButton(ListFollows model, string id, bool follow)
  {
    var button = UiCopy.Bind(new Button(), Button.TextProperty,
        follow ? UiMessageKey.NativeDotnetDynamicFollow : UiMessageKey.NativeDotnetDynamicUnfollow);
    button.Clicked += (_, _) => Change(model, id, follow);
    return button;
  }

  private void Change(ListFollows model, string id, bool follow)
  {
    if (follows == model && !model.Busy) _ = RefreshAsync(model, model.ChangeAsync(id, follow));
  }

  private async void OnCreateClicked(object? sender, EventArgs e)
  {
    await viewModel.CreateListAsync(ListNameEntry.Text ?? string.Empty);
    ListNameEntry.Text = string.Empty;
  }

  private async void OnDeleteClicked(object? sender, EventArgs e)
  {
    if (viewModel.SelectedList is null) return;

    if (!await DisplayAlertAsync(
        UiCopy.Localize(UiMessageKey.NativeDotnetDynamicDeleteList),
        UiCopy.Format(UiMessageKey.NativeDotnetResidualDeleteNamedList, ("name", viewModel.SelectedList.Name)),
        UiCopy.Localize(UiMessageKey.NativeDotnetCsharpDelete),
        UiCopy.Localize(UiMessageKey.CommonCancel)).ConfigureAwait(true))
    {
      return;
    }

    await viewModel.DeleteSelectedListAsync();
  }

  private async void OnSaveClicked(object? sender, EventArgs e)
  {
    await viewModel.UpdateSelectedListAsync(
        viewModel.SelectedListName,
        viewModel.SelectedListDescription);
  }

  private async void OnImportClicked(object? sender, EventArgs e)
  {
    await viewModel.ImportCommunityAsync(CommunitySlugEntry.Text ?? string.Empty);
    CommunitySlugEntry.Text = string.Empty;
  }

  private async void OnAllClicked(object? sender, EventArgs e) =>
      await viewModel.SelectFilterAsync(ListItemFilter.All);

  private async void OnReadingClicked(object? sender, EventArgs e) =>
      await viewModel.SelectFilterAsync(ListItemFilter.Reading);

  private async void OnWatchClicked(object? sender, EventArgs e) =>
      await viewModel.SelectFilterAsync(ListItemFilter.Watch);

  private async void OnListenClicked(object? sender, EventArgs e) =>
      await viewModel.SelectFilterAsync(ListItemFilter.Listen);

  private async void OnListSelectionChanged(object? sender, SelectionChangedEventArgs e)
  {
    if (e.CurrentSelection.Count > 0 && e.CurrentSelection[0] is ListSummaryRow list && !viewModel.IsLoading)
    {
      await viewModel.SelectListAsync(list);
    }
  }

  private void OnListsThresholdReached(object? sender, EventArgs e) =>
      ListsPaginationControl.TryLoadAutomatically();

  private void OnItemsThresholdReached(object? sender, EventArgs e) =>
      ItemsPaginationControl.TryLoadAutomatically();

  private async void OnLoadMoreListsRequested(object? sender, EventArgs e) =>
      await viewModel.LoadMoreListsAsync().ConfigureAwait(true);

  private async void OnLoadMoreItemsRequested(object? sender, EventArgs e) =>
      await viewModel.LoadMoreItemsAsync().ConfigureAwait(true);
}
