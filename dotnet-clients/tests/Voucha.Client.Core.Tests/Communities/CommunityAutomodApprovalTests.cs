using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Tests.Api;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityAutomodApprovalTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task ApprovalSaysAutomodApprovedThePostAndNamesTheRule()
  {
    var (_, model) = await RecentActionsAsync(feedbackLabel: null, "Budget questions are welcome");
    using var owned = model;

    var row = Assert.Single(model.Moderation);
    Assert.Equal("Approve", row.RuleAction);
    Assert.Equal("Approved by automod", row.Subtitle);
    Assert.Equal("Rule: Budget questions are welcome", row.RecentActionRuleLabel);
    Assert.True(row.AwaitsApprovalLabel);
    Assert.False(row.AwaitsHoldLabel);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  public async Task AnActionWithoutRuleTextShowsNoRuleLine(string? ruleText)
  {
    var (_, model) = await RecentActionsAsync(feedbackLabel: null, ruleText);
    using var owned = model;

    var row = Assert.Single(model.Moderation);
    Assert.False(row.HasRecentActionRule);
    Assert.Null(row.RecentActionRuleLabel);
  }

  [Theory]
  [InlineData(true, "false_positive")]
  [InlineData(false, "true_positive")]
  public async Task ApprovalLabelSendsExactlyALabelOnlyBody(bool wrongApproval, string outcome)
  {
    var (service, model) = await RecentActionsAsync(feedbackLabel: null, "Rule");
    using var owned = model;
    var sourceKey = Assert.Single(model.Moderation).Id;

    Assert.True(await model.LabelApprovedAutomodActionAsync(sourceKey, wrongApproval, Token));

    var sent = Assert.Single(service.AutomodFeedbackRequests);
    Assert.Equal(sourceKey, sent.SourceKey);
    Assert.Equal($"{{\"outcome\":\"{outcome}\",\"action\":\"label_only\"}}",
        JsonSerializer.Serialize(sent.Request, VouchaApiJson.Options));
  }

  [Fact]
  public async Task AnAlreadyLabelledApprovalTakesNoLabel()
  {
    var (service, model) = await RecentActionsAsync(feedbackLabel: "true_positive", "Rule");
    using var owned = model;

    var row = Assert.Single(model.Moderation);
    Assert.False(row.AwaitsApprovalLabel);
    Assert.False(await model.LabelApprovedAutomodActionAsync(row.Id, wrongApproval: true, Token));
    Assert.False(await model.LabelHeldAutomodActionAsync(row.Id, wrongHold: true, Token));
    Assert.Empty(service.AutomodFeedbackRequests);
  }

  private static async Task<(ScriptedCommunitiesService, CommunityDetailViewModel)> RecentActionsAsync(
      string? feedbackLabel, string? ruleText)
  {
    var body = JsonNode.Parse(ApiFixtureLoader.LoadResponse("web.communities.automod-recent-actions.default"))!;
    var action = body["automod_actions"]![0]!;
    action["current_state"] = "approved";
    action["automod_action"] = "approve";
    action["rule_text"] = ruleText;
    action["feedback_label"] = feedbackLabel;
    var actions = body.Deserialize<CommunityAutomodActionsResponse>(VouchaApiJson.Options)!;
    var service = new ScriptedCommunitiesService();
    SeedLoadResponseSet(service, CreateDetailResponse(true, false, membershipRole: "moderator"));
    service.AutomodRecentActionsResponses.Enqueue(actions);
    service.AutomodRecentActionsResponses.Enqueue(actions);
    var model = new CommunityDetailViewModel(service);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Posts, Token);
    await model.LoadAutomodRecentActionsAsync(cancellationToken: Token);
    return (service, model);
  }
}
