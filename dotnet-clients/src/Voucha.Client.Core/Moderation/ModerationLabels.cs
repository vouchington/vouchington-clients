using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Moderation;

public static class ModerationLabels
{
  public static IEnumerable<UiMessageKey> IndicatorKeys(ModerationReportIndicators indicators)
  {
    ArgumentNullException.ThrowIfNull(indicators);
    if (indicators.ContentHashDuplicate) yield return UiMessageKey.NativeDotnetModerationRebasedDuplicateContentSignal;
    if (indicators.EmbeddingsSimilarity) yield return UiMessageKey.NativeDotnetModerationRebasedSimilarContentSignal;
  }

  public static string Person(string? displayName, string? username, IUiLocalization localization, bool? isDeleted = null)
  {
    ArgumentNullException.ThrowIfNull(localization);
    if (isDeleted == true) return localization.Localize(UiMessageKey.SharedUserDeletedUser);
    return Available(displayName) ?? Available(username) ??
        (isDeleted == false ? localization.Localize(UiMessageKey.SharedUserUnnamedUser) : Unavailable(localization));
  }

  public static string Entity(string? label, IUiLocalization localization)
  {
    ArgumentNullException.ThrowIfNull(localization);
    return Available(label) ?? Unavailable(localization);
  }

  private static string? Available(string? value) =>
      string.IsNullOrWhiteSpace(value) ? null : value.Trim();

  private static string Unavailable(IUiLocalization localization) =>
      localization.Localize(UiMessageKey.NativeDotnetModerationRebasedTargetUnavailable);
}
