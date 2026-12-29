using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityActionViewModelTests
{
  private const string CreatedInviteResponse = """
      {"community_invite":{"id":"invite-1","community_id":"community-1","code":"fresh-code","invited_user_id":null,"invited_email":"person@example.com","invited_by_id":"moderator-1","accepted_at":null,"accepted_by_id":null,"declined_at":null,"revoked_at":null,"created_at":"2026-07-01T00:00:00Z"}}
      """;

  private const string InvitationId = "6728c18b-74cf-4c2a-80bb-e7c7168c905d";

  [Theory]
  [InlineData(true, "accept")]
  [InlineData(false, "decline")]
  public async Task InvitationRequiresRecipientPreviewAndPostsExactlyOneDecision(bool accept, string decision)
  {
    var (model, handler) = CreateViewModel(CommunityActionKind.RedeemInvite,
        new RecordedResponse("""{"name":"Makers"}"""),
        new RecordedResponse(accept ? """{"community_id":"community-1"}""" : """{"community_id":null}"""));
    var token = TestContext.Current.CancellationToken;
    model.Code = $"id-{InvitationId}";
    Assert.False(await model.SubmitAsync(token));
    await model.PreviewInvitationAsync(token);
    Assert.NotNull(model.InvitationMessage);
    Assert.True(model.CanDecideInvitation);
    Assert.True(await model.DecideInvitationAsync(accept, token));
    Assert.False(await model.DecideInvitationAsync(!accept, token));
    Assert.Equal(2, handler.Requests.Count);
    var preview = handler.Requests[0];
    Assert.Equal(HttpMethod.Post, preview.Method);
    Assert.Equal("/api/v1/communities/invite-previews", preview.PathAndQuery);
    Assert.Equal(model.Code, JsonSerializer.Deserialize<PreviewCommunityInviteRequest>(preview.Body!, VouchaApiJson.Options)!.Token);
    var request = handler.Requests[1];
    Assert.Equal(HttpMethod.Post, request.Method);
    Assert.Equal("/api/v1/communities/invite-decisions", request.PathAndQuery);
    using var json = JsonDocument.Parse(request.Body!);
    Assert.Equal(InvitationId, json.RootElement.GetProperty("invitation_id").GetString());
    Assert.Equal(decision, json.RootElement.GetProperty("decision").GetString());
    model.ResetInvitation();
    Assert.Null(model.InvitationMessage);
    Assert.False(await model.SubmitAsync(token));
  }

  [Fact]
  public async Task NamedInvitationOffersTheConfiguredWebLinkOnlyUntilDismissal()
  {
    var config = new AppConfig(new Uri("https://api.test"), WebBaseUrl: new Uri("https://web.test"));
    var (model, _) = CreateViewModel(CommunityActionKind.Invite, config, new RecordedResponse(CreatedInviteResponse));
    model.CommunitySlug = "makers";
    model.Username = "ada";
    Assert.True(await model.SubmitAsync(TestContext.Current.CancellationToken));
    Assert.Equal("https://web.test/communities/invite/fresh-code", model.CreatedInviteLink?.AbsoluteUri);
    model.DismissInviteCode();
    Assert.Null(model.CreatedInviteLink);
    Assert.Null(model.CreatedInviteCode);
  }

  [Fact]
  public async Task FailedPreviewCanRetryButUnavailableAndMalformedInvitationsCannotBeRedeemed()
  {
    var (model, handler) = CreateViewModel(CommunityActionKind.RedeemInvite,
        new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
        new RecordedResponse("""{"name":null}"""));
    var token = TestContext.Current.CancellationToken;
    model.Code = "id-bad";
    await model.PreviewInvitationAsync(token);
    Assert.False(model.CanReloadInvitation);
    Assert.Empty(handler.Requests);
    model.Code = $"id-{InvitationId}";
    await model.PreviewInvitationAsync(token);
    Assert.True(model.CanReloadInvitation);
    Assert.False(await model.SubmitAsync(token));
    await model.PreviewInvitationAsync(token);
    Assert.False(model.CanReloadInvitation);
    Assert.False(await model.SubmitAsync(token));
    Assert.True(model.HasError);
    Assert.Equal(2, handler.Requests.Count);
  }

  [Fact]
  public async Task ExpirationDuringDecisionClearsPrivateNameAndStopsDecisions()
  {
    var (model, handler) = CreateViewModel(CommunityActionKind.RedeemInvite,
        new RecordedResponse("""{"name":"Makers"}"""), new RecordedResponse("{}", HttpStatusCode.NotFound));
    var token = TestContext.Current.CancellationToken;
    model.Code = $"id-{InvitationId}";
    await model.PreviewInvitationAsync(token);
    Assert.False(await model.DecideInvitationAsync(false, token));
    Assert.False(model.CanDecideInvitation);
    Assert.Null(model.InvitationMessage);
    Assert.True(model.HasError);
    Assert.Equal(2, handler.Requests.Count);
  }

  [Fact]
  public async Task SubmitAsyncCreatesCommunityWithBlankSlugWhenUnset()
  {
    var (viewModel, handler) = CreateViewModel(
        CommunityActionKind.Create,
        new RecordedResponse(ApiFixtureLoader.LoadResponse("web.communities.archive.default")));

    viewModel.Name = "Test Community Name";
    viewModel.Slug = "";
    viewModel.Markdown = "About";
    viewModel.TurnstileToken = "turnstile-token";

    Assert.True(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));

    Assert.Equal(LoadState.Loaded, viewModel.State);
    Assert.False(viewModel.HasError);
    Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
    Assert.Equal("/api/v1/communities", handler.Requests[0].PathAndQuery);
    Assert.Contains("\"name\":\"Test Community Name\"", handler.Requests[0].Body!, StringComparison.Ordinal);
    Assert.Contains("\"markdown\":\"About\"", handler.Requests[0].Body!, StringComparison.Ordinal);
    Assert.Contains("\"cf_turnstile_response\":\"turnstile-token\"", handler.Requests[0].Body!, StringComparison.Ordinal);
    Assert.DoesNotContain("\"slug\"", handler.Requests[0].Body!, StringComparison.Ordinal);
  }

  [Fact]
  public async Task SubmitAsyncBlocksCreateWithoutCaptchaUnlessBypassed()
  {
    var (viewModel, handler) = CreateViewModel(CommunityActionKind.Create, new RecordedResponse("{}"));
    viewModel.Name = "Test Community Name";

    Assert.False(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));

    Assert.Equal("Captcha token is required.", viewModel.ErrorMessage);
    Assert.Empty(handler.Requests);

    var (bypassViewModel, bypassHandler) = CreateViewModel(
        CommunityActionKind.Create,
        new AppConfig(new Uri("https://api.test"), "site-key", AllowCommunityCreateCaptchaBypass: true),
        new RecordedResponse("{}"));
    bypassViewModel.Name = "Test Community Name";

    Assert.True(await bypassViewModel.SubmitAsync(TestContext.Current.CancellationToken));
    Assert.DoesNotContain("cf_turnstile_response", bypassHandler.Requests[0].Body!, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("Two Words", "", "Community name must have at least 3 words.")]
  [InlineData("Test Community Name", "Bad_Slug", "Slug must use lowercase letters, numbers, and hyphens.")]
  public async Task SubmitAsyncValidatesCreateInputs(string name, string slug, string expectedError)
  {
    var (viewModel, handler) = CreateViewModel(CommunityActionKind.Create, new RecordedResponse("{}"));
    viewModel.Name = name;
    viewModel.Slug = slug;
    viewModel.TurnstileToken = "token";

    Assert.False(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));

    Assert.Equal(expectedError, viewModel.ErrorMessage);
    Assert.Empty(handler.Requests);
  }

  [Fact]
  public async Task SubmitAsyncAppliesCommunityApplicationMessage()
  {
    var (viewModel, handler) = CreateViewModel(
        CommunityActionKind.Apply,
        new RecordedResponse("""{"application":{"id":"community-1","name":"Builders"}}"""),
        new RecordedResponse("""
            {
              "questions": [
                {
                  "id": "question-1",
                  "community_id": "community-1",
                  "question": "Why do you want to join?",
                  "field_type": "text",
                  "options": null,
                  "order_index": 0,
                  "required": true,
                  "created_at": "2026-07-01T00:00:00Z"
                }
              ]
            }
            """),
        new RecordedResponse("{}"));

    viewModel.CommunitySlug = "test-community";
    viewModel.Message = "Join me";
    await viewModel.LoadApplicationQuestionsAsync(TestContext.Current.CancellationToken);
    viewModel.SetApplicationAnswer("question-1", "I can help");

    Assert.True(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));

    Assert.Equal(LoadState.Loaded, viewModel.State);
    Assert.Single(viewModel.ApplicationQuestions);
    Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
    Assert.Equal("Builders", viewModel.ApplicationTitle.VerbatimValue);
    Assert.Equal("/api/v1/communities/test-community", handler.Requests[0].PathAndQuery);
    Assert.Equal("/api/v1/communities/community-1/application-questions", handler.Requests[1].PathAndQuery);
    Assert.Contains("\"community_id\":\"community-1\"", handler.Requests[2].Body!, StringComparison.Ordinal);
    Assert.Equal(HttpMethod.Post, handler.Requests[2].Method);
    Assert.Equal("/api/v1/communities/test-community/applications", handler.Requests[2].PathAndQuery);
    Assert.Contains("\"answers\":{\"question-1\":\"I can help\"}", handler.Requests[2].Body!, StringComparison.Ordinal);
    Assert.Contains("\"message\":\"Join me\"", handler.Requests[2].Body!, StringComparison.Ordinal);
  }

  [Fact]
  public async Task ReloadMatchesQuestionOptionsByValueAndDropsAnswersForChangedOptionsOrFieldType()
  {
    var preview = new RecordedResponse("""{"application":{"id":"original","name":"Builders"}}""");
    var first = new CommunityApplicationQuestion("choice", "original", "Pick", "select", ["A", "B"], 0, false, default, default);
    var second = first with { Id = "another", OrderIndex = 1 };
    static RecordedResponse Questions(params CommunityApplicationQuestion[] questions) =>
        new(JsonSerializer.Serialize(new CommunityApplicationQuestionsResponse(questions)));
    var (model, _) = CreateViewModel(
        CommunityActionKind.Apply,
        preview, Questions(first, second),
        preview, Questions(first, second),
        preview, Questions(first with { Options = ["C", "D"] }, second with { FieldType = "multi_select" }));
    model.CommunitySlug = "builders";
    var token = TestContext.Current.CancellationToken;
    await model.LoadApplicationQuestionsAsync(token);
    model.SetApplicationAnswer("choice", "A");
    model.SetApplicationAnswer("another", "B");
    await model.LoadApplicationQuestionsAsync(token);
    Assert.Equal("A", model.ApplicationAnswers["choice"]);
    Assert.Equal("B", model.ApplicationAnswers["another"]);
    await model.LoadApplicationQuestionsAsync(token);
    Assert.Equal("", model.ApplicationAnswers["choice"]);
    Assert.Equal("", model.ApplicationAnswers["another"]);
  }

  [Fact]
  public async Task ReassignedSlugCannotReceiveQuestionlessDraft()
  {
    var (model, handler) = CreateViewModel(
        CommunityActionKind.Apply,
        new RecordedResponse("""{"application":{"id":"original","name":"Builders"}}"""),
        new RecordedResponse("""{"questions":[]}"""),
        new RecordedResponse("""{"code":"COMMUNITY_APPLICATION_RECIPIENT_CHANGED","message":"changed"}""", HttpStatusCode.Conflict));
    model.CommunitySlug = "builders";
    var token = TestContext.Current.CancellationToken;
    Assert.False(await model.SubmitAsync(token));
    await model.LoadApplicationQuestionsAsync(token);
    model.Message = "Private draft";
    Assert.False(await model.SubmitAsync(token));
    Assert.Contains("\"community_id\":\"original\"", handler.Requests[2].Body!, StringComparison.Ordinal);
    Assert.Contains("another community", model.ErrorMessage, StringComparison.Ordinal);
    await model.LoadApplicationQuestionsAsync(token);
    Assert.False(model.CanApply);
    Assert.False(await model.SubmitAsync(token));
    Assert.Equal("Private draft", model.Message);
    Assert.Equal(3, handler.Requests.Count);
  }

  [Fact]
  public async Task RefreshCannotRetargetAnExistingDraft()
  {
    var (model, handler) = CreateViewModel(
        CommunityActionKind.Apply,
        new RecordedResponse("""{"community":{"id":"original","name":"Builders"}}"""),
        new RecordedResponse("""{"questions":[]}"""),
        new RecordedResponse("""{"application":{"id":"other","name":"Other"}}"""));
    model.CommunitySlug = "builders";
    var token = TestContext.Current.CancellationToken;
    await model.LoadApplicationQuestionsAsync(token);
    model.Message = "Private draft";
    await model.LoadApplicationQuestionsAsync(token);
    Assert.False(await model.SubmitAsync(token));
    Assert.Equal("Private draft", model.Message);
    Assert.Equal(3, handler.Requests.Count);
  }

  [Fact]
  public async Task SubmitAsyncPreservesCreationCodeUntilExplicitDismiss()
  {
    var (viewModel, handler) = CreateViewModel(CommunityActionKind.Invite,
        new RecordedResponse(CreatedInviteResponse),
        new RecordedResponse(CreatedInviteResponse),
        new RecordedResponse("{}", HttpStatusCode.BadRequest));

    viewModel.CommunitySlug = "test-community";
    viewModel.Email = "person@example.com";

    Assert.True(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));

    Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
    Assert.Equal("/api/v1/communities/test-community/invites", handler.Requests[0].PathAndQuery);
    Assert.Contains("\"email\":\"person@example.com\"", handler.Requests[0].Body!, StringComparison.Ordinal);
    Assert.Equal("fresh-code", viewModel.CreatedInviteCode);
    viewModel.Email = null;
    Assert.False(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));
    Assert.Equal("fresh-code", viewModel.CreatedInviteCode);
    Assert.Single(handler.Requests);
    viewModel.Email = "second@example.com";
    Assert.False(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));
    Assert.Single(handler.Requests);
    viewModel.DismissInviteCode();
    Assert.Null(viewModel.CreatedInviteCode);
    Assert.True(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));
    Assert.Equal("fresh-code", viewModel.CreatedInviteCode);
    Assert.False(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));
    Assert.Equal("fresh-code", viewModel.CreatedInviteCode);
    Assert.Equal(2, handler.Requests.Count);
    viewModel.DismissInviteCode();
    Assert.False(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));
    Assert.Null(viewModel.CreatedInviteCode);
  }

  [Fact]
  public async Task SubmitAsyncRedeemsInviteCode()
  {
    var (viewModel, handler) = CreateViewModel(CommunityActionKind.RedeemInvite, new RecordedResponse("{}"));

    viewModel.Code = "invite-code";

    Assert.True(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));

    Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
    Assert.Equal("/api/v1/communities/invite-redemptions", handler.Requests[0].PathAndQuery);
    Assert.Contains("\"code\":\"invite-code\"", handler.Requests[0].Body!, StringComparison.Ordinal);
  }

  [Fact]
  public async Task SubmitAsyncReturnsIdleWhenCanceled()
  {
    var (viewModel, _) = CreateViewModel(CommunityActionKind.Create, new RecordedResponse("{}"));
    var cancellationTokenSource = new CancellationTokenSource();
    cancellationTokenSource.Cancel();
    viewModel.Name = "Test Community Name";
    viewModel.TurnstileToken = "token";

    Assert.False(await viewModel.SubmitAsync(cancellationTokenSource.Token));

    Assert.Equal(LoadState.Idle, viewModel.State);
    Assert.False(viewModel.HasError);
  }

  [Fact]
  public async Task SubmitAsyncCapturesApiFailures()
  {
    var (viewModel, handler) = CreateViewModel(
        CommunityActionKind.Create,
        new RecordedResponse("""{"error":"nope"}""", HttpStatusCode.BadRequest));

    viewModel.Name = "Test Community Name";
    viewModel.TurnstileToken = "token";

    Assert.False(await viewModel.SubmitAsync(TestContext.Current.CancellationToken));

    Assert.Equal(LoadState.Error, viewModel.State);
    Assert.True(viewModel.HasError);
    Assert.NotNull(viewModel.ErrorMessage);
    Assert.Empty(viewModel.TurnstileToken);
    Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
    Assert.Equal("/api/v1/communities", handler.Requests[0].PathAndQuery);
  }

  [Fact]
  public async Task SubmitAsyncRaisesHasErrorChangeWhenApiFails()
  {
    var (viewModel, _) = CreateViewModel(
        CommunityActionKind.Create,
        new RecordedResponse("""{"error":"nope"}""", HttpStatusCode.BadRequest));
    var changed = new List<string?>();
    viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

    await viewModel.SubmitAsync(TestContext.Current.CancellationToken);

    Assert.Contains(nameof(CommunityActionViewModel.HasError), changed);
  }

  [Fact]
  public void ReportTurnstileChallengeFailureSetsVisibleErrorAndClearsToken()
  {
    var (viewModel, _) = CreateViewModel(CommunityActionKind.Create);
    viewModel.TurnstileToken = "token";

    viewModel.ReportTurnstileChallengeFailure("Missing VOUCHA_TURNSTILE_SITE_KEY");

    Assert.Equal(LoadState.Error, viewModel.State);
    Assert.True(viewModel.HasError);
    Assert.Equal("Missing VOUCHA_TURNSTILE_SITE_KEY", viewModel.ErrorMessage);
    Assert.Empty(viewModel.TurnstileToken);
  }

  private static (CommunityActionViewModel ViewModel, RecordingHandler Handler) CreateViewModel(
      CommunityActionKind kind,
      params RecordedResponse[] responses)
  {
    return CreateViewModel(kind, null, responses);
  }

  private static (CommunityActionViewModel ViewModel, RecordingHandler Handler) CreateViewModel(
      CommunityActionKind kind,
      AppConfig? appConfig,
      params RecordedResponse[] responses)
  {
    var handler = new RecordingHandler(responses);
    var service = new ApiCommunitiesService(new VouchaApiClient(new HttpClient(handler)
    {
      BaseAddress = new Uri("https://api.test"),
    }));
    appConfig ??= new AppConfig(new Uri("https://api.test"), "site-key");
    return (new CommunityActionViewModel(service, kind, appConfig), handler);
  }
}
