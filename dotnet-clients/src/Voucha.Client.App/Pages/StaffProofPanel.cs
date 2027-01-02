using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

internal sealed class StaffProofPanel(
    StaffProofViewModel model,
    Func<byte[], Func<bool>, Task<bool>>? save,
    Func<Task> refresh,
    Func<byte[], Action, View>? previewFactory = null) : VerticalStackLayout
{
  private View? preview;
  private string? previewToken;

  internal bool Matches(Post? post) => model.Matches(post);
  internal Task LoadAsync() => RunAsync(model.LoadAsync);

  internal void Close()
  {
    preview = null;
    model.Close();
    Children.Clear();
  }

  private async Task RunAsync(Func<Task> action)
  {
    if (!IsEnabled || !model.Active) return;
    IsEnabled = false;
    try { await action().ConfigureAwait(true); }
    finally
    {
      IsEnabled = true;
      Render();
    }
  }

  private Task<bool> PreviewAsync(byte[] bytes, Func<bool> active)
  {
    if (!active() || previewFactory is null) return Task.FromResult(false);
    previewToken = model.Status?.ProofId;
    preview = previewFactory(bytes, () =>
    {
      preview = null;
      model.RejectPreview();
      Render();
    });
    return Task.FromResult(true);
  }

  internal void Render()
  {
    if (model.Active && model.Busy) return;
    Children.Clear();
    if (!model.Active || !model.CanDownload) preview = null;
    if (!model.Active) return;
    if (model.Message is { } message)
    {
      Add(UiCopy.Bind(new Label(), Label.TextProperty, message));
      Action(UiMessageKey.SharedProofRetryLoad, model.LoadAsync);
    }
    if (!model.CanDownload) return;
    Add(UiCopy.Bind(new Label { FontAttributes = FontAttributes.Bold }, Label.TextProperty, UiMessageKey.SharedProofHeading));
    Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedProofPrivacy));
    foreach (var row in model.Experience) Add(new Label { Text = UiCopy.Resolve(row) });
    foreach (var rating in model.Ratings)
    {
      var text = UiText.Joined(" · ", [
          UiText.UserContent(rating.Topic.Name),
          UiText.Localized(UiMessageKey.NativeSwiftReviewDisputesRating, ("rating", rating.Rating)),
      ]);
      Add(new Label { Text = UiCopy.Resolve(text) });
    }
    if (previewToken != model.Status?.ProofId) preview = null;
    if (preview is not null) Add(preview);
    Action(previewFactory is null ? UiMessageKey.SharedProofDownload : UiMessageKey.NativeDotnetCsharpEditorPreview,
        () => model.DownloadAsync(save ?? PreviewAsync));
    if (model.MayVerify) Action(UiMessageKey.SharedProofVerify, () => model.VerifyAsync(refresh), model.CanVerify);
    if (model.NeedsRefresh) Action(UiMessageKey.SharedProofRefreshPostDetails, refresh);
  }

  private void Action(UiMessageKey key, Func<Task> action, bool enabled = true)
  {
    var button = UiCopy.Bind(new Button { AutomationId = key.Value, IsEnabled = enabled }, Button.TextProperty, key);
    button.Clicked += (_, _) => _ = RunAsync(action);
    Add(button);
  }
}
