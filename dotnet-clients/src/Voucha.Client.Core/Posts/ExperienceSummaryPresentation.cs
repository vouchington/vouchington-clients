using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

/// <summary>
/// The one-line summary of an experience report, with the parts and order of the web's report. A value this build
/// does not know is left out. Callers still apply the body's visibility rules.
/// </summary>
public static class ExperienceSummaryPresentation
{
  /// <summary>As on the web, a card summarizes only a report that names a template.</summary>
  public static UiText? Card(Post post)
  {
    ArgumentNullException.ThrowIfNull(post);
    return post.ExperienceTemplateKey is null ? null : Detail(post);
  }

  public static UiText? Detail(Post post)
  {
    ArgumentNullException.ThrowIfNull(post);
    if (post.PostType != "experience" || post.DeletedAt is not null || CommentPlaceholder.IsPlaceholder(post) ||
        post.StructuredData is not { } details)
      return null;

    var template = ExperienceTemplateTexts.Templates.GetValueOrDefault(post.ExperienceTemplateKey ?? string.Empty);
    var results = template?.Attempts.GetValueOrDefault(details.Attempt ?? string.Empty);
    var date = LocalizedCalendarDate.Parse(details.ApplicationDate, details.OccurredPrecision == "month");
    UiText?[] parts =
    [
      template is null ? null : UiText.Localized(template.Title),
      results is null ? null : ExperienceTemplateTexts.Name(details.Attempt),
      details.Result is { } result && results?.Contains(result) == true
          ? ExperienceTemplateTexts.Name(result)
          : string.IsNullOrEmpty(details.OutcomeText) ? null : UiText.UserContent(details.OutcomeText),
      date is { } value ? UiText.CalendarDate(value) : null,
      template?.HasCreditScoreRange == true && !string.IsNullOrEmpty(details.CreditScoreRange)
          ? UiText.ProtocolValue(details.CreditScoreRange)
          : null,
    ];
    var shown = parts.OfType<UiText>().ToList();
    return shown.Count == 0 ? null : UiText.Joined(" · ", shown);
  }
}
