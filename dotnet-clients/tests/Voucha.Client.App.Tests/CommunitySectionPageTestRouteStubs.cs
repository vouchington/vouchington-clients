using Microsoft.Maui.Controls;

namespace Voucha.Client.App.Pages;

// App.Tests compiles selected production page sources; the full App build supplies these native destinations.
public partial class PostDetailPage
{
  public PostDetailPage(
      Voucha.Client.Core.Posts.ICommentThreadService threadService,
      Voucha.Client.Core.Posts.IPostsService postsService,
      Voucha.Client.Core.Auth.ISessionStore sessionStore,
      IServiceProvider serviceProvider,
      string postId) { }
}
