using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Moderation;

public sealed record ModerationRow(
    string Id,
    UiText TitleText,
    UiText DetailText,
    IUiLocalization Localization,
    string Icon = "shield-alert",
    UiText? DetailLead = null)
{
  public string Title => Localization.Resolve(TitleText);

  // Each part is resolved on read, so both follow the current locale.
  public string Detail => DetailLead is { } lead
      ? $"{Localization.Resolve(lead)} · {Localization.Resolve(DetailText)}"
      : Localization.Resolve(DetailText);
}
