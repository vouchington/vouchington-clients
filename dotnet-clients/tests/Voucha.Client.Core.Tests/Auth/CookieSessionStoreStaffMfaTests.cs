using System.Net;
using System.Text;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed class CookieSessionStoreStaffMfaTests
{
  private const string Staff = """{"identity":{"id":"staff","username":"staff","staff_mfa_required":true}}""";
  private const string Member = """{"identity":{"id":"member","username":"member"}}""";

  [Theory]
  [InlineData(Staff, true)]
  [InlineData(Member, false)]
  [InlineData("""{"identity":{"id":"staff","username":"staff","staff_mfa_required":false}}""", false)]
  public async Task OnlyATrueFieldRequiresMfa(string body, bool expected)
  {
    using var fixture = new Fixture();
    fixture.Handler.Enqueue(body);
    Assert.False(fixture.Store.Current.IsStaffMfaRequired);

    await fixture.RefreshAsync();

    Assert.Equal(expected, fixture.Store.Current.IsStaffMfaRequired);
  }

  [Fact]
  public async Task NextIdentityReplacesTheRequirement()
  {
    using var fixture = new Fixture();
    fixture.Handler.Enqueue(Staff);
    await fixture.RefreshAsync();
    fixture.Handler.Enqueue(Member);

    await fixture.RefreshAsync();

    Assert.False(fixture.Store.Current.IsStaffMfaRequired);
  }

  [Fact]
  public async Task SignOutClearsTheRequirement()
  {
    using var fixture = new Fixture();
    fixture.Handler.Enqueue(Staff);
    await fixture.RefreshAsync();
    fixture.Handler.Enqueue("{}");

    await fixture.Store.SignOutAsync(TestContext.Current.CancellationToken);

    Assert.False(fixture.Store.Current.IsStaffMfaRequired);
  }

  [Fact]
  public async Task LateResponseForAnEarlierAccountDoesNotRequireMfaOfTheNextOne()
  {
    using var fixture = new Fixture();
    var earlier = fixture.Handler.Hold();
    var first = fixture.RefreshAsync();
    await fixture.Handler.Received.WaitAsync(TestContext.Current.CancellationToken);
    fixture.Handler.Enqueue("{}");
    await fixture.Store.SignOutAsync(TestContext.Current.CancellationToken);

    earlier.SetResult(Staff);
    await first;

    Assert.False(fixture.Store.Current.IsStaffMfaRequired);
  }

  private sealed class Fixture : IDisposable
  {
    private readonly SessionCookieJar cookieJar;

    public Fixture()
    {
      var origin = new Uri("https://api.test");
      cookieJar = new SessionCookieJar(new CookieContainer(), origin, new NoCookiePersistence());
      Store = new CookieSessionStore(
          new VouchaApiClient(new HttpClient(Handler) { BaseAddress = origin }), cookieJar);
    }

    public QueueHandler Handler { get; } = new();
    public CookieSessionStore Store { get; }

    public Task RefreshAsync() =>
        ((IForcedSessionRefreshStore)Store).RefreshAsync(force: true, TestContext.Current.CancellationToken);

    public void Dispose() => cookieJar.Dispose();
  }

  private sealed class QueueHandler : HttpMessageHandler
  {
    private readonly Queue<Task<string>> bodies = new();

    public SemaphoreSlim Received { get; } = new(0);

    public void Enqueue(string body) => bodies.Enqueue(Task.FromResult(body));

    public TaskCompletionSource<string> Hold()
    {
      var held = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
      bodies.Enqueue(held.Task);
      return held;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
      var body = bodies.Dequeue();
      Received.Release();
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(await body, Encoding.UTF8, "application/json"),
      };
    }
  }

  private sealed class NoCookiePersistence : ISessionCookiePersistence
  {
    public Task<string?> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(default(string?));

    public Task WriteAsync(string serializedCookies, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ClearAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
