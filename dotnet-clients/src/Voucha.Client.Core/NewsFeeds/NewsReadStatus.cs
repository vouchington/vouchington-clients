using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.NewsFeeds;

// The collection stays in place when an automatic mark arrives. Its action and failure indicator update in place.
public sealed class NewsReadStatus(bool read, IUiLocalization? localization) : ObservableObject
{
  public bool IsRead { get; private set; } = read;

  public bool SaveFailed { get; private set; }

  internal void SetSaveFailed(bool value)
  {
    if (SaveFailed == value) return;
    SaveFailed = value;
    OnPropertyChanged(nameof(SaveFailed));
  }

  public string Label => (localization ?? UiLocalization.English).Localize(
      IsRead ? UiMessageKey.SharedReadBookmarkMarkUnread : UiMessageKey.NativeDotnetDynamicMarkRead);

  internal void Confirm(bool value)
  {
    if (value == IsRead) return;
    IsRead = value;
    OnPropertyChanged(nameof(Label));
    OnPropertyChanged(nameof(IsRead));
  }

  public override bool Equals(object? obj) => obj is NewsReadStatus other && IsRead == other.IsRead;
  public override int GetHashCode() => IsRead.GetHashCode();
}
