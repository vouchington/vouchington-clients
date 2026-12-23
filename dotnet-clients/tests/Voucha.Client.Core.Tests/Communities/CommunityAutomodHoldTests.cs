using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityAutomodHoldTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task HeldQueueEntryShowsTheHoldAndItsRuleVerbatim()
  {
    var row = await QueueRowAsync(_ => { });

    Assert.Equal("Held by automod", row.HeldByAutomodLabel);
    Assert.Equal("Rule: No referral links", row.AutomodRuleLabel);
  }

  [Fact]
  public async Task HoldWithoutRuleTextShowsOnlyTheHold()
  {
    var row = await QueueRowAsync(entry =>
        entry["automod_hold"] = new JsonObject { ["rule_id"] = null, ["rule_text"] = null });

    Assert.Equal("Held by automod", row.HeldByAutomodLabel);
    Assert.False(row.HasAutomodRule);
  }

  [Fact]
  public async Task OrdinaryWaitingPostShowsNoHold()
  {
    var row = await QueueRowAsync(entry => entry["automod_hold"] = null);

    Assert.False(row.HasAutomodHold);
    Assert.Null(row.HeldByAutomodLabel);
    Assert.Null(row.AutomodRuleLabel);
  }

  [Theory]
  [InlineData("automod_hold")]
  [InlineData("rule_id")]
  [InlineData("rule_text")]
  public void MissingHoldKeyIsADecodingError(string key)
  {
    var page = HeldPage(entry =>
    {
      if (!entry.Remove(key)) Assert.True(entry["automod_hold"]!.AsObject().Remove(key));
    });

    Assert.Throws<JsonException>(() => page.Deserialize<CommunityModerationQueueResponse>(VouchaApiJson.Options));
  }

  [Fact]
  public async Task HeldRecentActionWaitsForApprovalAndTakesALabel()
  {
    var (_, model) = await RecentActionsAsync("held", feedbackLabel: null);
    using var owned = model;

    var row = Assert.Single(model.Moderation);
    Assert.Equal("Waiting for approval", row.Subtitle);
    Assert.True(row.AwaitsHoldLabel);
  }

  [Theory]
  [InlineData("held", "true_positive")]
  [InlineData("rejected", null)]
  [InlineData("quarantined", null)]
  public async Task OtherAndAlreadyLabelledActionsTakeNoHoldLabel(string state, string? feedbackLabel)
  {
    var (service, model) = await RecentActionsAsync(state, feedbackLabel);
    using var owned = model;

    var row = Assert.Single(model.Moderation);
    Assert.False(row.AwaitsHoldLabel);
    if (state != "held") Assert.Equal(state, row.Subtitle);
    Assert.False(await model.LabelHeldAutomodActionAsync(row.Id, wrongHold: true, Token));
    Assert.Empty(service.AutomodFeedbackRequests);
  }

  [Theory]
  [InlineData(true, "false_positive")]
  [InlineData(false, "true_positive")]
  public async Task HoldLabelSendsLabelOnly(bool wrongHold, string outcome)
  {
    var (service, model) = await RecentActionsAsync("held", feedbackLabel: null);
    using var owned = model;
    var sourceKey = Assert.Single(model.Moderation).Id;

    Assert.True(await model.LabelHeldAutomodActionAsync(sourceKey, wrongHold, Token));

    var sent = Assert.Single(service.AutomodFeedbackRequests);
    Assert.Equal((sourceKey, outcome, "label_only"), (sent.SourceKey, sent.Request.Outcome, sent.Request.Action));
  }

  private static JsonNode HeldPage(Action<JsonObject> change)
  {
    var page = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.communities.moderation-queue.held.default"))!;
    change(page["entries"]![0]!.AsObject());
    return page;
  }

  private static async Task<CommunitySummaryRow> QueueRowAsync(Action<JsonObject> change)
  {
    var response = HeldPage(change).Deserialize<CommunityModerationQueueResponse>(VouchaApiJson.Options)!;
    var service = new ScriptedCommunitiesService();
    SeedLoadResponseSet(service, CreateDetailResponse(true, false, membershipRole: "moderator"));
    service.ModerationQueueResponses.Enqueue(response);
    using var model = new CommunityDetailViewModel(service, new TestSessionStore(SessionSnapshotForTests.Authenticated));
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Moderation, Token);
    return Assert.Single(model.Moderation, row => row.Id == response.Entries[0].Id);
  }

  private static async Task<(ScriptedCommunitiesService, CommunityDetailViewModel)> RecentActionsAsync(
      string state, string? feedbackLabel)
  {
    var body = JsonNode.Parse(ApiFixtureLoader.LoadResponse("web.communities.automod-recent-actions.default"))!;
    body["automod_actions"]![0]!["current_state"] = state;
    body["automod_actions"]![0]!["feedback_label"] = feedbackLabel;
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
