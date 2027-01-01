using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class AuthorProofTests
{
  private static readonly Post Own = new("post", "review", null, "Text", "owner");
  private static RecordedResponse Requested => new(ApiFixtureLoader.LoadResponse("native.posts.author-proof.requested"));
  private static RecordedResponse Attached => new(ApiFixtureLoader.LoadResponse("native.posts.author-proof.attached"));

  [Fact]
  public void OnlyTheSignedInAuthorHasProofControlsOnAnEligiblePost()
  {
    using var http = new HttpClient(new RecordingHandler([]));
    var client = new VouchaApiClient(http);
    var session = new DeletionSessionStore();
    Assert.Null(AuthorProofViewModel.ForPost(Own, session, client));
    session.Change("owner", 1);
    var model = Assert.IsType<AuthorProofViewModel>(AuthorProofViewModel.ForPost(Own, session, client));
    Assert.True(model.Matches(Own));
    Assert.False(model.Matches(Own with { Id = "other" }));
    foreach (var post in new[] { Own with { PostType = "comment" }, Own with { PostType = "topic_recommendation" },
        Own with { DeletedAt = DateTimeOffset.UnixEpoch }, Own with { PlaceholderState = "deleted" },
        Own with { CreatedById = null }, Own with { CreatedById = "another" } })
    {
      Assert.Null(AuthorProofViewModel.ForPost(post, session, client));
      Assert.False(model.Matches(post));
    }
    Assert.False(model.Matches(null));
  }

  [Theory]
  [InlineData("89504E470D0A1A0A")]
  [InlineData("FFD8FF")]
  [InlineData("255044462D")]
  public async Task UploadSendsOnlyBase64AndRefreshesStatus(string header)
  {
    using var handler = new RecordingHandler([Requested, new("", HttpStatusCode.NoContent), Attached]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = Create(http);
    await model.LoadAsync();
    Assert.True(model.CanUpload);
    Assert.NotNull(model.Status!.ProofRequestedUntil);
    var bytes = new byte[1024 * 1024];
    Convert.FromHexString(header).CopyTo(bytes, 0);
    await model.UploadAsync(() => Task.FromResult<Stream?>(new MemoryStream(bytes)));
    Assert.Equal(UiMessageKey.SharedProofUploaded, model.Message?.Key);
    Assert.True(model.CanRemove);
    Assert.False(model.CanUpload);
    Assert.Equal([HttpMethod.Get, HttpMethod.Post, HttpMethod.Get], handler.Requests.Select(r => r.Method));
    var write = handler.Requests[1];
    Assert.Equal("/api/v1/posts/post/proof", write.PathAndQuery);
    using var payload = JsonDocument.Parse(write.Body!);
    Assert.Equal("contentBase64", Assert.Single(payload.RootElement.EnumerateObject()).Name);
    Assert.Equal(bytes, payload.RootElement.GetProperty("contentBase64").GetBytesFromBase64());
  }

  [Fact]
  public async Task RejectsWrongSignatureAndOversizedProofWithoutUploadingOrReadingBeyondLimit()
  {
    using var handler = new RecordingHandler([Requested]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = Create(http);
    await model.LoadAsync();
    await model.UploadAsync(() => Task.FromResult<Stream?>(null));
    Assert.Null(model.Message);
    await model.UploadAsync(() => Task.FromResult<Stream?>(new MemoryStream([1, 2, 3])));
    Assert.Equal(UiMessageKey.SharedProofInvalidFile, model.Message?.Key);
    var bytes = new byte[2 * 1024 * 1024];
    "%PDF-"u8.CopyTo(bytes);
    using var stream = new MeasuredStream(bytes);
    await model.UploadAsync(() => Task.FromResult<Stream?>(stream));
    Assert.Equal(1024 * 1024 + 1, stream.ReadBeforeClose);
    Assert.False(stream.CanRead);
    Assert.Equal(UiMessageKey.SharedProofInvalidFile, model.Message?.Key);
    Assert.True(model.CanUpload);
    Assert.Single(handler.Requests);
  }

  [Fact]
  public async Task RemovalRequiresConsentAndRetriesOnlyTheReadAfterACommittedWrite()
  {
    using var handler = new RecordingHandler([Attached, new("", HttpStatusCode.NoContent),
        new("", HttpStatusCode.InternalServerError), Requested]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = Create(http);
    await model.LoadAsync();
    await model.RemoveAsync(() => Task.FromResult(false));
    Assert.Single(handler.Requests);
    await model.RemoveAsync(() => Task.FromResult(true));
    Assert.Null(model.Status);
    Assert.Equal(UiMessageKey.SharedProofRemoved, model.Message?.Key);
    Assert.False(model.CanRemove);
    await model.LoadAsync();
    Assert.True(model.CanUpload);
    Assert.Equal([HttpMethod.Get, HttpMethod.Delete, HttpMethod.Get, HttpMethod.Get], handler.Requests.Select(r => r.Method));
  }

  [Fact]
  public async Task ARefusalReloadsAndALegalHoldPreventsFurtherRemoval()
  {
    using var handler = new RecordingHandler([Attached, new("", HttpStatusCode.Conflict),
        new("""{"hasProof":true,"legalHold":true,"proofVerified":false,"canVerify":false}""")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = Create(http);
    await model.LoadAsync();
    await model.RemoveAsync(() => Task.FromResult(true));
    Assert.True(model.Status!.LegalHold);
    Assert.Equal(UiMessageKey.SharedProofUpdateFailed, model.Message?.Key);
    Assert.False(model.CanRemove);
    await model.RemoveAsync(() => throw new InvalidOperationException());
    Assert.Equal(3, handler.Requests.Count);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AStalePickerOrConfirmationCannotWrite(bool picker)
  {
    using var handler = new RecordingHandler([picker ? Requested : Attached]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new DeletionSessionStore();
    var model = Create(http, session);
    await model.LoadAsync();
    if (picker)
    {
      var picked = new TaskCompletionSource<Stream?>(TaskCreationOptions.RunContinuationsAsynchronously);
      var pending = model.UploadAsync(() => picked.Task);
      await model.UploadAsync(() => throw new InvalidOperationException());
      session.Change("owner", 2);
      picked.SetResult(new MemoryStream("%PDF-"u8.ToArray()));
      await pending;
    }
    else
    {
      await model.RemoveAsync(() =>
      {
        model.Close();
        return Task.FromResult(true);
      });
      Assert.Null(model.Status);
    }
    Assert.False(model.Active);
    Assert.Single(handler.Requests);
  }

  [Theory]
  [InlineData(HttpStatusCode.Conflict, """{"message":"  "}""")]
  [InlineData(HttpStatusCode.Conflict, """{"message":"Cannot open /private/tmp/report.pdf"}""")]
  [InlineData(HttpStatusCode.Conflict, """{"message":"Cannot read C:\\files\\proof.pdf"}""")]
  [InlineData(HttpStatusCode.Conflict, """{"message":"Failure\ntrace"}""")]
  [InlineData(HttpStatusCode.Conflict, """{"detail":"Internal error"}""")]
  [InlineData(HttpStatusCode.RequestTimeout, """{"message":"Gateway timeout"}""")]
  [InlineData(HttpStatusCode.ServiceUnavailable, """{"message":"Internal error"}""")]
  public async Task AnUnsafeOrMissingMessageKeepsTheLocalizedFallback(HttpStatusCode status, string body)
  {
    using var handler = new RecordingHandler([Attached, new(body, status), Attached]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = Create(http);
    await model.LoadAsync();
    await model.RemoveAsync(() => Task.FromResult(true));
    Assert.Equal(UiMessageKey.SharedProofUpdateFailed, model.Message?.Key);
    Assert.True(model.CanRemove);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ADelayedRefusalCannotEscapeItsAccountOrExposeTransportErrors(bool switchSession)
  {
    using var handler = new LateRead(pauseDelete: true, failTransport: !switchSession);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new DeletionSessionStore();
    var model = Create(http, session);
    await model.LoadAsync();
    var remove = model.RemoveAsync(() => Task.FromResult(true));
    await handler.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
    if (switchSession) session.Change("another", 2);
    handler.Resume.SetResult();
    await remove.WaitAsync(TestContext.Current.CancellationToken);
    if (switchSession) Assert.Null(model.Message);
    else Assert.Equal(UiMessageKey.SharedProofUpdateFailed, model.Message?.Key);
  }

  [Fact]
  public async Task AnEarlierSessionCannotPublishAReadEvenAfterTheSameAccountReturns()
  {
    using var handler = new LateRead();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new DeletionSessionStore();
    var model = Create(http, session);
    var load = model.LoadAsync();
    await handler.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
    session.Change(null, 2);
    session.Change("owner", 3);
    handler.Resume.SetResult();
    await load.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Null(model.Status);
    Assert.False(model.CanRemove);
    Assert.False(model.Matches(Own));
  }

  private sealed class LateRead(bool pauseDelete = false, bool failTransport = false) : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (pauseDelete && request.Method == HttpMethod.Get)
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Attached.Body) };
      Started.SetResult();
      await Resume.Task.WaitAsync(cancellationToken);
      if (failTransport) throw new HttpRequestException("Failed to send /private/report.pdf");
      if (pauseDelete)
        return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent("""{"message":"Old refusal"}""") };
      return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Attached.Body) };
    }
  }

  private sealed class MeasuredStream(byte[] bytes) : MemoryStream(bytes)
  {
    public long ReadBeforeClose { get; private set; }

    protected override void Dispose(bool disposing)
    {
      if (CanRead) ReadBeforeClose = Position;
      base.Dispose(disposing);
    }
  }

  private static AuthorProofViewModel Create(HttpClient http, DeletionSessionStore? session = null)
  {
    session ??= new DeletionSessionStore();
    session.Change("owner", 1);
    return AuthorProofViewModel.ForPost(Own, session, new VouchaApiClient(http))!;
  }
}
