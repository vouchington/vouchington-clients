using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;

namespace Voucha.Client.App.Pages;

public sealed partial class ModerationReportsPage
{
  private static VerticalStackLayout CardStack(params UiText?[] lines)
  {
    var stack = new VerticalStackLayout { Spacing = 5 };
    foreach (var line in lines)
      if (line is { } value) AddLine(stack, value);
    if (stack.Children.FirstOrDefault() is Label title) title.FontAttributes = FontAttributes.Bold;
    return stack;
  }

  private static Border CardBorder(View content) => new()
  {
    Content = content,
    Padding = 12,
    Stroke = Colors.LightGray,
  };

  private static UiText Reasons(IReadOnlyList<ModerationReportReasonBreakdown> reasons) =>
      UiText.Verbatim(string.Join(" · ", reasons.Select(reason => UiCopy.Format(
          UiMessageKey.NativeSwiftModerationReportsReasonCount,
          ("reason", reason.Reason),
          ("count", reason.Count)))));

  private static UiText Indicators(ModerationReportIndicators indicators) =>
      UiText.Localized(
          UiMessageKey.NativeDotnetModerationRebasedSignals,
          ("signals", string.Join(", ", ModerationLabels.IndicatorKeys(indicators).Select(UiCopy.Localize))));

  private static void AddJudgement(VerticalStackLayout content, ModerationReportJudgement? judgement, ModerationReportDetailJudgement? saved)
  {
    var action = saved?.RecommendedAction ?? judgement?.RecommendedAction;
    var publicResponse = saved?.PublicResponse ?? judgement?.PublicResponse;
    var internalResponse = saved?.InternalResponse ?? judgement?.InternalResponse;
    if (action is null || publicResponse is null || internalResponse is null) return;
    AddLine(content, UiText.Localized(
        UiMessageKey.NativeSwiftModerationReportsAiJudgement,
        ("action", action)));
    AddLine(content, UiText.Localized(
        UiMessageKey.NativeDotnetModerationRebasedJudgementPublicResponse,
        ("response", publicResponse)));
    AddLine(content, UiText.Localized(
        UiMessageKey.NativeDotnetModerationRebasedJudgementStaffNote,
        ("note", internalResponse)));
    if (judgement is { IsStale: true } && (saved is null || saved.Id == judgement.Id))
      AddLine(content, UiText.Localized(UiMessageKey.NativeDotnetModerationRebasedJudgementStale));
  }

  private static void AddBanEvasion(VerticalStackLayout content, CommunityBanEvasionContext? context)
  {
    if (context is null) return;
    AddLine(content, UiText.Localized(
        UiMessageKey.NativeDotnetModerationRebasedBanEvasionDetail,
        ("community", context.CommunitySlug),
        ("score", UiCopy.CurrentLocalization.FormatPercent((decimal)context.Score)),
        ("source", ModerationLabels.Person(context.SourceDisplayName, context.SourceUsername, UiCopy.CurrentLocalization, context.SourceIsDeleted))));
  }

  private static UiText Target(string? label, string entityType, string entityId) =>
      UiText.Localized(UiMessageKey.NativeDotnetModerationRebasedTargetLabel,
          ("type", entityType), ("id", ModerationLabels.Entity(label, UiCopy.CurrentLocalization)));

  private static UiText ReportSummary(
      ModerationReportStatus status,
      int reportCount,
      DateTimeOffset createdAt) =>
      UiText.Localized(
          UiMessageKey.NativeDotnetModerationRebasedReportCardSummary,
          ("status", StatusLabel(status)),
          ("reports", UiCopy.Format(
              UiMessageKey.NativeSwiftModerationReportsReportCount,
              ("count", reportCount))),
          ("date", UiCopy.FormatDateTime(createdAt)));

  private static UiText FirstLatest(DateTimeOffset first, DateTimeOffset latest) =>
      UiText.Localized(
          UiMessageKey.NativeDotnetModerationRebasedFirstLatest,
          ("first", UiCopy.FormatDateTime(first)),
          ("latest", UiCopy.FormatDateTime(latest)));

  private static void AddLine(VerticalStackLayout content, UiText text) =>
      content.Children.Add(new Label { Text = UiCopy.Resolve(text) });

  private static void AddAuthoredContent(VerticalStackLayout content, AuthoredContentText? source)
  {
    if (source is null) return;
    AddAuthoredLine(content, source.Text, source.DeclaredLanguage, source.LinguaRsDetectedLanguage);
    if (source.Preview is { } preview)
      AddAuthoredLine(content, preview.Text, preview.DeclaredLanguage, preview.LinguaRsDetectedLanguage);
  }

  private static void AddAuthoredLine(VerticalStackLayout content, string text, string? declared, string? detected)
  {
    if (string.IsNullOrWhiteSpace(text)) return;
    var language = AuthoredContentLanguage.Resolve(declared, detected);
    var label = new Label { Text = text };
    if (language.Direction is { } direction)
      label.FlowDirection = direction == AuthoredTextDirection.RightToLeft
          ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    content.Children.Add(label);
  }
}
