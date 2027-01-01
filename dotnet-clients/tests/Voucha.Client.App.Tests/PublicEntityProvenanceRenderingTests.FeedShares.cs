using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public async Task FeedCardsRenderLiteralNotesUnderTheSharerAndHideThemWhenReused()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    Application.Current!.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri("https://images.test")), 96);
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var handler = new RecordingHandler("""
        {
          "results":[
            {"id":"share","entity_id":"item","delivery_type":"share","shared_by_id":"user","note":"<b>hello</b>"},
            {"id":"direct","entity_id":"item","delivery_type":"direct"}
          ],
          "users":{"user":{"id":"user","username":"ada"}},
          "posts":{"item":{"id":"item","post_type":"review","title":"Post","created_by_id":"author"}},
          "communities":{},
          "rss_feed_items":{"item":{"id":"item","data":{"title":"Article"}}},
          "page_info":{"has_next_page":false}
        }
        """);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var posts = new PostsListViewModel(new ApiPostsService(client));
    var postsPage = new PostsPage(posts, new AnonymousSessionStore(), null!, Recovery(locale));
    await posts.LoadFeedAsync(cancellationToken: TestContext.Current.CancellationToken);
    AssertShareTemplate(postsPage, posts.Items);

    using var news = new NewsFeedsViewModel(new ApiNewsFeedService(client));
    var newsPage = new NewsFeedsPage(news, new AnonymousSessionStore(), null!, Recovery(locale));
    await news.LoadAsync(TestContext.Current.CancellationToken);
    AssertShareTemplate(newsPage, news.Items);
  }

  private static void AssertShareTemplate<T>(Page page, IReadOnlyList<T> items)
  {
    var collection = Assert.Single(VisualTreeElements.Descendants<CollectionView>(page), view => view.ItemsSource is IReadOnlyList<T>);
    var card = Assert.IsAssignableFrom<View>(collection.ItemTemplate.CreateContent());
    card.BindingContext = items[0];
    var labels = VisualTreeElements.Descendants<Label>(card).Where(label => label.IsVisible).ToArray();
    var index = Array.FindIndex(labels, label => label.Text == "Shared by ada");
    Assert.True(index >= 0);
    var note = labels[index + 1];
    Assert.Equal("<b>hello</b>", note.Text);
    Assert.Equal(TextType.Text, note.TextType);
    card.BindingContext = items[1];
    Assert.False(note.IsVisible);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Label>(card), label => label.IsVisible && label.Text == "Shared by ada");
  }
}
