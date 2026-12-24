using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

/// <summary>A load that returns early must still observe the requests it no longer waits for.</summary>
public sealed class CommentThreadAbandonedRequestTests
{
  [Theory]
  [InlineData(HttpStatusCode.OK)]
  [InlineData(HttpStatusCode.NotFound)]
  public async Task AnEarlyReturnLeavesNoUnobservedRequestFailure(HttpStatusCode rootStatus)
  {
    var marker = $"abandoned-{Guid.NewGuid():N}";
    var unobserved = 0;
    void Count(object? sender, UnobservedTaskExceptionEventArgs args)
    {
      if (args.Exception.ToString().Contains(marker, StringComparison.Ordinal)) Interlocked.Increment(ref unobserved);
    }

    TaskScheduler.UnobservedTaskException += Count;
    try
    {
      await LoadAndDropAsync(rootStatus, marker);
      // Finalizing a failed task nobody observed is what raises the event.
      GC.Collect();
      GC.WaitForPendingFinalizers();
      GC.Collect();

      Assert.Equal(0, Volatile.Read(ref unobserved));
    }
    finally
    {
      TaskScheduler.UnobservedTaskException -= Count;
    }
  }

  // Kept out of the caller, so nothing keeps the request tasks alive when it collects.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static async Task LoadAndDropAsync(HttpStatusCode rootStatus, string marker)
  {
    using var http = new HttpClient(new FailingDiscussionHandler(rootStatus, marker))
    {
      BaseAddress = new Uri("https://api.test"),
    };
    var service = new ApiPostsService(new VouchaApiClient(http));
    var viewModel = new CommentThreadViewModel(service, service, "root-1", "user-1");
    await viewModel.LoadPermalinkAsync("comment-1", TestContext.Current.CancellationToken);
  }

  private sealed class FailingDiscussionHandler(HttpStatusCode rootStatus, string marker) : HttpMessageHandler
  {
    private const string Unpublished =
        """
        {
          "post": { "id": "root-1", "post_type": "discussion", "title": "Root", "markdown": "Body",
            "created_by_id": "user-1", "community_id": "community-1", "privacy": "public" },
          "community_review_state": "pending_approval"
        }
        """;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.RequestUri?.AbsolutePath != "/api/v1/posts/root-1")
      {
        return Task.FromException<HttpResponseMessage>(new HttpRequestException(marker));
      }

      return Task.FromResult(new HttpResponseMessage(rootStatus)
      {
        Content = new StringContent(Unpublished, Encoding.UTF8, "application/json"),
        RequestMessage = request,
      });
    }
  }
}
