using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Layouts;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.App.Pages;

public partial class TopicExperiencesPage : ContentPage
{
  private bool visible;
  private string? visitAccount;
  private const double DotSize = 28;

  private readonly IProductSurfaceAnalytics? analytics;
  private readonly TopicExperiencesViewModel viewModel;
  private readonly ISessionStore sessionStore;
  private readonly string topicIdOrSlug;
  private readonly Func<NativeRoutePath, Task> openPath;
  private readonly EventHandler<SessionChangedEventArgs> sessionChangedHandler;

  public TopicExperiencesPage(
      TopicExperiencesViewModel viewModel,
      ISessionStore sessionStore,
      string topicIdOrSlug,
      Func<NativeRoutePath, Task> openPath, IProductSurfaceAnalytics? analytics = null)
  {
    InitializeComponent();
    this.analytics = analytics;
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    this.sessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
    this.topicIdOrSlug = topicIdOrSlug;
    this.openPath = openPath ?? throw new ArgumentNullException(nameof(openPath));
    sessionChangedHandler = (_, _) => MainThread.BeginInvokeOnMainThread(() =>
    {
      if (visible) _ = LoadAsync();
    });
    BindingContext = viewModel;
    viewModel.PropertyChanged += OnViewModelPropertyChanged;
    AttachExperienceViewport();
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    if (visible) return;
    visible = true;
    sessionStore.SessionChanged += sessionChangedHandler;
    _ = LoadAsync();
  }

  protected override void OnDisappearing()
  {
    visible = false;
    visitAccount = null;
    viewModel.TopicResolved = null;
    sessionStore.SessionChanged -= sessionChangedHandler;
    base.OnDisappearing();
  }

  internal Task LoadAsync()
  {
    var account = sessionStore.Current.Identity?.Id;
    viewModel.UseAccount(account);
    if (visible && visitAccount != account)
    {
      visitAccount = account;
      viewModel.TopicResolved = analytics?.PrepareEntityVisit(EntityPage.Topic);
    }
    return RunAsync(() => viewModel.ShowAsync(topicIdOrSlug));
  }

  private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName == nameof(TopicExperiencesViewModel.Rows)) experienceViewport?.Rebind();
    if (e.PropertyName != nameof(TopicExperiencesViewModel.Dots)) return;
    TimelinePlot.Clear();
    foreach (var dot in viewModel.Dots)
    {
      var button = new Button
      {
        BackgroundColor = Color.FromArgb(dot.Row.Color),
        CornerRadius = (int)(DotSize / 2),
        Padding = 0,
        CommandParameter = dot.Row.TargetPath,
      };
      button.Clicked += OnExperienceClicked;
      SemanticProperties.SetDescription(button, dot.Row.Name);
      ToolTipProperties.SetText(button, dot.Row.Name);
      AbsoluteLayout.SetLayoutFlags(button, AbsoluteLayoutFlags.XProportional);
      AbsoluteLayout.SetLayoutBounds(button, new Rect(dot.X, dot.Y, DotSize, DotSize));
      TimelinePlot.Add(button);
    }
  }

  private async void OnExperienceClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: NativeRoutePath path }) await RunAsync(() => openPath(path));
  }

  private async void OnRetrySummaryClicked(object? sender, EventArgs e) =>
      await RunAsync(() => viewModel.ReloadSummaryAsync());

  private async void OnSearch(object? sender, EventArgs e) =>
      await RunAsync(() => viewModel.ApplyFiltersAsync(viewModel.Hot));

  private async void OnSortChanged(object? sender, ToggledEventArgs e)
  {
    if (e.Value == viewModel.Hot) return;
    analytics?.RecordFilter(ReaderFilter.PostSort(e.Value));
    await RunAsync(() => viewModel.ApplyFiltersAsync(e.Value));
  }

  private async void OnTimeRangeSelected(object? sender, string value)
  {
    if (value != viewModel.TimeRange.RequestValue) analytics?.RecordFilter(ReaderFilter.PostRange(value));
    await RunAsync(() => viewModel.SelectTimeRangeAsync(value));
  }

  private async void OnLoadMoreClicked(object? sender, EventArgs e) =>
      await RunAsync(() => viewModel.LoadMoreAsync());

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI event handlers must not throw.")]
  private static async Task RunAsync(Func<Task> work)
  {
    try
    {
      await work().ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }
}
