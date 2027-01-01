namespace Voucha.Client.App.Pages;

public sealed partial class NewsFeedsPageBinding
{
  public bool CanFilterUnread => viewModel.CanFilterUnread;

  public bool IsUnreadOnly => viewModel.IsUnreadOnly;

  public string UnreadOnlyLabel => viewModel.UnreadOnlyLabel;

  private void ForwardUnreadProperties(string? propertyName)
  {
    if (propertyName is nameof(CanFilterUnread) or nameof(IsUnreadOnly) or nameof(UnreadOnlyLabel) or nameof(CanReadInline) or nameof(InlineLabel))
      OnPropertyChanged(propertyName);
  }
}
