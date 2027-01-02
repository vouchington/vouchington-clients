using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public partial class PostDetailPage
{
  private void ShowAuthorProof()
  {
    if (!sessionChangedSubscription.IsAttached) return;
    var post = binding.ViewModel.IsRootReadOnly ? null : binding.RootRow?.Post;
    ShowStaffProof(post);
    if (AuthorProofHost.Content is AuthorProofPanel panel && panel.Matches(post))
    {
      panel.Render();
      return;
    }
    ClearAuthorProof();
    if (post is null) return;
    var model = AuthorProofViewModel.ForPost(post, sessionStore, serviceProvider.GetRequiredService<VouchaApiClient>());
    if (model is null) return;
    var view = new AuthorProofPanel(model, ConfirmRemovalAsync);
    AuthorProofHost.Content = view;
    _ = view.LoadAsync();
  }

  private Task<bool> ConfirmRemovalAsync() =>
      DisplayAlertAsync(UiCopy.Localize(UiMessageKey.SharedProofRemove), UiCopy.Localize(UiMessageKey.SharedProofPrivacy),
          UiCopy.Localize(UiMessageKey.SharedProofRemove), UiCopy.Localize(UiMessageKey.CommonCancel));

  private void ClearAuthorProof()
  {
    (AuthorProofHost.Content as AuthorProofPanel)?.Close();
    AuthorProofHost.Content = null;
  }
}
