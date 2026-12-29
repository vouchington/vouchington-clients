using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Search;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Search;

public sealed partial class OmnisearchViewModelTests
{
  [Fact]
  public async Task SearchShowsCurrentWordLimitUntilTheQueryIsCorrected()
  {
    var handler = new RecordingHandler([
        new RecordedResponse("""{"error":{"code":"NAME_SEARCH_TOO_LONG","limit":2}}""",
            System.Net.HttpStatusCode.UnprocessableEntity),
        new RecordedResponse(CombinedSearchJson),
    ]);
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("es"));
    using var model = new OmnisearchViewModel(client, localization: new UiLocalization(controller))
    {
      Query = "one two three",
    };

    await model.SearchAsync(TestContext.Current.CancellationToken);
    Assert.Equal("Usa 2 palabras como máximo.", model.ErrorMessage);
    model.Query = "typed";
    await model.SearchAsync(TestContext.Current.CancellationToken);
    Assert.Null(model.ErrorMessage);
    Assert.NotEmpty(model.Groups);
    Assert.Contains("q=typed", handler.PathAndQuery, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("NAME_SEARCH_TOO_LONG", "0")]
  [InlineData("NAME_SEARCH_TOO_LONG", "null")]
  [InlineData("OTHER", "2")]
  public async Task SearchKeepsGenericErrorForOtherFailures(string code, string limit)
  {
    var handler = new RecordingHandler($$"""{"code":"{{code}}","limit":{{limit}}}""",
        System.Net.HttpStatusCode.UnprocessableEntity);
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    using var model = new OmnisearchViewModel(client) { Query = "typed" };
    await model.SearchAsync(TestContext.Current.CancellationToken);
    Assert.Equal("Vouchington API request failed with HTTP 422.", model.ErrorMessage);
  }

  [Theory]
  [InlineData("en", "Topics")]
  [InlineData("es", "Temas")]
  [InlineData("fr", "Sujets")]
  [InlineData("pt", "Tópicos")]
  public async Task ProductionLocalizedConstructorPathSupportsEveryLocale(
      string locale,
      string expectedTitle)
  {
    var handler = new RecordingHandler(CombinedSearchJson);
    var client = new VouchaApiClient(
        new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    var controller = new UiLocaleController(new StubDeviceLanguageProvider(locale));
    using var viewModel = new OmnisearchViewModel(
        client,
        localization: new UiLocalization(controller),
        localeController: controller)
    {
      Query = "native",
    };

    await viewModel.SearchAsync(TestContext.Current.CancellationToken);

    Assert.Equal(expectedTitle, viewModel.Groups[0].Title);
  }

}
