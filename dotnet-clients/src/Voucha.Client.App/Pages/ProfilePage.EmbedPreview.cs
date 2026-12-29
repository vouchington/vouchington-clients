using Voucha.Client.Core.Analytics;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public partial class ProfilePage
{
  private async void OnHistoryAppealsClicked(object? sender, EventArgs e) =>
      await Navigation.PushAsync(serviceProvider.GetRequiredService<MemberAppealsPageFactory>()
          .Create(MemberAppealsRoute.Tracking));

  private async void OnHistoryEmbedPlayClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: PostRow { VisibleEmbedPreview.Playback: { } playback } item })
      await Navigation.PushAsync(new EmbedPlayerPage(playback, observePlay: serviceProvider.ObservePlay("post", item.Id))).ConfigureAwait(true);
  }

  private async void OnHistoryEmbedOpenClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: PostRow { VisibleEmbedPreview.SourceUrl: { } sourceUrl } item })
    {
      serviceProvider.RecordReaderClick(ReaderClick.PostSource(item.Id, item.VisibleEmbedPreview?.ArticleItemId), sourceUrl);
      await Launcher.Default.OpenAsync(sourceUrl).ConfigureAwait(true);
    }
  }
}
