using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Search;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Search;

public sealed partial class OmnisearchViewModelTests
{
  [Fact]
  public async Task CombinedSearchOpensThePersonSourceTopicAndPublicList()
  {
    var handler = new RecordingHandler(ApiFixtureLoader.LoadResponse("native.search.combined"));
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    var viewer = AuthenticatedViewerProvider();
    using var model = new OmnisearchViewModel(client, viewerProvider: viewer) { Query = "typed" };

    await model.SearchAsync(TestContext.Current.CancellationToken);

    Assert.True(model.CanSearchPeople);
    Assert.Equal(["People", "Sources", "Lists"], model.Groups.Select(group => group.Title));
    var rows = model.Groups.SelectMany(group => group.Rows).ToArray();
    Assert.Equal(["typed_ada", "Typed News", "Typed lists"], rows.Select(row => row.Title));
    Assert.Equal(["/user/typed_ada", "/source/typed-news", "/list/70000000-0000-7000-8000-000000001102"],
        rows.Select(row => row.NativePath?.Value));
    Assert.All(rows, row => Assert.True(row.CanOpen));
    Assert.DoesNotContain("group=", handler.PathAndQuery!, StringComparison.Ordinal);

    viewer.SetViewer(NavigationViewer.Anonymous);
    model.OnUiLocaleChanged();
    Assert.False(model.CanSearchPeople);
    Assert.DoesNotContain(model.Groups, group => group.Title == "People");
    await model.SearchGroupAsync(CombinedSearchGroup.People, TestContext.Current.CancellationToken);
    Assert.Single(handler.Requests);
    await model.SearchAsync(TestContext.Current.CancellationToken);
    Assert.Equal(["Sources", "Lists"], model.Groups.Select(group => group.Title));
    Assert.All(model.Groups.SelectMany(group => group.Rows),
        row => Assert.True(NativeDeepLinkResolver.Resolve(row.NativePath!.Value.Value, NavigationViewer.Anonymous).CanNavigate));
  }

  [Theory]
  [InlineData(CombinedSearchGroup.People, "people")]
  [InlineData(CombinedSearchGroup.Sources, "sources")]
  [InlineData(CombinedSearchGroup.Lists, "lists")]
  public async Task SingleGroupFailureRemainsAnErrorAfterLocaleChanges(CombinedSearchGroup group, string parameter)
  {
    var handler = new RecordingHandler([
        new RecordedResponse(ApiFixtureLoader.LoadResponse("native.search.combined")),
        new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
    ]);
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    using var model = new OmnisearchViewModel(client, viewerProvider: AuthenticatedViewerProvider()) { Query = "typed" };

    await model.SearchAsync(TestContext.Current.CancellationToken);
    await model.SearchGroupAsync(group, TestContext.Current.CancellationToken);
    model.OnUiLocaleChanged();

    Assert.Contains($"group={parameter}", handler.PathAndQuery!, StringComparison.Ordinal);
    Assert.True(model.HasError);
    Assert.Empty(model.Groups);
  }
}
