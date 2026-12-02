using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Theory]
  [InlineData("images.test", null, false, false, false, "placement", true)]
  [InlineData("replacement-images.test", "in_review", false, false, true, "placement", true)]
  [InlineData("images.test", "in_review", true, false, false, "placement", false)]
  [InlineData("images.test", "rejected", true, false, false, "placement", false)]
  [InlineData("images.test", null, false, true, false, "placement", false)]
  [InlineData("images.test", null, false, false, false, null, false)]
  [InlineData("images.test", null, false, false, false, "", true)]
  public async Task RootPlacementsRespectContentVisibility(
      string imageHost, string? status, bool staff, bool deleted, bool anonymous, string? placementId, bool visible)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in new[] { "Body", "Eyebrow", "Headline", "Metadata" })
      app.Resources[key] = new Style(typeof(Label));
    app.Resources["native.dotnet.residual.image"] = "Image";
    var config = new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri($"https://{imageHost}"));
    app.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(config, 96);
    app.Resources["PostPlacementImageSource960"] = new PlacementImageSourceConverter(config, 960);
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(new UiLocaleController(new StubDeviceLanguageProvider("en")));
    var root = Post("root", null) with
    {
      ClearanceStatus = status, DeletedAt = deleted ? DateTimeOffset.UnixEpoch : null, IsAnonymous = anonymous,
      Images = placementId is null ? null : [new PostImagePlacement("image", placementId, 3, 0, "A caption")],
    };
    var service = new ThreadService(new PostResponse(root), Response([]), Response([]));
    var session = staff ? new SessionSnapshot(new User("staff", "staff", Roles: ["moderator"])) : SessionSnapshot.Anonymous;
    var binding = new PostDetailPageBinding(new CommentThreadViewModel(service, root.Id), new SessionStore(session));
    var page = new PostDetailPage { BindingContext = binding };
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    var images = page.GetVisualTreeDescendants().OfType<Image>().Where(image => image.AutomationId == "post-placement-image").ToArray();
    if (!visible)
    {
      Assert.Empty(images);
      return;
    }

    var image = Assert.Single(images);
    var fallback = Assert.Single(page.GetVisualTreeDescendants().OfType<Label>(),
        label => label.AutomationId == "post-placement-fallback");
    if (placementId == "")
    {
      Assert.Null(image.Source);
      Assert.False(image.IsVisible);
      Assert.True(fallback.IsVisible);
      Assert.Equal("Image", fallback.Text);
    }
    else
    {
      Assert.Equal(new Uri($"https://{imageHost}/images/placements/placement/3/image?w=960"),
          Assert.IsType<UriImageSource>(image.Source).Uri);
      Assert.False(fallback.IsVisible);
      Assert.Equal("Image", SemanticProperties.GetDescription(image));
    }

    Assert.Contains(page.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "A caption");
  }
}
