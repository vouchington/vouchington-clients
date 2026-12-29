using System.Net;
using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class NativeMarkdownEditorViewAutocompleteTests
{
  [Fact]
  public async Task UserAutocompleteFollowsCursorToFillPage()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var handler = new QueuedResponseHandler();
    handler.Enqueue(SearchResponseJson(["al0", "al1", "al2", "al3", "al4"], "cursor-1", hasNextPage: true));
    handler.Enqueue(SearchResponseJson(["al5", "al6", "al7", "al8"], null, hasNextPage: false));
    var view = new NativeMarkdownEditorView
    {
      ApiClient = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }),
    };

    await ShowSuggestionsAsync(view);

    Assert.Equal(2, handler.Queries.Count);
    Assert.DoesNotContain("after=", handler.Queries[0]);
    Assert.Contains("after=cursor-1", handler.Queries[1]);
    var labels = SuggestionButtons(view).Select(button => button.Text).ToArray();
    Assert.Equal(["@al0", "@al1", "@al2", "@al3", "@al4", "@al5", "@al6", "@al7", "@al8"], labels);
  }

  [Fact]
  public async Task UserAutocompleteStopsAtPageSafetyBoundWithoutFillingPage()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var handler = new QueuedResponseHandler();
    for (var page = 0; page < 5; page++)
    {
      handler.Enqueue(SearchResponseJson([$"al{page}"], $"cursor-{page}", hasNextPage: true));
    }

    var view = new NativeMarkdownEditorView
    {
      ApiClient = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }),
    };

    await ShowSuggestionsAsync(view);

    Assert.Equal(5, handler.Queries.Count);
    Assert.Equal(5, SuggestionButtons(view).Count());
  }

  private static async Task ShowSuggestionsAsync(NativeMarkdownEditorView view)
  {
    var layout = Assert.IsType<VerticalStackLayout>(view.Content);
    var suggestions = Assert.Single(layout.Children.OfType<VerticalStackLayout>());
    var editor = Assert.Single(layout.Children.OfType<Editor>());
    var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    // RenderSuggestions makes the panel visible only after adding the last button.
    void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
      if (args.PropertyName == nameof(VisualElement.IsVisible) && suggestions.IsVisible)
      {
        rendered.TrySetResult();
      }
    }

    suggestions.PropertyChanged += OnChanged;
    try
    {
      editor.Text = "@al";
      await rendered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }
    finally
    {
      suggestions.PropertyChanged -= OnChanged;
    }
  }

  private static IEnumerable<Button> SuggestionButtons(Element root) =>
      Descendants<Button>(root).Where(button => button.Text is { } text && text.StartsWith('@'));

  private static string SearchResponseJson(IReadOnlyList<string> usernames, string? endCursor, bool hasNextPage)
  {
    var results = string.Join(",", usernames.Select((username, index) =>
        $$"""{"id":"u{{index}}-{{username}}","username":"{{username}}"}"""));
    var cursor = endCursor is null ? "null" : $"\"{endCursor}\"";
    return $$$"""
        {"results":[{{{results}}}],"page_info":{"end_cursor":{{{cursor}}},"has_next_page":{{{(hasNextPage ? "true" : "false")}}},"start_cursor":null}}
        """;
  }

  private static IEnumerable<T> Descendants<T>(Element root) where T : Element =>
      root.GetVisualTreeDescendants().OfType<T>();

  private sealed class QueuedResponseHandler : HttpMessageHandler
  {
    private readonly Queue<string> responses = new();
    public List<string> Queries { get; } = [];

    public void Enqueue(string json) => responses.Enqueue(json);

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
      Queries.Add(request.RequestUri?.Query ?? "");
      if (responses.Count == 0)
      {
        throw new InvalidOperationException("No queued response for " + request.RequestUri);
      }

      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(responses.Dequeue(), Encoding.UTF8, "application/json"),
      });
    }
  }
}
