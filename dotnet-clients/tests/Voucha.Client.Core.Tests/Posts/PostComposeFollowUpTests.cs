using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Relations;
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

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AccountChangeOffersRetryAndDiscardsTheOldAnchorAndDraft(bool loading)
  {
    var account = new Account();
    var service = new FollowUpPostsService(Anchor(true, "bank_account"));
    var delayed = new TaskCompletionSource<PostResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    if (loading) service.HeldAnchor = delayed.Task;
    using var model = new PostComposeViewModel(service, new AppConfig(new Uri("https://api.test")), sessionStore: account);
    var cancellation = TestContext.Current.CancellationToken;
    var first = model.BeginFollowUpAsync("post-1", cancellation);
    model.AttachFollowUpSession();
    if (!loading)
    {
      await first;
      Fill(model);
      account.SwitchTo("user-1");
      Assert.True(model.ShowsForm);
      Assert.NotEmpty(model.Title);
    }

    account.SwitchTo("user-2");

    Assert.False(model.ShowsForm);
    Assert.False(model.IsFollowUpLoading);
    Assert.True(model.HasFollowUpError);
    Assert.NotEmpty(model.FollowUpError!);
    Assert.Empty(model.Title);
    Assert.False(await model.PublishAsync(cancellation));
    Assert.Empty(service.Bodies);
    service.HeldAnchor = null;
    await model.RetryFollowUpAsync(cancellation);
    delayed.SetResult(Anchor(true));
    await first;

    Assert.True(model.ShowsForm);
    Assert.False(model.HasFollowUpError);
    Assert.Equal("bank_account", model.ExperienceTemplateKey);
    Assert.Equal(["post-1", "post-1"], service.Anchors);
  }

  [Fact]
  public async Task PlansResetCannotKeepThePreviousAccountPublishResult()
  {
    var account = new Account();
    var service = new FollowUpPostsService(Anchor(true));
    using var model = new PostComposeViewModel(service, new AppConfig(new Uri("https://api.test"), "site-key", true), sessionStore: account);
    model.AttachFollowUpSession();
    model.Title = "Previous post";
    model.Markdown = "Body";
    model.TurnstileToken = "token";
    service.Published.SetResult(new PostMutationResponse(new Post("post-2", "discussion", "Old", "Body", "user-1")));
    Assert.True(await model.PublishAsync(TestContext.Current.CancellationToken));
    model.PostType = PostComposeTypes.Experience;
    Assert.True(model.HasPublished);
    var gate = model.EmailVerificationGate;
    model.DraftAccountChanged += (_, _) => model.ResetDraft();

    account.SwitchTo("user-2");

    Assert.False(model.HasPublished);
    Assert.NotSame(gate, model.EmailVerificationGate);
  }

  [Fact]
  public void DraftAccountChangeIsRaisedOnlyWhenTheOwnerChanges()
  {
    var account = new Account();
    using var model = new PostComposeViewModel(
        new FollowUpPostsService(Anchor(true)), new AppConfig(new Uri("https://api.test")), sessionStore: account);
    var changes = 0;
    model.DraftAccountChanged += (_, _) => changes++;
    model.AttachFollowUpSession();
    account.SwitchTo("user-1");
    Assert.Equal(0, changes);
    account.SwitchTo("user-2");
    Assert.Equal(1, changes);
    model.DetachFollowUpSession();
    account.SwitchTo("user-3");
    Assert.Equal(1, changes);
    model.AttachFollowUpSession();
    Assert.Equal(2, changes);
  }

  [Fact]
  public async Task ReturningAfterAnAccountSwitchInvalidatesTheDraftAndALatePublish()
  {
    var account = new Account();
    var service = new FollowUpPostsService(Anchor(true));
    using var model = new PostComposeViewModel(service, new AppConfig(new Uri("https://api.test"), "site-key", true), sessionStore: account);
    var cancellation = TestContext.Current.CancellationToken;
    await model.BeginFollowUpAsync("post-1", cancellation);
    model.AttachFollowUpSession();
    Fill(model);
    var publishing = model.PublishAsync(cancellation);
    Assert.Single(service.Bodies);
    model.DetachFollowUpSession();
    Assert.False(account.HasListener);
    account.SwitchTo("user-2");
    model.AttachFollowUpSession();
    Assert.True(model.HasFollowUpError);
    await model.RetryFollowUpAsync(cancellation);
    service.Published.SetResult(new PostMutationResponse(new Post("post-2", "experience", "Old", "Body", "user-1")));

    Assert.False(await publishing);
    Assert.False(model.HasPublished);
    Assert.False(model.IsPublishing);
    Assert.True(model.ShowsForm);
  }

  [Fact]
  public async Task SwitchingAccountsDuringRelationCreationStopsFurtherWrites()
  {
    var account = new Account();
    var service = new FollowUpPostsService(Anchor(true));
    var relations = new SwitchingRelations(account);
    using var model = new PostComposeViewModel(service, new AppConfig(new Uri("https://api.test"), "site-key", true),
        relationsService: relations, sessionStore: account);
    await model.BeginFollowUpAsync("post-1", TestContext.Current.CancellationToken);
    model.AttachFollowUpSession();
    Fill(model);
    model.SetRelatedUrls([new("url-1"), new("url-2")]);
    service.Published.SetResult(new PostMutationResponse(new Post("post-2", "experience", "Old", "Body", "user-1")));

    Assert.False(await model.PublishAsync(TestContext.Current.CancellationToken));
    Assert.Equal(1, relations.Writes);
    Assert.True(model.HasFollowUpError);
    Assert.False(model.HasPublished);
  }

  private sealed class SwitchingRelations(Account account) : IEntityRelationsService
  {
    public int Writes { get; private set; }

    public Task<EntityRelationsResponse> FetchAsync(EntityRelationsRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<EntityRelationResponse> CreateAsync(CreateEntityRelationRequest request, CancellationToken cancellationToken = default)
    {
      Writes++;
      account.SwitchTo("user-2");
      return Task.FromResult(new EntityRelationResponse(new EntityRelation("relation-1")));
    }
  }

  private sealed class Account : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public bool HasListener => SessionChanged is not null;
    public SessionSnapshot Current { get; private set; } = new(new User("user-1", "user-1"));

    public void SwitchTo(string id)
    {
      Current = new(new User(id, id));
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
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

    public Task<PostResponse>? HeldAnchor { get; set; }
    public List<string> Anchors { get; } = [];

    public Task<PostResponse> FetchPostAsync(string postIdOrSlug, CancellationToken cancellationToken = default)
    {
      Anchors.Add(postIdOrSlug);
      return HeldAnchor ?? Task.FromResult(anchor);
    }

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
