using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Communities;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private async void OnEmbedPlayClicked(object? sender, EventArgs args)
  {
    if (sender is Button { BindingContext: CommunitySummaryRow { EmbedPreview.Playback: { } playback } item })
    {
      Action<Uri>? recordSource = section == CommunityDetailSurfaceSection.News
          ? url => (serviceProvider ?? Handler?.MauiContext?.Services).RecordReaderClick(ReaderClick.Article(item.Id), url)
          : null;
      await Navigation.PushAsync(new EmbedPlayerPage(playback, recordSource)).ConfigureAwait(true);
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
