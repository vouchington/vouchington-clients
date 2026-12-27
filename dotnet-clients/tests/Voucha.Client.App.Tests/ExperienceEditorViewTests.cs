using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Controls;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ExperienceEditorViewTests
{
  [Fact]
  public async Task MemberFieldsRenderAndAreClearedForPendingAccess()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var handler = new RecordingHandler([
        new(ApiFixtureLoader.LoadResponse("native.my.experience-subjects")),
        new(ApiFixtureLoader.LoadResponse("native.my.financial-profile.self")),
        new(ApiFixtureLoader.LoadResponse("native.my.financial-profile.member")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new PostComposeViewModel(new ApiPostsService(client),
        new AppConfig(http.BaseAddress, "site-key", true), sessionStore: new ConfirmationSessionStore(), experienceClient: client)
    {
      PostType = PostComposeTypes.Experience,
      ExperienceTemplateKey = "credit_card",
    };
    await model.LoadExperienceAsync(TestContext.Current.CancellationToken);
    var editor = new ExperienceEditorView(model);
    Picker PickerFor(string key) => editor.Children.OfType<Picker>().Single(p => p.AutomationId == $"experience-{key}");
    Assert.Equal(3, PickerFor("subject").Items.Count);
    await model.ChooseSubjectAsync(1, TestContext.Current.CancellationToken);
    Assert.Equal(1, PickerFor("subject").SelectedIndex);
    Assert.Equal(3, PickerFor("credit_score_range").SelectedIndex);
    Assert.False(PickerFor("currency").IsEnabled);
    var box = Assert.Single(editor.Children.OfType<CheckBox>());
    box.IsChecked = true;
    Assert.True(model.SaveProfile);
    await model.ChooseSubjectAsync(2, TestContext.Current.CancellationToken);
    Assert.Empty(editor.Children.OfType<CheckBox>());
    Assert.True(PickerFor("currency").IsEnabled);
    Assert.Equal(0, PickerFor("credit_score_range").SelectedIndex);
    Assert.Equal(3, handler.Requests.Count);
    model.ExperienceTemplateKey = "";
    var outcome = Assert.Single(editor.Children.OfType<Entry>());
    outcome.Text = "Worked";
    Assert.Equal("Worked", model.Fields.Get("outcome_text"));
    Assert.DoesNotContain(editor.Children, view => view is Editor);
  }

  [Fact]
  public async Task TopicContinuationKeepsTheSearchAndOffersTheNextCard()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var fixture = ApiFixtureLoader.LoadResponse("native.topics.search.experience");
    var first = JsonNode.Parse(fixture)!;
    first["page_info"] = new JsonObject { ["end_cursor"] = "more", ["has_next_page"] = true };
    using var handler = new RecordingHandler([
        new(first.ToJsonString()),
        new(fixture.Replace("000000005614", "000000005615", StringComparison.Ordinal)
            .Replace("Fixture Rewards Card", "Next card", StringComparison.Ordinal)),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new PostComposeViewModel(new ApiPostsService(client),
        new AppConfig(http.BaseAddress, "site-key", true), sessionStore: new ConfirmationSessionStore(), experienceClient: client)
    {
      PostType = PostComposeTypes.Experience,
      ExperienceTemplateKey = "credit_card",
    };
    var editor = new ExperienceEditorView(model);
    await model.SearchExperienceTopicsAsync("card", TestContext.Current.CancellationToken);
    var more = Assert.Single(editor.Children.OfType<Button>(), button => button.AutomationId == "experience-topics-more");
    ((IButtonController)more).SendClicked();
    Assert.Equal("/api/v1/topics?after=more&q=card", handler.PathAndQuery);
    Assert.Equal("card", Assert.Single(editor.Children.OfType<SearchBar>()).Text);
    Assert.DoesNotContain(editor.Children.OfType<Button>(), button => button.AutomationId == "experience-topics-more");
    Assert.Contains(editor.Children.OfType<Button>(), button => button.Text == "Fixture Rewards Card");
    var next = Assert.Single(editor.Children.OfType<Button>(), button => button.Text == "Next card");
    ((IButtonController)next).SendClicked();
    Assert.Equal("Next card", Assert.Single(model.Fields.Topics).Name);
  }

  [Fact]
  public async Task ApprovedCardControlAppearsOnlyForAnEligibleOutcome()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var handler = new RecordingHandler([
        new(ApiFixtureLoader.LoadResponse("native.my.experience-subjects")),
        new(ApiFixtureLoader.LoadResponse("native.my.financial-profile.self")),
        new(ApiFixtureLoader.LoadResponse("native.topics.search.experience")),
        new(ApiFixtureLoader.LoadResponse("native.posts.experience.create")),
        new("{}", System.Net.HttpStatusCode.Forbidden),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new PostComposeViewModel(new ApiPostsService(client),
        new AppConfig(http.BaseAddress, "site-key", true), sessionStore: new ConfirmationSessionStore(), experienceClient: client)
    {
      PostType = PostComposeTypes.Experience,
      ExperienceTemplateKey = "credit_card",
      Title = "Card application",
      Markdown = "The application was approved.",
    };
    await model.LoadExperienceAsync(TestContext.Current.CancellationToken);
    var editor = new ExperienceEditorView(model);
    await model.SearchExperienceTopicsAsync("card", TestContext.Current.CancellationToken);
    var card = Assert.Single(editor.Children.OfType<Button>(), button => button.Text == "Fixture Rewards Card");
    ((IButtonController)card).SendClicked();
    Picker PickerFor(string key) => editor.Children.OfType<Picker>().Single(p => p.AutomationId == $"experience-{key}");
    PickerFor("attempt").SelectedIndex = 0;
    PickerFor("result").SelectedIndex = 0;
    Assert.Equal(2, editor.Children.OfType<CheckBox>().Count());
    editor.Children.OfType<CheckBox>().Last().IsChecked = true;
    Assert.True(model.SaveApproval);
    PickerFor("result").SelectedIndex = 1;
    Assert.Single(editor.Children.OfType<CheckBox>());
    PickerFor("result").SelectedIndex = 0;
    var approval = editor.Children.OfType<CheckBox>().Last();
    Assert.False(approval.IsChecked);
    approval.IsChecked = true;
    Assert.True(await model.PublishAsync(TestContext.Current.CancellationToken));
    Assert.False(editor.IsEnabled);
    Assert.True(model.HasError);
    Assert.True(model.HasPublished);
  }
}
