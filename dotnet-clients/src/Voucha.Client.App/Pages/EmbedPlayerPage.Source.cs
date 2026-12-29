using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public sealed partial class EmbedPlayerPage
{
  internal static Button SourceButton(Uri source, Action<Uri>? recordSource, Func<Uri, Task<bool>> launch)
  {
    var button = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeSwiftPodcastPlaybackOpenSource);
    button.Clicked += async (_, _) =>
    {
      recordSource?.Invoke(source);
      await launch(source).ConfigureAwait(true);
    };
    return button;
  }
}
