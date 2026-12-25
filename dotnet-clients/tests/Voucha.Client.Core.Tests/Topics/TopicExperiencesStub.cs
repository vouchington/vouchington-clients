using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.Core.Tests.Topics;

/// <summary>Canned responses for one topic's Experiences section, keyed by topic and request kind.</summary>
internal sealed class TopicExperiencesStub : HttpMessageHandler
{
  private readonly Dictionary<string, Queue<(HttpStatusCode Status, string Body, Task? Gate)>> responses = [];

  public List<string> Requests { get; } = [];

  public TopicExperiencesViewModel Model(
      IUiLocalization? localization = null, IUiLocaleController? localeController = null) => new(
      new VouchaApiClient(new HttpClient(this) { BaseAddress = new Uri("https://api.test") }),
      localization, localeController);

  public void Summary(string topic, string summary, HttpStatusCode status = HttpStatusCode.OK) =>
      SummaryBody(topic, $$"""{"experience_summary":{{summary}}}""", status);

  public void SummaryBody(string topic, string body, HttpStatusCode status = HttpStatusCode.OK) =>
      Add($"/api/v1/topics/{topic}/experience-summary", status, body);

  public void Topic(string topic) => Add(
      $"/api/v1/topics/{topic}", HttpStatusCode.OK,
      $$$"""{"topic":{"id":"id-{{{topic}}}","name":"Topic","slug":"{{{topic}}}","topic_type":"topic"}}""");

  public void Page(string body, HttpStatusCode status = HttpStatusCode.OK, Task? gate = null) =>
      Add("/api/v1/posts", status, body, gate);

  /// <summary>One page of Experiences, each titled after its id.</summary>
  public static string Feed(string[] ids, string? next = null) => JsonSerializer.Serialize(new
  {
    results = ids.Select(id => new { id }),
    page_info = new { has_next_page = next is not null, end_cursor = next },
    posts = ids.ToDictionary(id => id, id => new { id, post_type = "experience", title = $"Title {id}" }),
  });

  private void Add(string path, HttpStatusCode status, string body, Task? gate = null)
  {
    if (!responses.TryGetValue(path, out var queue)) responses[path] = queue = new();
    queue.Enqueue((status, body, gate));
  }

  protected override async Task<HttpResponseMessage> SendAsync(
      HttpRequestMessage request, CancellationToken cancellationToken)
  {
    Requests.Add(request.RequestUri!.PathAndQuery);
    var (status, body, gate) = responses[request.RequestUri.AbsolutePath].Dequeue();
    if (gate is not null) await gate.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    return new HttpResponseMessage(status) { Content = new StringContent(body), RequestMessage = request };
  }
}
