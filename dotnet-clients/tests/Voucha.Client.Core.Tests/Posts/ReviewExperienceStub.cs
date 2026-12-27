using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;

namespace Voucha.Client.Core.Tests.Posts;

/// <summary>Canned responses for the review composer, and a signed-in member.</summary>
internal sealed class ReviewExperienceStub : HttpMessageHandler, ISessionStore
{
  public Queue<(HttpStatusCode Status, string Body)> Pages { get; } = new();

  public List<string> Requests { get; } = [];

  public List<string> Bodies { get; } = [];

  public string Limits { get; set; } = ApiFixtureLoader.LoadResponse("native.content-limits.default");

  public HttpStatusCode LimitsStatus { get; set; } = HttpStatusCode.OK;

  /// <summary>A request whose path ends with this times out the way HttpClient reports it.</summary>
  public string? TimeoutPath { get; set; }

  public Task? PendingPatch { get; set; }

  public Task? PendingPage { get; set; }

  private SessionSnapshot current = new(new User("user-1", "user"));

  public SessionSnapshot Current
  {
    get => current;
    set
    {
      current = value;
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(value));
    }
  }

  public event EventHandler<SessionChangedEventArgs>? SessionChanged;
  public bool HasListener => SessionChanged is not null;

  public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

  public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

  public ApiPostsService Service() => new(
      new VouchaApiClient(new HttpClient(this) { BaseAddress = new Uri("https://api.test") }));

  public ReviewExperiencePickerViewModel Picker() =>
      new(Service(), this, Core.Localization.UiLocalization.English);

  public void Page(string body, HttpStatusCode status = HttpStatusCode.OK) => Pages.Enqueue((status, body));

  /// <summary>One page of the member's experiences, each titled after its id.</summary>
  public static string Feed(string? next, params (string Id, bool Anonymous)[] experiences) =>
      JsonSerializer.Serialize(new
      {
        results = experiences.Select(experience => new { id = experience.Id }),
        page_info = new { has_next_page = next is not null, end_cursor = next },
        posts = experiences.ToDictionary(experience => experience.Id, experience => new
        {
          id = experience.Id,
          post_type = "experience",
          title = $"Title {experience.Id}",
          is_anonymous = experience.Anonymous,
        }),
        users = new { },
        communities = new { },
      });

  protected override async Task<HttpResponseMessage> SendAsync(
      HttpRequestMessage request, CancellationToken cancellationToken)
  {
    Requests.Add(request.RequestUri!.PathAndQuery);
    if (TimeoutPath is { } path && request.RequestUri.AbsolutePath.EndsWith(path, StringComparison.Ordinal))
    {
      throw new TaskCanceledException();
    }
    var (status, body) = (LimitsStatus, Limits);
    if (request.Method == HttpMethod.Patch)
    {
      Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
      if (PendingPatch is { } patch) await patch.WaitAsync(cancellationToken);
      (status, body) = (HttpStatusCode.OK, ApiFixtureLoader.LoadResponse("native.posts.review-update-experiences"));
    }
    else if (request.Method == HttpMethod.Post)
    {
      Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
      (status, body) = (HttpStatusCode.Created, """{"post":{"id":"review-1","post_type":"review"}}""");
    }
    else if (request.RequestUri.AbsolutePath == "/api/v1/posts")
    {
      (status, body) = Pages.Dequeue();
      if (PendingPage is { } pending) await pending.WaitAsync(cancellationToken);
    }
    return new HttpResponseMessage(status) { Content = new StringContent(body), RequestMessage = request };
  }
}
