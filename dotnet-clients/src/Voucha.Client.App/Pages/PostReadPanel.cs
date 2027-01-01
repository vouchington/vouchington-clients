using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

internal sealed class PostReadPanel(
    CommentThreadViewModel thread, ISessionStore session, VouchaApiClient client, Action focusPost) : VerticalStackLayout
{
  private PostReadBookmark? current;

  internal async Task OpenAsync(SessionSnapshot viewer)
  {
    // Keep an explicit unread decision across modal dismissals and detail reloads.
    if (current?.Active != true)
    {
      current = PostReadBookmark.ForDetail(thread, session, viewer, client);
      if (current is not null) await current.OpenAsync().ConfigureAwait(true);
    }
    Render();
  }

  internal void Render()
  {
    Children.Clear();
    if (current is not { Active: true } bookmark) return;
    if (bookmark.Read)
    {
      var button = UiCopy.Bind(new Button { IsEnabled = !bookmark.Pending },
          Button.TextProperty, UiMessageKey.SharedReadBookmarkMarkUnread);
      button.Clicked += async (_, _) =>
      {
        if (current != bookmark || !bookmark.Active || bookmark.Pending) return;
        var write = bookmark.MarkUnreadAsync();
        if (bookmark.Pending) Render();
        await write.ConfigureAwait(true);
        Render();
        if (current == bookmark && bookmark.Active && !bookmark.Read) focusPost();
      };
      Add(button);
    }
    if (bookmark.Failure is { } failure)
      Add(UiCopy.Bind(new Label(), Label.TextProperty, failure));
  }
}
