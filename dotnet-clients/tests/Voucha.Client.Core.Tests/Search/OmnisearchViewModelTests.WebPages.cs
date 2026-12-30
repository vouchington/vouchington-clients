using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Search;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Search;

public sealed partial class OmnisearchViewModelTests
{
  private sealed class BrokenPageHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = request.RequestUri!.Query.Contains("after=", StringComparison.Ordinal)
              ? new StreamContent(new InterruptedStream())
              : new StringContent("""
                  {"results":[{"url":{"id":"one","url":"https://example.test/one"}}],
                   "page_info":{"has_next_page":true,"end_cursor":"next"}}
                  """),
        });
  }

  private sealed class InterruptedStream() : MemoryStream("{"u8.ToArray())
  {
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        ValueTask.FromException<int>(new IOException("Interrupted response"));
  }

  [Fact]
  public async Task InterruptedWebResponseLeavesRetryAvailable()
  {
    using var handler = new BrokenPageHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new OmnisearchViewModel(new VouchaApiClient(http)) { Query = "tree" };
    await model.SearchWebAsync(TestContext.Current.CancellationToken);
    await model.MoreWebResultsAsync(TestContext.Current.CancellationToken);
    Assert.Equal("/one", Assert.Single(Assert.Single(model.Groups).Rows).ExternalUrl?.AbsolutePath);
    Assert.True(model.HasError);
    Assert.True(model.HasWebPageAction);
    Assert.Equal("Try Again", model.WebPageAction);
  }

  [Theory]
  [InlineData("{}")]
  [InlineData("""{"results":[null],"page_info":{"has_next_page":false}}""")]
  [InlineData("""{"results":[{"url":null}],"page_info":{"has_next_page":false}}""")]
  [InlineData("""{"results":[],"page_info":{}}""")]
  [InlineData("""{"results":[{"url":{"id":"one"}}],"page_info":{"has_next_page":false}}""")]
  [InlineData("""{"results":[{"url":{"id":"one","url":" "}}],"page_info":{"has_next_page":false}}""")]
  public async Task InvalidWebPageCanRetryWithoutShowingPartialRows(string payload)
  {
    using var handler = new RecordingHandler([new(payload), new("""{"results":[],"page_info":{"has_next_page":false}}""")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new OmnisearchViewModel(new VouchaApiClient(http)) { Query = "tree" };
    var token = TestContext.Current.CancellationToken;
    await model.SearchWebAsync(token);
    Assert.True(model.HasError);
    Assert.Empty(model.Groups);
    Assert.Equal("Try Again", model.WebPageAction);
    await model.MoreWebResultsAsync(token);
    Assert.False(model.HasError);
    Assert.Equal(2, handler.Requests.Count);
  }

  [Theory]
  [InlineData("{}", HttpStatusCode.ServiceUnavailable)]
  [InlineData("""{"results":[],"page_info":{}}""", HttpStatusCode.OK)]
  [InlineData("""{"results":[{"url":{"id":"two"}}],"page_info":{"has_next_page":false}}""", HttpStatusCode.OK)]
  public async Task MoreWebResultsPreservesThePageAcrossFailureAndRetriesTheSameCursor(
      string failure, HttpStatusCode status)
  {
    const string first = """
        {"results":[{"url":{"id":"one","url":"https://example.test/one"},"snippet":"⟦MARK⟧First⟦/MARK⟧ ⟦MARK⟧hit⟦/MARK⟧"},
                    {"url":{"id":"first-only","url":"https://example.test/first-only"}},
                    {"url":{"id":"unsafe","url":"file:///private"}}],
         "page_info":{"has_next_page":true,"end_cursor":"xy+/="}}
        """;
    const string next = """
        {"results":[{"url":{"id":"one","url":"https://example.test/one"}},
                    {"url":{"id":"two","url":"https://example.test/two"}}],
         "page_info":{"has_next_page":false}}
        """;
    using var handler = new RecordingHandler([new(first), new(failure, status), new(next)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new OmnisearchViewModel(new VouchaApiClient(http)) { Query = "  green tree " };
    var token = TestContext.Current.CancellationToken;
    await model.SearchWebAsync(token);
    Assert.Equal(["/one", "/first-only"], Assert.Single(model.Groups).Rows.Select(row => row.ExternalUrl?.AbsolutePath));
    Assert.Equal("First hit", Assert.Single(model.Groups).Rows[0].Detail);
    Assert.Equal("Load more", model.WebPageAction);
    model.Query = "other";
    await model.MoreWebResultsAsync(token);
    Assert.Single(handler.Requests);
    model.Query = "green tree";
    await model.MoreWebResultsAsync(token);
    Assert.True(model.HasError);
    Assert.True(model.HasWebPageAction);
    Assert.Equal("Try Again", model.WebPageAction);
    Assert.Equal(["/one", "/first-only"], Assert.Single(model.Groups).Rows.Select(row => row.ExternalUrl?.AbsolutePath));
    Assert.Equal("First hit", Assert.Single(model.Groups).Rows[0].Detail);
    await model.MoreWebResultsAsync(token);
    Assert.False(model.HasError);
    Assert.False(model.HasWebPageAction);
    Assert.Equal("First hit", Assert.Single(model.Groups).Rows[0].Detail);
    Assert.Equal(["/one", "/first-only", "/two"], Assert.Single(model.Groups).Rows.Select(row => row.ExternalUrl?.AbsolutePath));
    Assert.DoesNotContain("after=", handler.Requests[0].PathAndQuery, StringComparison.Ordinal);
    var path = handler.Requests[1].PathAndQuery;
    Assert.StartsWith("/api/v1/web-search?", path, StringComparison.Ordinal);
    Assert.Contains("query=green%20tree", path, StringComparison.Ordinal);
    Assert.Contains("after=xy%2B%2F%3D", path, StringComparison.Ordinal);
    Assert.Equal(path, handler.Requests[2].PathAndQuery);
  }
}
