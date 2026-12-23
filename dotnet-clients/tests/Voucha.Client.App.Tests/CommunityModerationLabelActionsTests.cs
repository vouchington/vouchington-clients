using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityModerationLabelActionsTests
{
  [Fact]
  public async Task LoadedReportLabelsPopulatePickerAndSelectionDrivesOpaqueActionIds()
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-moderation-target");
    var report = JsonSerializer.Deserialize<CommunityPendingReportsResponse>(
        Fixture("native.community.pending-reports.paginated"), VouchaApiJson.Options)!.Reports[0];
    var selected = Assert.Single(picker.ItemsSource.Cast<CommunityModerationRow>(), row => row.Id == report.Id);
    Assert.Equal(report.TargetLabel, selected.Title);
    Assert.Equal(nameof(CommunityModerationRow.Title), Assert.IsType<Binding>(picker.ItemDisplayBinding).Path);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Entry>(page), entry =>
        entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesPostId) ||
        entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesUserId));
    picker.SelectedItem = selected;
    var resolve = Assert.Single(VisualTreeElements.Descendants<Button>(page), button =>
        button.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesResolveReport));
    Assert.True(resolve.IsEnabled);
    resolve.SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.MutatedPath is not null);
    Assert.Equal($"/api/v1/communities/test-community/reports/{report.Id}", handler.MutatedPath);
    Assert.Equal("reviewed", JsonDocument.Parse(handler.MutatedBody!).RootElement.GetProperty("status").GetString());
  }

  [Theory]
  [InlineData("Warn", 0)]
  [InlineData("ReviewPost", 1)]
  public async Task ReasonIsSentUpToTheServerLimitAndKeptUnsentPastIt(string action, int postStatusIndex)
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-moderation-target");
    var status = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-post-review-status");
    var reason = Assert.Single(VisualTreeElements.Descendants<Entry>(page),
        element => element.AutomationId == "community-moderation-reason");
    var count = Assert.Single(VisualTreeElements.Descendants<Label>(page),
        element => element.AutomationId == "community-moderation-reason-count");
    var label = UiLocalization.English.Localize(action == "Warn"
        ? UiMessageKey.NativeDotnetCsharpCommunitiesWarn
        : UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost);
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), element => element.Text == label);
    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>().First(row => row.UserId is not null);
    status.SelectedIndex = postStatusIndex;

    reason.Text = new string('a', 1001);
    Assert.False(button.IsEnabled);
    Assert.True(count.IsVisible);
    Assert.Equal("1001 characters", count.Text);
    Assert.Equal(1001, reason.Text.Length);

    reason.Text = new string('a', 1000);
    Assert.True(button.IsEnabled);
    Assert.False(count.IsVisible);
    button.SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.MutatedPath is not null);
    var body = JsonDocument.Parse(handler.MutatedBody!).RootElement;
    Assert.Equal(reason.Text, body.GetProperty("reason").GetString());
  }

  [Fact]
  public async Task ApprovingIsNotHeldBackByAReasonItDoesNotSend()
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-moderation-target");
    var reason = Assert.Single(VisualTreeElements.Descendants<Entry>(page),
        element => element.AutomationId == "community-moderation-reason");
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), element =>
        element.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost));
    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>().First(row => row.PostId is not null);

    reason.Text = new string('a', 1001);
    Assert.True(button.IsEnabled);
  }

  private static async Task<CommunityModerationPage> LoadModerationPageAsync(CommunityDetailViewModel model)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new CommunityModerationPage(model, new Session(), new ServiceCollection().BuildServiceProvider());
    await model.LoadSurfaceAsync("test-community", CommunityDetailSurfaceSection.Moderation,
        TestContext.Current.CancellationToken);
    return page;
  }

  private static string Fixture(string id)
  {
    using var manifest = JsonDocument.Parse(File.ReadAllText(ContractPaths.ApiFixture("manifest.json")));
    var file = manifest.RootElement.GetProperty("fixtures").EnumerateArray()
        .Single(entry => entry.GetProperty("id").GetString() == id).GetProperty("bodyFile").GetString()!;
    return File.ReadAllText(ContractPaths.ApiFixture(file));
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; } = new(new User("moderator-1", "moderator", Roles: ["administrator"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private sealed class FixtureHandler : HttpMessageHandler
  {
    public string? MutatedPath { get; private set; }
    public string? MutatedBody { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var path = request.RequestUri!.AbsolutePath;
      if (request.Method == HttpMethod.Patch || request.Method == HttpMethod.Post)
      {
        MutatedBody = await request.Content!.ReadAsStringAsync(cancellationToken);
        MutatedPath = path;
        return new HttpResponseMessage(HttpStatusCode.NoContent);
      }
      var fixture = path.Split('/').Last() switch
      {
        "test-community" => "web.communities.show.default",
        "members" => "web.communities.members.default",
        "posts" => "web.communities.posts.default",
        "counts" => "web.communities.list-items.counts.default",
        "moderator-stats" => "web.communities.moderator-stats.default",
        "moderation-queue" => "web.communities.moderation-queue.default",
        "pending" => "native.community.pending-reports.paginated",
        _ => throw new InvalidOperationException($"Unexpected request {path}"),
      };
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(Fixture(fixture), Encoding.UTF8, "application/json"),
        RequestMessage = request,
      };
    }
  }
}
