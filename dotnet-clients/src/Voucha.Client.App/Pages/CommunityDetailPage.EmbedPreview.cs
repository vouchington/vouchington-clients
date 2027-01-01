using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public sealed partial class CommunityDetailPage
{
  private void RenderPostRows(VerticalStackLayout layout, IEnumerable<CommunityPostRow> rows)
  {
    layout.Children.Clear();
    foreach (var row in rows)
    {
      var content = new VerticalStackLayout { Spacing = 4 };
      var title = new Label { Text = row.Title };
      if (row.TitleFlowDirection is { } direction)
        title.FlowDirection = direction == "RightToLeft" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
      content.Add(title);
      content.Add(new Label { Text = row.PostType, FontSize = 12 });
      if (row.ProofVerifiedLabel is { } proof) content.Add(new Label { Text = proof, FontSize = 12, FontAttributes = FontAttributes.Bold });
      var staffChannel = row.StaffChannelLabel(sessionStore.Current.Identity?.Roles?.Any(role =>
          role is "administrator" or "moderator") == true);
      if (staffChannel is not null) content.Add(new Label { Text = staffChannel, FontSize = 12 });
      if (row.EmbedPreview is { } preview)
      {
        if (preview.ThumbnailUrl is { } thumbnail) content.Add(new Image { HeightRequest = 160, Aspect = Aspect.AspectFit, Source = thumbnail });
        if (preview.Provider is { } provider) content.Add(new Label { Text = provider, FontSize = 12 });
        if (preview.Title is { } previewTitle) content.Add(new Label { Text = previewTitle, FontAttributes = FontAttributes.Bold });
        if (preview.Description is { } description) content.Add(new Label { Text = description, FontSize = 12 });
        if (preview.CanPlay)
        {
          var play = new Button { Text = UiCopy.Localize(UiMessageKey.NativeDotnetMediaPlaybackPlay) };
          play.SetBinding(IsVisibleProperty, new Binding(nameof(preview.CanPlay), source: preview));
          // Read at the tap: the media may have failed since this row was drawn.
          play.Clicked += async (_, _) =>
          {
            if (preview.Playback is { } playback)
              await Navigation.PushAsync(new EmbedPlayerPage(playback,
                  observePlay: Handler?.MauiContext?.Services.ObservePlay("post", row.Id))).ConfigureAwait(true);
          };
          content.Add(play);
        }
        if (preview.SourceUrl is { } sourceUrl)
        {
          var open = new Button { Text = UiCopy.Localize(UiMessageKey.NativeSwiftPodcastPlaybackOpenSource) };
          open.Clicked += async (_, _) =>
          {
            Handler?.MauiContext?.Services.RecordReaderClick(ReaderClick.PostSource(row.Id, preview.ArticleItemId), sourceUrl);
            await Launcher.Default.OpenAsync(sourceUrl).ConfigureAwait(true);
          };
          content.Add(open);
        }
      }
      layout.Add(content);
    }
  }
}
