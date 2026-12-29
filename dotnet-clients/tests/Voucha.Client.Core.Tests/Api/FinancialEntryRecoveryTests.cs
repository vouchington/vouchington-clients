using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.PaymentCards;
using Voucha.Client.Core.PointValuations;
using Voucha.Client.Core.RewardsProgramStatuses;
using Voucha.Client.Core.SpendingCategories;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class FinancialEntryRecoveryTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task LostSpendingResponseAndIntentionalDuplicate()
  {
    using var handler = new Handler("spending-categories") { FailReload = true };
    using var http = Client(handler);
    using var model = new SpendingCategoriesViewModel(new ApiSpendingCategoriesService(new VouchaApiClient(http)));
    var option = new SpendingCategoryOptionRow(new("topic", "Groceries", "groceries"), UiLocalization.English);
    await CheckCreates(handler, () => model.RetryAsync(Token), () =>
    {
      model.CreateDraft.Amount = "3";
      return model.CreateAsync(option, Token);
    });
    await model.DeleteAsync(Assert.Single(model.Rows), Token);
    Assert.Empty(model.Rows);
    Assert.False(model.HasError);
  }

  [Fact]
  public async Task ChangedDraftAndReopeningEvenAnAlreadyLoadedListDiscardThePreviousKey()
  {
    using var handler = new Handler("spending-categories") { AlwaysLoseResponse = true };
    using var http = Client(handler);
    using var model = new SpendingCategoriesViewModel(new ApiSpendingCategoriesService(new VouchaApiClient(http)));
    var option = new SpendingCategoryOptionRow(new("topic", "Groceries", "groceries"), UiLocalization.English);
    await model.LoadAsync(Token);
    model.CreateDraft.Amount = "3";
    await model.CreateAsync(option, Token);
    model.CreateDraft.Note = "another entry";
    await model.CreateAsync(option, Token);
    await model.EnsureLoadedAsync(Token);
    await model.CreateAsync(option, Token);
    Assert.Equal(3, handler.Keys.Distinct().Count());
  }

  [Fact]
  public async Task LostCardResponseAndIntentionalDuplicate()
  {
    using var handler = new Handler("cards");
    using var http = Client(handler);
    using var model = new PaymentCardsViewModel(new ApiPaymentCardsService(new VouchaApiClient(http)));
    await CheckCreates(handler, () => model.RetryAsync(Token), () => model.CreateAsync(new PaymentCardTopic("topic", "Card", "card"), Token));
    await model.DeleteAsync(Assert.Single(model.Rows), Token);
    Assert.Empty(model.Rows);
    Assert.False(model.HasError);
  }

  [Fact]
  public async Task LostStatusResponseAndIntentionalDuplicate()
  {
    using var handler = new Handler("rewards-statuses") { FailReload = true };
    using var http = Client(handler);
    using var model = new RewardsProgramStatusesViewModel(new ApiRewardsProgramStatusesService(new VouchaApiClient(http)));
    var option = new RewardsProgramStatusOptionRow(new("topic", "Status", "status", "rewards_program_status"), UiLocalization.English);
    await CheckCreates(handler, () => model.RetryAsync(Token), () => model.CreateAsync(option, Token));
    await model.DeleteAsync(Assert.Single(model.Rows), Token);
    Assert.Empty(model.Rows);
    Assert.False(model.HasError);
  }

  [Fact]
  public async Task PointValuationDeletionOnlyCommitsOnNotFoundOrSuccess()
  {
    using var handler = new Handler("point-valuations") { DeleteStatus = HttpStatusCode.ServiceUnavailable };
    using var http = Client(handler);
    using var model = new PointValuationsViewModel(new ApiPointValuationsService(new VouchaApiClient(http)));
    await model.LoadAsync(Token);
    var row = model.Rows.First();
    await model.DeleteAsync(row, Token);
    Assert.Contains(model.Rows, value => value.Id == row.Id);
    Assert.True(model.HasError);
    handler.DeleteStatus = HttpStatusCode.NotFound;
    await model.DeleteAsync(row, Token);
    Assert.DoesNotContain(model.Rows, value => value.Id == row.Id);
    Assert.False(model.HasError);
  }

  private static async Task CheckCreates(Handler handler, Func<Task> retryList, Func<Task> add)
  {
    await add();
    await retryList();
    await add();
    Assert.Equal(2, handler.Keys.Count);
    Assert.Equal(handler.Keys[0], handler.Keys[1]);
    await add();
    Assert.Equal(3, handler.Keys.Count);
    Assert.NotEqual(handler.Keys[0], handler.Keys[2]);
  }

  private static HttpClient Client(Handler handler) => new(handler) { BaseAddress = new Uri("https://example.test") };

  private sealed class Handler(string fixture) : HttpMessageHandler
  {
    public bool FailReload { get; init; }
    public bool AlwaysLoseResponse { get; init; }
    public HttpStatusCode DeleteStatus { get; set; } = HttpStatusCode.NotFound;
    public List<Guid> Keys { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Delete) return Task.FromResult(new HttpResponseMessage(DeleteStatus));
      if (request.Method == HttpMethod.Get && FailReload)
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
      var suffix = Keys.Count == 0 ? "page-1" : "empty";
      if (request.Method == HttpMethod.Post)
      {
        Keys.Add(Guid.Parse(Assert.Single(request.Headers.GetValues("Idempotency-Key"))));
        if (AlwaysLoseResponse || Keys.Count == 1) throw new HttpRequestException("Response lost");
        suffix = "create.default";
      }
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(ApiFixtureLoader.LoadResponse($"native.{fixture}.{suffix}")),
      });
    }
  }
}
