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
    var view = new StaffProofPanel(model, SaveProofAsync, RefreshStaffProofAsync);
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

  private async Task<bool> SaveProofAsync(byte[] bytes, Func<bool> active)
  {
    var extension = bytes.AsSpan().StartsWith("%PDF-"u8) ? ".pdf"
        : bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xd8, 0xff }) ? ".jpg"
        : bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? ".png" : ".bin";
#if WINDOWS
    if (Window?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window window) return false;
    var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = "proof" };
    picker.FileTypeChoices.Add(extension, new List<string> { extension });
    WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
    var file = await picker.PickSaveFileAsync();
    if (file is null || !active()) return false;
    await Windows.Storage.FileIO.WriteBytesAsync(file, bytes);
    return true;
#elif MACCATALYST
    var controller = Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController();
    if (controller is null) return false;
    var selected = new TaskCompletionSource<Foundation.NSUrl?>(TaskCreationOptions.RunContinuationsAsynchronously);
    using var picker = new UIKit.UIDocumentPickerViewController([UniformTypeIdentifiers.UTTypes.Folder], false);
    picker.DidPickDocumentAtUrls += (_, args) => selected.TrySetResult(args.Urls.FirstOrDefault());
    picker.WasCancelled += (_, _) => selected.TrySetResult(null);
    await controller.PresentViewControllerAsync(picker, true).ConfigureAwait(true);
    using var directory = await selected.Task.ConfigureAwait(true);
    if (directory?.Path is not { } path || !active() || !directory.StartAccessingSecurityScopedResource()) return false;
    try
    {
      var name = Path.Combine(path, $"proof-{Guid.NewGuid():N}{extension}");
      await using var output = new FileStream(name, FileMode.CreateNew, FileAccess.Write, FileShare.None);
      await output.WriteAsync(bytes).ConfigureAwait(true);
      return true;
    }
    finally { directory.StopAccessingSecurityScopedResource(); }
#endif
  }
}
