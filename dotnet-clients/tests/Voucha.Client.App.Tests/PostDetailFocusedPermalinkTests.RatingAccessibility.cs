using System.Text.Json;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Fact]
  public void StarNamesFollowTheirOwnTopicAndTheCurrentSelectionAcrossLocaleChanges()
  {
    PrepareCollapseResources();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var localization = UiCopy.PushLocalization(new UiLocalization(locale));
    using var version = new UiLocaleVersion(locale);
    Application.Current!.Resources["UiLocaleVersion"] = version;
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!.Post;
    var session = new SessionStore(new(new User(post.CreatedById!, "author")));
    using var http = new HttpClient(new RecordingHandler([])) { BaseAddress = new Uri("https://api.test") };
    var editor = new ReviewRatingEditor(new ReviewRatingEdits(post, session, new VouchaApiClient(http)));
    var ratings = post.ReviewTopicRatings!;
    Button[] Buttons() => editor.GetVisualTreeDescendants().OfType<Button>().ToArray();

    void CheckRow(int index, int selected, string rating, string suffix)
    {
      var buttons = Buttons();
      for (var score = 1; score <= 5; score++)
      {
        var expected = $"{ratings[index].Topic.Name} · {rating} {score}" + (score == selected ? suffix : string.Empty);
        Assert.Equal(expected, SemanticProperties.GetDescription(buttons[index * 5 + score - 1]));
      }
    }

    CheckRow(0, 4, "Rating:", ", selected");
    CheckRow(1, ratings[1].Rating, "Rating:", ", selected");
    Buttons()[4].SendClicked();
    CheckRow(0, 5, "Rating:", ", selected");
    CheckRow(1, ratings[1].Rating, "Rating:", ", selected");
    locale.ApplySavedLocale("fr");
    CheckRow(0, 5, "Note :", ", sélectionné");
    CheckRow(1, ratings[1].Rating, "Note :", ", sélectionné");
  }
}
