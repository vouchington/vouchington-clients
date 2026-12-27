using System.Net;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Fediverse;
using Voucha.Client.Core.ReferralLinks;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ExperienceReferralLinksViewTests
{
  [Fact]
  public async Task ExperienceShowsAndOpensThePrioritizedLink()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var handler = new Handler(ApiFixtureLoader.LoadResponse("web.referral-links.prioritized.default"));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.experience-referral"), VouchaApiJson.Options)!.Post;
    var browser = new Browser();
    using var model = new ReferralLinksViewModel(new ApiReferralLinksService(new(http)));
    var view = new ExperienceReferralLinksView(model, browser, post.ExperienceReferralProgramId!);
    await view.LoadAsync(TestContext.Current.CancellationToken);

    Assert.True(view.IsVisible);
    Assert.Equal("/api/v1/topics/referral-program-1/prioritized-referral-links", handler.PathAndQuery);
    var link = Assert.Single(view.Children.OfType<Button>());
    Assert.Equal("My test card link", link.Text);
    Assert.Contains(view.Children.OfType<Label>(), label => label.Text == "Priority group 1");
    ((IButtonController)link).SendClicked();
    Assert.Equal(new Uri("https://example.com/apply/test-card"), browser.Opened);
    view.Close();
    Assert.False(view.IsVisible);
    Assert.Empty(view.Children);
  }

  [Theory]
  [InlineData("https://example.com/apply/test-card", "unrelated-program")]
  [InlineData("http://example.com/apply/test-card")]
  [InlineData("file:///etc/hosts")]
  [InlineData("javascript:alert(1)")]
  [InlineData("https://ignored@example.com")]
  public async Task UnrelatedProgramsAndInvalidUrlsRemainHidden(string target, string program = "referral-program-1")
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var json = ApiFixtureLoader.LoadResponse("web.referral-links.prioritized.default")
        .Replace("https://example.com/apply/test-card", target, StringComparison.Ordinal);
    using var handler = new Handler(json);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ReferralLinksViewModel(new ApiReferralLinksService(new(http)));
    var view = new ExperienceReferralLinksView(model, new Browser(), program);
    await view.LoadAsync(TestContext.Current.CancellationToken);
    Assert.False(view.IsVisible);
    Assert.Empty(view.Children);
    view.Close();
  }

  private sealed class Browser : INativeExternalBrowser
  {
    public Uri? Opened { get; private set; }
    public Task<bool> OpenAsync(Uri uri, CancellationToken cancellationToken = default)
    {
      Opened = uri;
      return Task.FromResult(true);
    }
  }

  private sealed class Handler(string response) : HttpMessageHandler
  {
    public string? PathAndQuery { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      PathAndQuery = request.RequestUri!.PathAndQuery;
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) });
    }
  }
}
