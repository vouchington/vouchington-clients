using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Images;
using Voucha.Client.Core.LandingPages;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public void PostAndProfileCardsRenderFirstPlacementAndRespectViewerState()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    Application.Current!.Resources["native.dotnet.residual.image"] = "Image";
    Application.Current.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri("https://images.test")), 96);
    using var locale = new Voucha.Client.Core.Localization.UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var posts = new PostsListViewModel(Proxy<IPostsService>());
    using var profile = new ProfileViewModel(Proxy<ISettingsService>(), Proxy<ILandingPagesService>(),
        Proxy<IPostsService>(), Proxy<IImageUploadService>(), new AppConfig(new Uri("https://api.test")));
    var post = new Post("post", "discussion", "Title", null, null, ClearanceStatus: "in_review")
    {
      Images = [new("image", "placement", 3, 0, "Caption"), new("second", "other", 1, 1, "")],
    };
    var row = PostRows.From(post, null, null, null);
    foreach (var page in new Page[] { new PostsPage(posts, new AnonymousSessionStore(), null!, Recovery(locale)), new ProfilePage { BindingContext = profile } })
    {
      var collection = Assert.Single(VisualTreeElements.Descendants<CollectionView>(page), view => view.ItemsSource is IReadOnlyList<PostRow>);
      var card = Assert.IsAssignableFrom<View>(collection.ItemTemplate.CreateContent());
      card.BindingContext = row;
      var image = Assert.Single(VisualTreeElements.Descendants<Image>(card), image => image.AutomationId == "post-card-placement-image");
      Assert.True(image.IsVisible);
      Assert.Equal(new Uri("https://images.test/images/placements/placement/3/image?w=96"), Assert.IsType<UriImageSource>(image.Source).Uri);
      Assert.Equal("Image", SemanticProperties.GetDescription(image));
      card.BindingContext = row with { IsStaffViewer = true };
      Assert.False(image.IsVisible);
      card.BindingContext = PostRows.From(post with { ClearanceStatus = "rejected" }, null, null, null);
      Assert.False(image.IsVisible);
      card.BindingContext = PostRows.From(post with { DeletedAt = DateTimeOffset.UnixEpoch }, null, null, null);
      Assert.False(image.IsVisible);
      card.BindingContext = PostRows.From(post with { PlaceholderState = "deleted" }, null, null, null);
      Assert.False(image.IsVisible);
      card.BindingContext = PostRows.From(post with { Images = null }, null, null, null);
      Assert.False(image.IsVisible);
    }
  }
}
