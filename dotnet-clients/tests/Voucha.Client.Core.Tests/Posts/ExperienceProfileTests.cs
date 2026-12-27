using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class ExperienceProfileTests
{
  private static RecordedResponse Fixture(string name) => new(ApiFixtureLoader.LoadResponse(name));

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public async Task OptInsUsePublishedPostAndNeverRepublishAfterFailure(bool profileFails, bool recordFails)
  {
    var cancellation = TestContext.Current.CancellationToken;
    var failure = new RecordedResponse("{}", HttpStatusCode.Forbidden);
    using var handler = new RecordingHandler([
        Fixture("native.my.experience-subjects"),
        Fixture("native.my.financial-profile.self"),
        Fixture("native.my.financial-profile.member"),
        Fixture("native.topics.search.experience"),
        Fixture("native.posts.experience.create"),
        profileFails ? failure : Fixture("native.my.financial-profile.update"),
        recordFails ? failure : Fixture("native.my.experience-profile-records.save"),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = Composer(http, new());
    await model.LoadExperienceAsync(cancellation);
    Assert.Null(model.Subject);
    Assert.Equal("/api/v1/my/financial-profile", handler.PathAndQuery);
    await model.ChooseSubjectAsync(1, cancellation);
    Assert.Equal("/api/v1/my/financial-profile?subject_individual_id=" + ExperienceFixtureRequests.Member, handler.PathAndQuery);
    Assert.False(model.SaveProfile);
    Assert.Equal("670-739", model.Fields.Get("credit_score_range"));
    await FillAsync(model, cancellation);
    model.SaveProfile = model.SaveApproval = true;
    Assert.True(await model.PublishAsync(cancellation));
    Assert.True(model.HasPublished);
    Assert.Equal(profileFails || recordFails, model.HasError);
    Assert.False(await model.PublishAsync(cancellation));

    var post = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Post);
    var body = JsonSerializer.Deserialize<JsonElement>(post.Body!);
    Assert.Equal(ExperienceFixtureRequests.Member, body.GetProperty("subject_individual_id").GetString());
    var data = body.GetProperty("structured_data");
    Assert.Equal(2500000, data.GetProperty("total_credit_limit_all_cards").GetProperty("amount").GetInt32());
    Assert.Equal(7500000, data.GetProperty("stated_income_range").GetProperty("minimum").GetProperty("amount").GetInt32());
    Assert.Collection(handler.Requests.Where(r => r.Method == HttpMethod.Put), update =>
    {
      Assert.Equal("/api/v1/my/financial-profile?experience_post_id=" + ExperienceFixtureRequests.Post, update.PathAndQuery);
      var payload = JsonSerializer.Deserialize<JsonElement>(update.Body!);
      Assert.Equal("740-799", payload.GetProperty("credit_score_range").GetString());
      Assert.Equal(2500000, payload.GetProperty("total_credit_limit").GetProperty("amount").GetInt32());
      Assert.False(payload.TryGetProperty("topic_ids", out _));
    }, save => Assert.Equal("/api/v1/my/experience-profile-records/" + ExperienceFixtureRequests.Post, save.PathAndQuery));
  }

  [Fact]
  public async Task PendingAccessSkipsReadAndBothSaves()
  {
    var cancellation = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler([
        Fixture("native.my.experience-subjects"),
        Fixture("native.my.financial-profile.self"),
        Fixture("native.topics.search.experience"),
        Fixture("native.posts.experience.create"),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = Composer(http, new());
    await model.LoadExperienceAsync(cancellation);
    await model.ChooseSubjectAsync(2, cancellation);
    Assert.True(model.AwaitingAccess);
    Assert.False(model.CanSaveProfile);
    await FillAsync(model, cancellation);
    model.SaveApproval = model.SaveProfile = true;
    Assert.True(await model.PublishAsync(cancellation));
    Assert.DoesNotContain(handler.Requests, request => request.Method == HttpMethod.Put);
    Assert.Equal(4, handler.Requests.Count);
  }

  [Fact]
  public async Task ChangingAccountsDropsDraftAndProfile()
  {
    var cancellation = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler([
        Fixture("native.my.experience-subjects"),
        Fixture("native.my.financial-profile.self"),
        Fixture("native.my.financial-profile.member"),
        Fixture("native.topics.search.experience"),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ConfirmationSessionStore();
    using var model = Composer(http, session);
    model.AttachFollowUpSession();
    await model.LoadExperienceAsync(cancellation);
    await model.ChooseSubjectAsync(1, cancellation);
    await FillAsync(model, cancellation);
    model.SaveApproval = model.SaveProfile = true;
    session.Change("next");
    Assert.False(await model.PublishAsync(cancellation));
    Assert.Null(model.Subject);
    Assert.Empty(model.Subjects);
    Assert.Empty(model.Title);
    Assert.Empty(model.StructuredDataJson);
    Assert.Empty(model.Fields.Get("credit_score_range"));
    Assert.False(model.SaveProfile);
    Assert.False(model.SaveApproval);
    Assert.DoesNotContain(handler.Requests, request => request.Method != HttpMethod.Get);
  }

  private static PostComposeViewModel Composer(HttpClient http, ConfirmationSessionStore session)
  {
    var client = new VouchaApiClient(http);
    return new PostComposeViewModel(new ApiPostsService(client), new AppConfig(http.BaseAddress!, "site-key", true),
        sessionStore: session, experienceClient: client)
    {
      PostType = PostComposeTypes.Experience,
      ExperienceTemplateKey = "credit_card",
    };
  }

  private static async Task FillAsync(PostComposeViewModel model, CancellationToken cancellationToken)
  {
    await model.SearchExperienceTopicsAsync("card", cancellationToken);
    model.Fields.AddTopic(Assert.Single(model.TopicMatches));
    model.Fields.Set("attempt", "apply");
    model.Fields.Set("result", "approved");
    model.Fields.Set("credit_score_range", "740-799");
    model.Title = "Card application";
    model.Markdown = "The application was approved.";
  }
}
