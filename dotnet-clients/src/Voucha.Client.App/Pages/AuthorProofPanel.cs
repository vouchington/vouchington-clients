using Microsoft.Maui.Devices;
using Microsoft.Maui.Storage;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

internal sealed class AuthorProofPanel(
    AuthorProofViewModel model,
    Func<Task<bool>> confirmRemoval,
    Func<Task<Stream?>>? pick = null) : VerticalStackLayout
{
  internal bool Matches(Post? post) => model.Matches(post);

  internal void Close()
  {
    model.Close();
    Children.Clear();
  }

  internal Task LoadAsync() => RunAsync(model.LoadAsync);

  [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "Never send platform file paths or picker exceptions to diagnostics.")]
  private async Task RunAsync(Func<Task> action)
  {
    if (model.Busy || !model.Active) return;
    IsEnabled = false;
    try { await action().ConfigureAwait(true); }
    catch (Exception)
    {
      if (model.Active)
      {
        Render();
        Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedProofUpdateFailed));
      }
      return;
    }
    finally { IsEnabled = true; }
    if (BindingContext is PostDetailPageBinding binding && binding.ViewModel.ApplyProofVerification(model))
      binding.RefreshRows();
    Render();
  }

  internal void Render()
  {
    Children.Clear();
    if (!model.Active) return;
    Add(UiCopy.Bind(new Label { FontAttributes = FontAttributes.Bold }, Label.TextProperty, UiMessageKey.SharedProofHeading));
    Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedProofPrivacy));
    if (model.Message is { } result)
      Add(result.Key is { } key ? UiCopy.Bind(new Label(), Label.TextProperty, key) : new Label { Text = UiCopy.Resolve(result) });
    if (model.Status is not { } status)
    {
      if (model.Busy) return;
      Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedProofLoadFailed));
      AddAction(UiMessageKey.SharedProofRetryLoad, model.LoadAsync);
      return;
    }
    if (status.ProofRequestedUntil is { } deadline)
      Add(new Label { Text = UiCopy.Format(UiMessageKey.SharedProofRequestedUntil, ("deadline", UiCopy.FormatDateTime(deadline))) });
    Add(UiCopy.Bind(new Label(), Label.TextProperty, status.HasProof ? UiMessageKey.SharedProofAttached : UiMessageKey.SharedProofNone));
    if (status.LegalHold) Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedProofHoldBlocks));
    if (model.CanUpload)
    {
      Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedProofFileLabel));
      AddAction(UiMessageKey.SharedProofUpload, () => model.UploadAsync(pick ?? PickAsync));
    }
    if (model.CanRemove) AddAction(UiMessageKey.SharedProofRemove, () => model.RemoveAsync(confirmRemoval));
  }

  private void AddAction(UiMessageKey key, Func<Task> action)
  {
    var button = UiCopy.Bind(new Button { AutomationId = key.Value }, Button.TextProperty, key);
    button.Clicked += (_, _) => _ = RunAsync(action);
    Add(button);
  }

  private static async Task<Stream?> PickAsync()
  {
    var file = await FilePicker.Default.PickAsync(new PickOptions
    {
      PickerTitle = UiCopy.Localize(UiMessageKey.SharedProofFileLabel),
      FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
      {
        [DevicePlatform.WinUI] = [".png", ".jpeg", ".jpg", ".pdf"],
        [DevicePlatform.MacCatalyst] = ["public.png", "public.jpeg", "com.adobe.pdf"],
      }),
    }).ConfigureAwait(true);
    return file is null ? null : await file.OpenReadAsync().ConfigureAwait(true);
  }
}
