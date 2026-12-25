using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class PostComposeFollowUpTests
{
  [Fact]
  public async Task AFollowUpCarriesTheSeriesLinkAndIsPostedOnce()
  {
    var service = new FollowUpPostsService(Anchor(offered: true));
    var model = await ComposerAsync(service);
    model.PostType = PostComposeTypes.Discussion;
    model.IsAnonymous = false;
    model.ResetDraft();
    Fill(model);
    model.ExperienceTemplateKey = "bank_account";

    var first = model.PublishAsync(TestContext.Current.CancellationToken);
    var second = model.PublishAsync(TestContext.Current.CancellationToken);
    service.Published.SetResult(new PostMutationResponse(new Post("post-2", "experience", "Title", "Body", "user-1")));
    await Task.WhenAll(first, second);
    model.ResetDraft();
    Fill(model);
    await model.PublishAsync(TestContext.Current.CancellationToken);

    var body = Assert.Single(service.Bodies);
    Assert.Equal("post-1", body.FollowUpToPostId);
    Assert.Equal("individual-1", body.SubjectIndividualId);
    Assert.Equal("experience", body.PostType);
    Assert.Equal("credit_card", body.ExperienceTemplateKey);
    Assert.True(body.IsAnonymous);
    Assert.False(model.IsValidExceptCaptcha);
  }

  [Fact]
  public async Task AFreeFormAnchorIsContinuedFreeForm()
  {
    var service = new FollowUpPostsService(Anchor(offered: true, template: null));
    var model = await ComposerAsync(service);
    Fill(model);
    model.StructuredDataJson = """
        {"topic_ids":["11111111-1111-4111-8111-111111111111"],"outcome_text":"Again",
        "application_date":"2026-03-01"}
        """;
    model.ExperienceTemplateKey = "bank_account";
    service.Published.SetResult(new PostMutationResponse(new Post("post-2", "experience", "Title", "Body", "user-1")));

    Assert.True(await model.PublishAsync(TestContext.Current.CancellationToken));
    Assert.False(model.CanChooseTemplate);
    Assert.Null(Assert.Single(service.Bodies).ExperienceTemplateKey);
  }

  [Theory]
  [InlineData(false, "credit_card")]
  [InlineData(true, "mortgage")]
  public async Task AnAnchorWithoutACreatableFollowUpShowsNoFormAndPostsNothing(bool offered, string template)
  {
    var service = new FollowUpPostsService(Anchor(offered, template));
    var model = await ComposerAsync(service);
    Fill(model);

    Assert.False(await model.PublishAsync(TestContext.Current.CancellationToken));
    Assert.False(model.ShowsForm);
    Assert.True(model.HasFollowUpError);
    Assert.Empty(service.Bodies);
  }

  private static async Task<PostComposeViewModel> ComposerAsync(IPostsService service)
  {
    var model = new PostComposeViewModel(service, new AppConfig(new Uri("https://api.example.test"), "site-key", true));
    await model.BeginFollowUpAsync("post-1", TestContext.Current.CancellationToken);
    return model;
  }

  private static void Fill(PostComposeViewModel model)
  {
    model.Title = "Second attempt";
    model.Markdown = "Body";
    model.TurnstileToken = "token";
    model.StructuredDataJson = """
        {"topic_ids":["11111111-1111-4111-8111-111111111111"],"attempt":"apply","result":"approved",
        "application_date":"2026-03-01"}
        """;
  }

  private static PostResponse Anchor(bool offered, string? template = "credit_card") =>
      new(
          new Post("post-1", "experience", "First", "Body", "user-1", IsAnonymous: true)
          {
            CanAddExperienceFollowUp = offered,
            ExperienceTemplateKey = template,
          },
          ExperienceSubject: new("individual-1"));

  private sealed class FollowUpPostsService(PostResponse anchor) : IPostsService
  {
    public List<CreatePostBody> Bodies { get; } = [];

    public TaskCompletionSource<PostMutationResponse> Published { get; } = new();

    public Task<PostResponse> FetchPostAsync(string postIdOrSlug, CancellationToken cancellationToken = default) =>
        Task.FromResult(anchor);

    public Task<PostMutationResponse> CreatePostAsync(
        CreatePostBody body, string idempotencyKey, CancellationToken cancellationToken = default)
    {
      Bodies.Add(body);
      return Published.Task;
    }

    public Task<PostsFeedResponse> FetchFeedAsync(
        FetchPostsFeedRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostsFeedResponse> FetchPostsAsync(
        FetchPostsRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostMutationResponse> UpdatePostAsync(
        string postIdOrSlug, UpdatePostBody body, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostMutationResponse> ArchivePostAsync(
        string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostMutationResponse> UnarchivePostAsync(
        string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DeletePostAsync(string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
  }
}
