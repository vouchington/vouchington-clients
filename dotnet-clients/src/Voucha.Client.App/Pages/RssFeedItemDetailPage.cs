using Microsoft.Maui.ApplicationModel;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Localization;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.FollowerDistributions;

namespace Voucha.Client.App.Pages;

public sealed partial class RssFeedItemDetailPage : ContentPage
{
  private readonly RssFeedItemDetailViewModel viewModel;
  private readonly IServiceProvider serviceProvider;
  private readonly ISessionStore sessionStore;
  private readonly EventHandler<SessionChangedEventArgs> sessionChangedHandler;
  private readonly Button followerSend;
  private readonly SessionChangedSubscription sessionChangedSubscription = new();

  public RssFeedItemDetailPage(
      IRssFeedItemDetailService service,
      IServiceProvider serviceProvider,
      string itemId,
      NewsFeedItemKind kind,
      IUiLocalization localization,
      IUiLocaleController localeController)
  {
    this.serviceProvider = serviceProvider;
    sessionStore = serviceProvider.GetRequiredService<ISessionStore>();
    viewModel = new(
        service,
        itemId,
        kind,
        localization,
        localeController,
        serviceProvider.GetRequiredService<IProductSurfaceAnalytics>(), sessionStore);
    BindingContext = viewModel;
    Title = UiCopy.Localize(UiMessageKey.NativeTaxonomyListsRssFeedItem);
    sessionChangedHandler = (_, _) => MainThread.BeginInvokeOnMainThread(RefreshViewer);

    var image = new Image { HeightRequest = 220, Aspect = Aspect.AspectFill };
    image.SetBinding(Image.SourceProperty, "Detail.Item.ThumbnailUrl");
    var embedPreview = CreateEmbedPreview();
    var hackerNews = new HackerNewsReferencesView { ShowDetails = true };
    hackerNews.ReferenceOpened = link =>
    {
      if (viewModel.Detail?.Item is { } item)
        serviceProvider.RecordReaderClick(ReaderClick.ArticleReference(item.Id, link.ItemId), link.Url);
    };
    hackerNews.SetBinding(HackerNewsReferencesView.PresentationProperty, nameof(RssFeedItemDetailViewModel.HackerNews));
    var source = BoundLabel(nameof(RssFeedItemDetailViewModel.UserContentSource), 13, FontAttributes.Bold);
    var title = BoundLabel(nameof(RssFeedItemDetailViewModel.UserContentTitle), 24, FontAttributes.Bold);
    var summary = new NativeHtmlContentView();
    summary.SetBinding(NativeHtmlContentView.HtmlProperty, "Detail.ContentHtml");
    summary.SetBinding(NativeHtmlContentView.FallbackProperty, nameof(RssFeedItemDetailViewModel.ExternalContentSummary));
    var duration = BoundLabel("Detail.Item.DurationText", 13);
    duration.SetBinding(IsVisibleProperty, "Detail.Item.HasDuration");
    var published = BoundLabel(nameof(RssFeedItemDetailViewModel.LocalizedPublishedAt), 13);
    var votes = BoundLabel(nameof(RssFeedItemDetailViewModel.LocalizedVoteCounts), 13);
    var bookmarks = BoundLabel(nameof(RssFeedItemDetailViewModel.LocalizedSavedState), 13);
    var hidden = BoundLabel(nameof(RssFeedItemDetailViewModel.LocalizedHiddenState), 13);
    var error = BoundLabel(nameof(RssFeedItemDetailViewModel.ErrorMessage), 14);
    error.TextColor = Colors.IndianRed;

    var read = new Button { AutomationId = "rss-item-read" };
    read.SetBinding(Button.TextProperty, nameof(RssFeedItemDetailViewModel.ReadActionLabel));
    read.SetBinding(IsVisibleProperty, nameof(RssFeedItemDetailViewModel.CanChangeRead));
    read.SetBinding(IsEnabledProperty, nameof(RssFeedItemDetailViewModel.ReadActionEnabled));
    read.Clicked += async (_, _) => await viewModel.ChangeReadAsync().ConfigureAwait(true);
    var retry = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeSwiftCommonTryAgain);
    retry.SetBinding(IsVisibleProperty, nameof(RssFeedItemDetailViewModel.HasError));
    retry.Clicked += async (_, _) => await viewModel.RetryAsync().ConfigureAwait(true);
    var play = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetMediaPlaybackPlay);
    play.SetBinding(IsVisibleProperty, "Detail.Item.HasMediaPlayback");
    play.Clicked += OnPlayClicked;
    var playEmbed = UiCopy.Bind(new Button { AutomationId = "rss-embed-play" }, Button.TextProperty, UiMessageKey.NativeDotnetMediaPlaybackPlay);
    playEmbed.SetBinding(IsVisibleProperty, "Detail.Item.EmbedPreview.CanPlay");
    playEmbed.Clicked += OnEmbedPlayClicked;
    var videoUnavailable = UiCopy.Bind(
        new Label { VerticalTextAlignment = TextAlignment.Center, FontSize = 13 },
        Label.TextProperty,
        UiMessageKey.NativeDotnetMediaPlaybackVideoUnavailable);
    videoUnavailable.SetBinding(IsVisibleProperty, "Detail.Item.IsEmbedOnlyVideoUnavailable");
    var open = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeSwiftPodcastPlaybackOpenSource);
    open.SetBinding(IsVisibleProperty, "Detail.Item.CanOpenExternally");
    open.Clicked += OnOpenClicked;
    var embedOpen = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeSwiftPodcastPlaybackOpenSource);
    embedOpen.SetBinding(IsVisibleProperty, "Detail.Item.EmbedPreview.HasSource");
    embedOpen.Clicked += OnEmbedOpenClicked;
    followerSend = UiCopy.Bind(
        new Button(),
        Button.TextProperty,
        new UiMessageKey("native.swift.followerDistribution.actions"));
    followerSend.Clicked += OnFollowerSendClicked;
    RefreshFollowerSendVisibility();

    var close = UiCopy.Bind(new Button { AutomationId = "rss-item-close" }, Button.TextProperty, UiMessageKey.NativeDotnetCsharpClose);
    close.Clicked += async (_, _) =>
    {
      var stack = Navigation.NavigationStack;
      if (!close.IsEnabled || stack.Count < 2 || stack[^1] != this) return;
      close.IsEnabled = false;
      try
      {
        if (await Navigation.PopAsync().ConfigureAwait(true) == this) viewModel.ClosedWithButton();
      }
      finally { close.IsEnabled = true; }
    };
    Content = new ScrollView
    {
      Content = new VerticalStackLayout
      {
        Padding = 20,
        Spacing = 10,
        Children =
        {
          image, source, title, hackerNews, embedPreview, summary, duration, published, votes, bookmarks, hidden,
          new HorizontalStackLayout { Spacing = 8, Children = { play, playEmbed, videoUnavailable, open, embedOpen, followerSend } },
          read, error, retry, close,
        },
      },
    };
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    AttachSessionChanged();
    await viewModel.EnsureViewerAsync().ConfigureAwait(true);
    RefreshFollowerSendVisibility();
  }

  private async void RefreshViewer()
  {
    if (!sessionChangedSubscription.IsAttached) return;
    var reload = viewModel.EnsureViewerAsync();
    RefreshFollowerSendVisibility();
    await reload.ConfigureAwait(true);
    RefreshFollowerSendVisibility();
  }

  protected override void OnDisappearing()
  {
    DetachSessionChanged();
    viewModel.Deactivate();
    base.OnDisappearing();
  }

  private async void OnPlayClicked(object? sender, EventArgs args)
  {
    if (viewModel.Detail?.Item is not { HasMediaPlayback: true } item) return;
    await Navigation.PushAsync(new MediaPlaybackPage(
        item,
        serviceProvider.GetRequiredService<VouchaApiClient>(),
        serviceProvider.GetRequiredService<ISessionStore>(),
        serviceProvider.GetRequiredService<IUiLocaleController>(), serviceProvider.GetService<IProductSurfaceAnalytics>())).ConfigureAwait(true);
  }

  private async void OnOpenClicked(object? sender, EventArgs args)
  {
    if (viewModel.Detail?.Item is { Link: { } link } item)
    {
      serviceProvider.RecordReaderClick(ReaderClick.Article(item.Id), link);
      await Launcher.Default.OpenAsync(link);
    }
  }

  private async void OnFollowerSendClicked(object? sender, EventArgs args)
  {
    if (viewModel.Detail?.Item is { Id: { } id } && FollowerDistributionActions.CanSendRssItem(sessionStore))
      await FollowerDistributionActions.ShowAsync(this, serviceProvider, sessionStore, FollowerDistributionTargetKind.RssFeedItem, id);
  }

  private static Label BoundLabel(
      string path,
      double fontSize,
      FontAttributes attributes = FontAttributes.None,
      string? format = null)
  {
    var label = new Label { FontSize = fontSize, FontAttributes = attributes };
    label.SetBinding(Label.TextProperty, new Binding(path, stringFormat: format));
    return label;
  }

  private void RefreshFollowerSendVisibility()
  {
    viewModel.NotifyReadState();
    followerSend.IsVisible =
        viewModel.Detail?.Item.HasItemActions == true && FollowerDistributionActions.CanSendRssItem(sessionStore);
  }

  private void AttachSessionChanged() =>
      sessionChangedSubscription.TryAttach(sessionStore, sessionChangedHandler);

  private void DetachSessionChanged() =>
      sessionChangedSubscription.TryDetach(sessionStore, sessionChangedHandler);
}
