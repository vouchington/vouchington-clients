using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed record MembershipPlanCard(UiMessageKey Name, IReadOnlyList<MembershipBenefitBullet> Benefits);

public sealed class MembershipPlanComparison(IUiLocalization localization)
{
  public IReadOnlyList<MembershipPlanCard> Cards(MembershipBenefitCatalog catalog) =>
      MembershipPlanCatalog.Definitions.Select(plan =>
          new MembershipPlanCard(plan.NameKey, Benefits(plan.Slug, catalog))).ToArray();

  internal MembershipBenefitBullet[] Benefits(string plan, MembershipBenefitCatalog catalog)
  {
    return catalog.Groups
        .SelectMany(group => group.Benefits)
        .Where(benefit => benefit.Placements.Contains("card", StringComparer.Ordinal))
        .Select(benefit => PresentMembershipBenefit(benefit, plan))
        .OfType<MembershipBenefitBullet>()
        .ToArray();
  }

  private MembershipBenefitBullet? PresentMembershipBenefit(MembershipBenefit benefit, string plan)
  {
    var labels = new Dictionary<string, UiMessageKey>(StringComparer.Ordinal)
    {
      ["public_contribution_access"] = UiMessageKey.ExtractedMembershipsBenefitCatalogAccess0c11c1a5,
      ["contribution_capacity"] = UiMessageKey.ExtractedMembershipsBenefitCatalogContributionCapacity0c11c1a7,
      ["automatic_post_topics"] = UiMessageKey.ExtractedMembershipsBenefitCatalogAutomaticPostTopics0c11c1ab,
      ["ugc_downvote_counts"] = UiMessageKey.ExtractedMembershipsBenefitCatalogDownvoteCounts0c11c1b1,
      ["community_agent_rules"] = UiMessageKey.ExtractedMembershipsBenefitCatalogCommunityAgentRules0c11c1b5,
      ["support_service_level"] = UiMessageKey.ExtractedMembershipsBenefitCatalogSupportServiceLevel0c11c1c1,
    };
    if (!labels.TryGetValue(benefit.Id, out var labelKey)
        || !benefit.Values.TryGetValue(plan, out var value)
        || PresentMembershipBenefitValue(value) is not { } valueText)
    {
      return null;
    }
    return new MembershipBenefitBullet(UiText.Localized(labelKey), valueText, localization);
  }

  private static UiText? PresentMembershipBenefitValue(MembershipBenefitValue value)
  {
    return value.Kind switch
    {
      "availability" when value.Included is not null => UiText.Localized(value.Included == true
          ? UiMessageKey.ExtractedMembershipsPlanComparisonTableIncludedBa829a98
          : UiMessageKey.ExtractedMembershipsPlanComparisonTableNotIncludedB665bfc2),
      "quantity" when value.Quantity == 0 => UiText.Localized(UiMessageKey.ExtractedMembershipsBenefitCatalogNone0c11c1bb),
      "quantity" when value.Quantity > 0 => UiText.Verbatim(value.Quantity.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)),
      "access" when value.Access == "immediate" => UiText.Localized(UiMessageKey.ExtractedMembershipsBenefitCatalogImmediate0c11c1ba),
      "access" when value.Access == "after_wait" => UiText.Localized(UiMessageKey.ExtractedMembershipsBenefitCatalogAfterWait0c11c1b9),
      "level" => PresentMembershipBenefitLevel(value.Level),
      _ => null,
    };
  }

  private static UiText? PresentMembershipBenefitLevel(string? level)
  {
    var key = level switch
    {
      "none" => UiMessageKey.ExtractedMembershipsBenefitCatalogNone0c11c1bb,
      "standard" => UiMessageKey.ExtractedMembershipsBenefitCatalogStandard0c11c1bc,
      "more" => UiMessageKey.ExtractedMembershipsBenefitCatalogMore0c11c1bd,
      "most" => UiMessageKey.ExtractedMembershipsBenefitCatalogMost0c11c1be,
      "higher" => UiMessageKey.ExtractedMembershipsBenefitCatalogHigher0c11c1bf,
      "priority" => UiMessageKey.ExtractedMembershipsBenefitCatalogPriority0c11c1c3,
      "highest_priority" => UiMessageKey.ExtractedMembershipsBenefitCatalogHighestPriority0c11c1c4,
      _ => (UiMessageKey?)null,
    };
    return key is null ? null : UiText.Localized(key.Value);
  }
}
