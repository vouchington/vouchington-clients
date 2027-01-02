using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public partial class PostDetailPage
{
  private void ShowStaffProof(Post? post)
  {
    if (StaffProofHost.Content is StaffProofPanel panel && panel.Matches(post))
    {
      panel.Render();
      return;
    }
    ClearStaffProof();
    if (post is null) return;
    var model = StaffProofViewModel.ForPost(post, sessionStore, serviceProvider.GetRequiredService<VouchaApiClient>());
    if (model is null) return;
#if MACCATALYST
    var view = new StaffProofPanel(model, null, RefreshStaffProofAsync, StaffProofPreview.Create);
#else
    var view = new StaffProofPanel(model, SaveProofAsync, RefreshStaffProofAsync);
#endif
    StaffProofHost.Content = view;
    _ = view.LoadAsync();
  }

  private void ClearStaffProof()
  {
    (StaffProofHost.Content as StaffProofPanel)?.Close();
    StaffProofHost.Content = null;
  }

  private async Task RefreshStaffProofAsync()
  {
    ClearStaffProof();
    await binding.LoadAsync(focusedCommentId).ConfigureAwait(true);
    ShowAuthorProof();
  }

#if WINDOWS
  private async Task<bool> SaveProofAsync(byte[] bytes, Func<bool> active)
  {
    var extension = bytes.AsSpan().StartsWith("%PDF-"u8) ? ".pdf"
        : bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xd8, 0xff }) ? ".jpg"
        : bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? ".png" : ".bin";
    if (Window?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window window) return false;
    var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = "proof" };
    picker.FileTypeChoices.Add(extension, new List<string> { extension });
    WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
    var file = await picker.PickSaveFileAsync();
    if (file is null || !active()) return false;
    await Windows.Storage.FileIO.WriteBytesAsync(file, bytes);
    return true;
  }
#endif
}
