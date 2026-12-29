using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private VerticalStackLayout EmbedPreviewView()
  {
    var image = new Image { HeightRequest = 160, Aspect = Aspect.AspectFit };
    image.SetBinding(Image.SourceProperty, "EmbedPreview.ThumbnailUrl");
    var provider = new Label { FontSize = 12 };
    provider.SetBinding(Label.TextProperty, "EmbedPreview.Provider");
    var embedTitle = new Label { FontAttributes = FontAttributes.Bold };
    embedTitle.SetBinding(Label.TextProperty, "EmbedPreview.Title");
    var description = new Label { FontSize = 12 };
    description.SetBinding(Label.TextProperty, "EmbedPreview.Description");
    var play = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetMediaPlaybackPlay);
    play.SetBinding(IsVisibleProperty, "EmbedPreview.CanPlay");
    play.Clicked += OnEmbedPlayClicked;
    var open = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeSwiftPodcastPlaybackOpenSource);
    open.SetBinding(IsVisibleProperty, "EmbedPreview.HasSource");
    open.Clicked += OnEmbedOpenClicked;
    var embed = new VerticalStackLayout { Spacing = 3, Children = { image, provider, embedTitle, description, play, open } };
    embed.SetBinding(IsVisibleProperty, "EmbedPreview.HasPreview");
    return embed;
  }

  private async void OnEmbedPlayClicked(object? sender, EventArgs args)
  {
    if (sender is Button { BindingContext: CommunitySummaryRow { EmbedPreview.Playback: { } playback } item })
    {
      Action<Uri>? recordSource = section == CommunityDetailSurfaceSection.News
          ? url => (serviceProvider ?? Handler?.MauiContext?.Services).RecordReaderClick(ReaderClick.Article(item.Id), url)
          : null;
      await Navigation.PushAsync(new EmbedPlayerPage(playback, recordSource,
          observePlay: (serviceProvider ?? Handler?.MauiContext?.Services).ObservePlay("rss_feed_item", item.Id))).ConfigureAwait(true);
    }
  }

  private async void OnEmbedOpenClicked(object? sender, EventArgs args)
  {
    if (sender is Button { BindingContext: CommunitySummaryRow { EmbedPreview.SourceUrl: { } sourceUrl } item })
    {
      if (section == CommunityDetailSurfaceSection.News)
        (serviceProvider ?? Handler?.MauiContext?.Services).RecordReaderClick(ReaderClick.Article(item.Id), sourceUrl);
      await Launcher.Default.OpenAsync(sourceUrl).ConfigureAwait(true);
    }
  }

  private static Label LinkDestinationLabel()
  {
    var destination = new Label { AutomationId = "community-row-link-destination" };
    destination.SetBinding(Label.TextProperty, nameof(CommunitySummaryRow.LinkDestination));
    destination.SetBinding(IsVisibleProperty, nameof(CommunitySummaryRow.HasLinkDestination));
    return destination;
  }
}
