using System.Net;
using System.Reflection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Storage;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.App.Support;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Images;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed partial class PostComposeLocalPreviewPageTests
{
  [Fact]
  public async Task UndecodableBytesDoNotBecomeRetainedThumbnail()
  {
    using var content = new MemoryStream([1, 2, 3]);
    var selection = await LocalImagePreview.ReadSelectedBytesAsync(content, TestContext.Current.CancellationToken);
    Assert.Null(selection.PreviewBytes);
    Assert.Equal([1, 2, 3], selection.Bytes);
  }

  [Fact]
  public async Task RemovingSelectionDuringFileLoadDoesNotShowUploadFailure()
  {
    var (page, viewModel, locale) = CreatePage(new HeldUploadService());
    using var localeScope = locale;
    var loadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var add = page.AddImagesAsync(
        () => Task.FromResult<IReadOnlyList<FileResult>?>([new FileResult("selected.png")]),
        async (_, cancellationToken) =>
        {
          loadStarted.TrySetResult();
          await Task.Delay(Timeout.Infinite, cancellationToken);
          throw new InvalidOperationException("Canceled file load unexpectedly completed.");
        });
    await loadStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
    typeof(PostComposePage).GetMethod("OnRemovePendingPreviewClicked", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(page, [null, EventArgs.Empty]);
    await add.WaitAsync(TestContext.Current.CancellationToken);

    Assert.Null(viewModel.ErrorMessage);
    Assert.Empty(viewModel.Images);
    Assert.Null(viewModel.PendingLocalPreviewBytes);
  }

  [Fact]
  public async Task CanceledFileOpenDisposesStreamReturnedAfterCancellation()
  {
    using var cancellation = new CancellationTokenSource();
    var returnedStream = new TrackingStream();
    var releaseOpen = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
    var load = ImageSelectionLoader.LoadAsync(
        new FileResult("selected.png", "image/png"), () => releaseOpen.Task, cancellation.Token);
    cancellation.Cancel();
    releaseOpen.TrySetResult(returnedStream);

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
    Assert.True(returnedStream.WasDisposed);
  }

  [Fact]
  public async Task MountedPageShowsSelectedBytesBeforeUploadUrlAndRemovesPendingSelection()
  {
    var uploads = new HeldUploadService();
    var (page, viewModel, locale) = CreatePage(uploads);
    using var _ = locale;
    using var content = new MemoryStream([1, 2, 3]);
    var upload = viewModel.UploadImageWithPreviewAsync(
        content, "image/png", content.Length, new byte[] { 1, 2, 3 }, false,
        cancellationToken: TestContext.Current.CancellationToken);
    try
    {
      await uploads.CreateStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
      Assert.True(page.FindByName<Grid>("PendingImagePreviewGrid").IsVisible);
      Assert.True(page.FindByName<Image>("PendingImagePreview").IsVisible);
      Assert.IsType<StreamImageSource>(page.FindByName<Image>("PendingImagePreview").Source);
      Assert.Empty(viewModel.Images);
      typeof(PostComposePage).GetMethod("OnRemovePendingPreviewClicked", BindingFlags.Instance | BindingFlags.NonPublic)!
          .Invoke(page, [page.FindByName<Button>("RemovePendingPreviewButton"), EventArgs.Empty]);
      Assert.False(page.FindByName<Grid>("PendingImagePreviewGrid").IsVisible);
    }
    finally
    {
      uploads.ReleaseCreate.TrySetResult(true);
      await upload;
    }
    Assert.False(await upload);
    Assert.Empty(viewModel.Images);

    Assert.True(viewModel.TryAddImageDraft(new PostComposeImageDraft("ready-image", 0, PreviewUnavailable: true)));
    Assert.Contains(page.GetVisualTreeDescendants().OfType<Label>(),
        label => label.Text == "Image uploaded. Preview unavailable." && label.IsVisible);
  }

  [Fact]
  public void ReturningToComposeShowsFallbackForTheRetainedUploadedAttachment()
  {
    var (page, viewModel, locale) = CreatePage();
    using var _ = locale;
    Assert.True(viewModel.TryAddImageDraft(new PostComposeImageDraft(
        "ready-image", 0, LocalPreviewBytes: new byte[] { 1, 2, 3 })));
    Assert.True(viewModel.TryAddImageDraft(new PostComposeImageDraft(
        "unfinished-image", 1, IsUploading: true, LocalPreviewBytes: new byte[] { 4, 5, 6 })));

    typeof(PostComposePage).GetMethod("OnDisappearing", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(page, null);

    var retained = Assert.Single(viewModel.Images);
    Assert.Equal("ready-image", retained.ImageId);
    Assert.True(retained.IsReady);
    Assert.True(retained.HasUploadedPreviewUnavailable);
    Assert.Contains(page.GetVisualTreeDescendants().OfType<Label>(),
        label => label.Text == "Image uploaded. Preview unavailable." && label.IsVisible);
    Assert.DoesNotContain(page.GetVisualTreeDescendants().OfType<Image>(), image =>
        image.IsVisible && image.Source is StreamImageSource);
  }

  [Theory]
  [InlineData("native.posts.create.cooldown", false)]
  [InlineData("native.posts.create.quota", true)]
  public async Task PublishedLimitShowsRetryAndOnlyOffersPlansForAnUpgradeableQuota(string fixture, bool upgrade)
  {
    using var handler = new RecordingHandler(ApiFixtureLoader.LoadResponse(fixture), HttpStatusCode.TooManyRequests);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var catalog = new RecordingHandler([
      new RecordedResponse("{}", HttpStatusCode.BadRequest),
      new RecordedResponse(ApiFixtureLoader.LoadResponse("native.memberships.plans.default")),
    ]);
    using var catalogHttp = new HttpClient(catalog) { BaseAddress = new Uri("https://api.test") };
    var (page, model, locale) = CreatePage(posts: new ApiPostsService(new VouchaApiClient(http)), client: new VouchaApiClient(catalogHttp));
    var navigation = new NavigationPage(page);
    using var controller = locale;
    using var composer = model;
    var error = page.FindByName<Label>("ComposeError");
    var plans = page.FindByName<Button>("ViewPlansButton");
    Assert.False(plans.IsVisible);
    model.Title = "Travel plans";
    model.Markdown = "Where should we go? #travel";
    model.TurnstileToken = "test-token";
    page.FindByName<Button>("PublishButton").SendClicked();

    var request = Assert.Single(handler.Requests);
    Assert.Equal(HttpMethod.Post, request.Method);
    Assert.Equal("/api/v1/posts", request.PathAndQuery);
    Assert.Contains("Travel plans", request.Body);
    Assert.False(string.IsNullOrWhiteSpace(handler.IdempotencyKey));
    Assert.True(error.IsVisible);
    Assert.StartsWith("You have reached the posting limit. You can try again ", error.Text);
    Assert.Equal(upgrade, plans.IsVisible);
    plans.SendClicked();
    if (upgrade)
    {
      Assert.Equal("/api/v1/memberships/plans", Assert.Single(catalog.Requests).PathAndQuery);
      Assert.Same(page, navigation.CurrentPage);
      var failure = page.FindByName<Label>("PlansFailure");
      Assert.True(failure.IsVisible);
      Assert.Equal("Unable to load membership plans.", failure.Text);
      Assert.True(plans.IsEnabled);
      Assert.True(model.TryAddImageDraft(new PostComposeImageDraft(
          "ready-image", 0, LocalPreviewBytes: new byte[] { 1, 2, 3 })));
      Assert.True(model.TryAddImageDraft(new PostComposeImageDraft(
          "pending-image", 1, IsUploading: true, LocalPreviewBytes: new byte[] { 4, 5, 6 })));
      plans.SendClicked();
      Assert.False(failure.IsVisible);
      Assert.Equal(2, catalog.Requests.Count);
      Assert.All(catalog.Requests, request =>
      {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/api/v1/memberships/plans", request.PathAndQuery);
      });
      var destination = navigation.CurrentPage;
      Assert.NotSame(page, destination);
      var labels = destination.GetVisualTreeDescendants().OfType<Label>().Select(label => label.Text).ToList();
      Assert.Contains("Free", labels);
      Assert.Contains("Plus", labels);
      Assert.Contains("Pro", labels);
      Assert.Contains("Contribution capacity: More", labels);
      // A headless NavigationPage does not dispatch the platform visibility callbacks.
      typeof(PostComposePage).GetMethod("OnDisappearing", BindingFlags.Instance | BindingFlags.NonPublic)!
          .Invoke(page, null);
      await navigation.PopAsync();
      typeof(PostComposePage).GetMethod("OnAppearing", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)!
          .Invoke(page, null);
      Assert.Collection(model.Images,
          ready => Assert.True(ready.IsReady && ready.LocalPreviewBytes is not null),
          pending => Assert.True(pending.IsUploading && pending.LocalPreviewBytes is not null));
      typeof(PostComposePage).GetMethod("OnDisappearing", BindingFlags.Instance | BindingFlags.NonPublic)!
          .Invoke(page, null);
      Assert.True(Assert.Single(model.Images).HasUploadedPreviewUnavailable);
    }
    else
    {
      Assert.Empty(catalog.Requests);
    }
    Assert.Same(page, navigation.CurrentPage);
    Assert.Single(handler.Requests);
    Assert.Equal("Travel plans", model.Title);
    Assert.True(error.IsVisible);
    Assert.Equal("Where should we go? #travel", model.Markdown);
    Assert.Empty(model.TurnstileToken);

    model.ResetDraft();
    Assert.False(error.IsVisible);
    Assert.False(plans.IsVisible);
  }

  private static (PostComposePage Page, PostComposeViewModel ViewModel, UiLocaleController Locale) CreatePage(
      IImageUploadService? uploads = null, IPostsService? posts = null, VouchaApiClient? client = null,
      ISessionStore? session = null)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var app = new Application();
    app.Resources = new ResourceDictionary
    {
      ["UiLocaleVersion"] = new UiLocaleVersion(locale),
      ["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English),
      ["native.swift.membership.plansLoadFailure"] = "Unable to load membership plans.",
      ["native.dotnet.settings.planFree"] = "Free",
      ["native.dotnet.settings.planPlus"] = "Plus",
      ["native.dotnet.settings.planPro"] = "Pro",
      ["Body"] = new Style(typeof(Label)),
      ["Metadata"] = new Style(typeof(Label)),
    };
    var viewModel = new PostComposeViewModel(
        posts ?? DispatchProxy.Create<IPostsService, UnusedService>(),
        new AppConfig(new Uri("https://api.test"), "site-key"),
        sessionStore: session, imageUploadService: uploads);
    var page = new PostComposePage(
        viewModel,
        DispatchProxy.Create<ITurnstileTokenProvider, UnusedService>(),
        client ?? new VouchaApiClient(new HttpClient { BaseAddress = new Uri("https://api.test") }),
        new EmailVerificationRecoveryCoordinator(
            DispatchProxy.Create<IEmailAddressService, UnusedService>(),
            UiLocalization.English,
            locale));
    return (page, viewModel, locale);
  }

  [Fact]
  public async Task PostLengthWarningUsesTheSameLimitsResponseAsImages()
  {
    var handler = new LimitsHandler();
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    var (page, model, locale) = CreatePage(posts: new ApiPostsService(client));
    using var controller = locale;
    using var composer = model;
    model.Markdown = "abc";
    await model.LoadImageLimitAsync(TestContext.Current.CancellationToken);

    Assert.Equal(4, model.ImageLimit);
    Assert.Equal(["/api/v1/content-limits"], handler.Paths);
    var warning = Assert.Single(page.GetVisualTreeDescendants().OfType<Label>(),
        label => label.Text == "Use 2 characters or fewer.");
    Assert.True(warning.IsVisible);
    model.Markdown = "ab";
    Assert.False(warning.IsVisible);
  }

  [Fact]
  public async Task CancelledCatalogCannotHideNewerComparisonNavigationFailure()
  {
    var deadline = TimeSpan.FromSeconds(5);
    var token = TestContext.Current.CancellationToken;
    using var publish = new RecordingHandler(ApiFixtureLoader.LoadResponse("native.posts.create.quota"), HttpStatusCode.TooManyRequests);
    using var http = new HttpClient(publish) { BaseAddress = new Uri("https://api.test") };
    using var catalog = new HeldFirstCatalog();
    using var catalogHttp = new HttpClient(catalog) { BaseAddress = new Uri("https://api.test") };
    var (page, model, locale) = CreatePage(posts: new ApiPostsService(new VouchaApiClient(http)), client: new VouchaApiClient(catalogHttp));
    using var controller = locale;
    using var composer = model;
    model.Title = "Travel plans";
    model.Markdown = "Where should we go? #travel";
    model.TurnstileToken = "test-token";
    page.FindByName<Button>("PublishButton").SendClicked();
    var navigations = 0;
    Task FailNavigation(Page destination)
    {
      navigations++;
      return Task.FromException(new InvalidOperationException("Navigation failed."));
    }

    var first = page.ComparePlansAsync(FailNavigation);
    Assert.False(page.FindByName<Button>("ViewPlansButton").IsEnabled);
    typeof(PostComposePage).GetMethod("OnDisappearing", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(page, null);
    await page.ComparePlansAsync(FailNavigation).WaitAsync(deadline, token);
    var failure = page.FindByName<Label>("PlansFailure");
    Assert.True(failure.IsVisible);
    Assert.Equal(1, navigations);
    catalog.Release.TrySetResult();
    await first.WaitAsync(deadline, token);
    Assert.True(failure.IsVisible);
    Assert.Equal(1, navigations);
    Assert.Equal("Travel plans", model.Title);
  }

  private sealed class HeldFirstCatalog : HttpMessageHandler
  {
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly TimeSpan ReleaseDeadline = TimeSpan.FromSeconds(10);
    private int calls;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (++calls == 1) await Release.Task.WaitAsync(ReleaseDeadline, TestContext.Current.CancellationToken);
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(ApiFixtureLoader.LoadResponse("native.memberships.plans.default")),
      };
    }
  }

  private sealed class LimitsHandler : HttpMessageHandler
  {
    public List<string> Paths { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Paths.Add(request.RequestUri!.PathAndQuery);
      return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
      {
        Content = new StringContent("""
            {"post_images_max":4,"post_markdown_max_length":2,"copyright_claimant_targets_max":5,
             "follower_distribution_recipients_max":100}
            """, System.Text.Encoding.UTF8, "application/json"),
      });
    }
  }

  private sealed class HeldUploadService : IImageUploadService
  {
    public TaskCompletionSource<bool> CreateStarted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> ReleaseCreate { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<ImageUploadUrlResponse> CreateUploadUrlAsync(
        CreateImageUploadUrlBody body, CancellationToken cancellationToken = default)
    {
      CreateStarted.TrySetResult(true);
      await ReleaseCreate.Task;
      return new ImageUploadUrlResponse(new ImageUploadUrl(
          "image-1", "https://upload.test/image-1", body.ContentType, DateTimeOffset.UtcNow));
    }

    public Task UploadAsync(ImageUploadUrl upload, Stream content, long contentLength,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<CompleteImageUploadResponse> CompleteAsync(
        string imageId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ImageUploadStateResponse> FetchUploadStateAsync(
        string imageId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
  }

  private sealed class TrackingStream : MemoryStream
  {
    public bool WasDisposed { get; private set; }

    public override ValueTask DisposeAsync()
    {
      WasDisposed = true;
      return base.DisposeAsync();
    }
  }

  public class UnusedService : DispatchProxy
  {
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        throw new InvalidOperationException($"Unexpected call: {targetMethod?.Name}");
  }

}
