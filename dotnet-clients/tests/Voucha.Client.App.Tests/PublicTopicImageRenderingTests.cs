using System.Reflection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed partial class PublicTopicImageRenderingTests
{
  [Theory]
  [InlineData("experiences", "/topic/visible/experiences")]
  [InlineData("reviews", "/topic/visible/reviews")]
  [InlineData("posts", "/topic/visible/posts")]
  [InlineData("news", "/topic/visible/news")]
  [InlineData("latest", "/topic/visible/latest")]
  [InlineData("referral-links", "/topic/visible/referral-links")]
  [InlineData("../settings", null)]
  [InlineData(null, null)]
  public async Task TopicOpenButtonCarriesOnlyKnownDefaultSections(string? section, string? expected)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var locale = InstallPageResources();
    var topic = TopicWithPlacement("topic-id", "Test", null) with { Slug = "visible", DefaultSubpage = section };
    var service = Service([topic]);
    using var model = new TopicsViewModel(service);
    var config = new AppConfig(new Uri("https://api.test"));
    var api = new VouchaApiClient(new HttpClient { BaseAddress = config.ApiBaseUrl });
    var page = new TopicsPage(model, new AnonymousSessionStore(), null!, service, null!, api,
        Recovery(locale), null!, UiLocalization.English, locale, config);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var collection = VisualTreeElements.Descendants<CollectionView>(page).Single();
    var template = Assert.IsType<Border>(collection.ItemTemplate.CreateContent());
    template.BindingContext = Assert.Single(Assert.IsType<TopicsPageBinding>(page.BindingContext).Items);
    var open = VisualTreeElements.Descendants<Button>(template).Single(button => button.AutomationId == "topic-open");
    var row = Assert.IsType<TopicPageRow>(open.CommandParameter);
    Assert.Equal(expected, row.DefaultPath?.Value);
    if (section is "posts" or "reviews")
    {
      var scope = Assert.IsType<FetchPostsRequest>(row.DefaultPostScope(true));
      Assert.Equal(section == "posts" ? topic.Id : null, scope.Topics);
      Assert.Equal(section == "reviews" ? topic.Id : null, scope.ReviewTopic);
      Assert.Equal("following_new", scope.Sort);
      Assert.Equal("new", row.DefaultPostScope(false)?.Sort);
    }
    else Assert.Null(row.DefaultPostScope(true));
  }

  [Theory]
  [InlineData("https://images.test")]
  [InlineData("https://replacement-images.test")]
  public async Task TopicsRouteUsesPlacementDescriptorAndKeepsTitleWhenImageIsAbsent(string imageHost)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var locale = InstallPageResources();
    var withImage = TopicWithPlacement("topic-image", "Visible topic", new TopicImagePlacement("image-7", "placement-4", 3));
    var withoutImage = TopicWithPlacement("topic-plain", "Text-only topic", null, "legacy-image-id");
    var service = Service([withImage, withoutImage]);
    using var model = new TopicsViewModel(service);
    var config = new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri(imageHost));
    var api = new VouchaApiClient(new HttpClient { BaseAddress = config.ApiBaseUrl });
    var page = new TopicsPage(model, new AnonymousSessionStore(), null!, service, null!, api,
        Recovery(locale), null!, UiLocalization.English, locale, config);

    await model.LoadAsync(TestContext.Current.CancellationToken);

    var collection = VisualTreeElements.Descendants<CollectionView>(page).Single();
    var binding = Assert.IsType<TopicsPageBinding>(page.BindingContext);
    var template = Assert.IsType<Border>(collection.ItemTemplate.CreateContent());
    var image = Assert.Single(VisualTreeElements.Descendants<Image>(template));
    var name = Assert.Single(VisualTreeElements.Descendants<Label>(template), label => label.AutomationId == "topic-name");

    var imageRow = Assert.Single(binding.Items, row => row.Id == withImage.Id);
    template.BindingContext = imageRow;
    Assert.True(image.IsVisible);
    Assert.Equal(new Uri($"{imageHost}/images/placements/placement-4/3/image-7?w=96"),
        Assert.IsType<UriImageSource>(image.Source).Uri);
    Assert.Equal(withImage.Name, name.Text);
    Assert.Equal(withImage.Name, SemanticProperties.GetDescription(image));

    var textRow = Assert.Single(binding.Items, row => row.Id == withoutImage.Id);
    template.BindingContext = textRow;
    Assert.False(image.IsVisible);
    Assert.Null(image.Source);
    Assert.Equal(withoutImage.Name, name.Text);
  }

  [Theory]
  [InlineData("https://images.test")]
  [InlineData("https://replacement-images.test")]
  public async Task TopicDetailPageRendersPlacementAndClearsItWhenReusedWithoutValidPlacement(string imageHost)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var locale = InstallPageResources();
    var config = new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri(imageHost));
    var withImage = TopicWithPlacement("topic-image", "Visible topic", new TopicImagePlacement("image-7", "placement-4", 3));
    var service = Service([withImage]);
    using var model = new TopicDetailViewModel(service);
    await model.LoadAsync(withImage.Id, TestContext.Current.CancellationToken);
    var page = DetailPage(model, withImage.Id, config, locale);

    var image = page.FindByName<Image>("TopicLogoImage");
    var title = Assert.Single(VisualTreeElements.Descendants<Label>(page), label => label.Text == withImage.Name);
    Assert.True(image.IsVisible);
    Assert.Equal(144, image.WidthRequest);
    Assert.Equal(144, image.HeightRequest);
    Assert.Equal(new Uri($"{imageHost}/images/placements/placement-4/3/image-7?w=320"),
        Assert.IsType<UriImageSource>(image.Source).Uri);
    Assert.Equal(withImage.Name, title.Text);

    var withoutImage = TopicWithPlacement("topic-plain", "Text-only topic", null) with { LogoImageId = "legacy-image-id" };
    ((TopicServiceProxy)service).Topics = [withoutImage];
    await model.LoadAsync(withoutImage.Id, TestContext.Current.CancellationToken);
    Assert.False(image.IsVisible);
    Assert.Null(image.Source);
    Assert.Equal(withoutImage.Name, title.Text);

    ((TopicServiceProxy)service).Topics = [TopicWithPlacement(
        "topic-invalid", "Invalid placement", new TopicImagePlacement("image-9", "", 1), "legacy-image-id")];
    await model.LoadAsync("topic-invalid", TestContext.Current.CancellationToken);
    Assert.False(image.IsVisible);
    Assert.Null(image.Source);
    Assert.Equal("Invalid placement", title.Text);
  }

  private static TopicDetailPage DetailPage(
      TopicDetailViewModel model,
      string topicId,
      AppConfig config,
      IUiLocaleController locale) =>
      new(model, new AnonymousSessionStore(), topicId, Recovery(locale), config);

  private static IUiLocaleController InstallPageResources(Application? application = null)
  {
    var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var app = application ?? new Application();
    foreach (var key in new[] { "Body", "Eyebrow", "Headline", "Metadata" })
      app.Resources[key] = new Style(typeof(Label));
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(locale);
    return locale;
  }

  private static EmailVerificationRecoveryCoordinator Recovery(IUiLocaleController locale) =>
      new(DispatchProxy.Create<IEmailAddressService, PublicEntityProvenanceRenderingTests.UnusedService>(),
          UiLocalization.English, locale);

  private static Topic TopicWithPlacement(
      string id,
      string name,
      TopicImagePlacement? placement,
      string? legacyImageId = null) =>
      new(id, name, id, "topic", LogoImageId: legacyImageId, LogoImagePlacement: placement);

  private static ITopicsService Service(IReadOnlyList<Topic> topics)
  {
    var service = DispatchProxy.Create<ITopicsService, TopicServiceProxy>();
    ((TopicServiceProxy)service).Topics = topics;
    return service;
  }

  public class TopicServiceProxy : DispatchProxy
  {
    public IReadOnlyList<Topic> Topics { get; set; } = [];
    public List<string?> RequestedTopicIds { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
      if (targetMethod?.Name == nameof(ITopicsService.SearchAsync))
      {
        var topics = Topics.ToDictionary(topic => topic.Id, StringComparer.Ordinal);
        var references = Topics.Select(topic => new EntityReference(
            "topic", topic.Id, topic.Id, topic.Name, topic.Slug, topic.TopicType, null, null, null, null, null));
        return Task.FromResult(new TopicSearchResponse(
            references.ToArray(), new PageInfo(null, false, null), topics,
            new Dictionary<string, object>(StringComparer.Ordinal)));
      }
      if (targetMethod?.Name == nameof(ITopicsService.FetchTopicAsync))
      {
        var topicId = args?[0] as string;
        RequestedTopicIds.Add(topicId);
        var topic = Topics.Single(candidate => candidate.Id == topicId);
        return Task.FromResult(new TopicResponse(topic));
      }
      if (targetMethod?.ReturnType == typeof(Task)) return Task.CompletedTask;
      throw new NotSupportedException($"Unexpected topic service call: {targetMethod?.Name}");
    }
  }

}
