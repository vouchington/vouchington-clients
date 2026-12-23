using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  /// <summary>Sample size and flagged count, the rule's action, and the estimate when there is one.</summary>
  public IReadOnlyList<string> RuleSimulationSummary
  {
    get
    {
      if (RuleSimulation?.Simulation is not { } summary) return [];
      var lines = new List<UiText>
      {
        UiText.Localized(UiMessageKey.NativeCommunitiesAutomodSampleSummary,
            ("sampleCount", localization.FormatNumber(summary.SampleCount)),
            ("wouldFlagCount", localization.FormatNumber(summary.WouldFlagCount))),
        UiText.Joined(": ",
        [
          UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormAutomodAction83211784),
          CommunityRuleActions.Label(summary.AutomodAction) ?? UiText.ProtocolValue(summary.AutomodAction),
        ]),
      };
      if (summary.FalsePositiveEstimate is { } estimate)
      {
        lines.Add(UiText.Localized(UiMessageKey.NativeCommunitiesAutomodEstimateSample,
            ("sampledFlaggedCount", localization.FormatNumber(estimate.SampledFlaggedCount)),
            ("sampledApprovedCount", localization.FormatNumber(estimate.SampledApprovedCount))));
      }
      return lines.Select(localization.Resolve).ToArray();
    }
  }

  public IReadOnlyList<CommunityAutomodSimulationResult> RuleSimulationFlaggedPosts =>
      RuleSimulation?.Results.Where(post => post.Flagged).ToArray() ?? [];
}
