using Voucha.Client.Core.Api;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed class MembershipPlanLoaderTests
{
  private static readonly TimeSpan CompletionDeadline = TimeSpan.FromSeconds(5);
  private static MembershipPlansResponse Plans => new([], new MembershipBenefitCatalog(1, []));

  [Fact]
  public async Task AFailedReadOrMissingCatalogAllowsAnExplicitRetry()
  {
    var calls = 0;
    var loader = new MembershipPlanLoader(_ => ++calls switch
    {
      1 => throw new HttpRequestException(),
      2 => Task.FromResult(new MembershipPlansResponse([])),
      _ => Task.FromResult(Plans),
    });
    Assert.Null(await loader.LoadAsync());
    Assert.True(loader.Failed);
    Assert.False(loader.IsLoading);
    Assert.Null(await loader.LoadAsync());
    Assert.True(loader.Failed);
    Assert.Equal(1, (await loader.LoadAsync())?.Version);
    Assert.False(loader.Failed);
    Assert.Equal(3, calls);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task CancellationStopsPresentationEvenIfTheTransportIgnoresIt(bool fail)
  {
    var first = new TaskCompletionSource<MembershipPlansResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var next = new TaskCompletionSource<MembershipPlansResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var tokens = new List<CancellationToken>();
    var loader = new MembershipPlanLoader(token =>
    {
      tokens.Add(token);
      return tokens.Count == 1 ? first.Task : next.Task;
    });

    var pending = loader.LoadAsync();
    Assert.True(loader.IsLoading);
    Assert.Null(await loader.LoadAsync().WaitAsync(CompletionDeadline, TestContext.Current.CancellationToken));
    Assert.Single(tokens);
    loader.Cancel();
    Assert.True(tokens[0].IsCancellationRequested);
    Assert.False(loader.IsLoading);
    var retry = loader.LoadAsync();
    if (fail) first.SetException(new HttpRequestException());
    else first.SetResult(Plans);
    Assert.Null(await pending.WaitAsync(CompletionDeadline, TestContext.Current.CancellationToken));
    Assert.True(loader.IsLoading);
    Assert.False(loader.Failed);
    Assert.False(tokens[1].IsCancellationRequested);
    var response = Plans;
    next.SetResult(response);
    Assert.Same(response.BenefitCatalog, await retry);
    Assert.False(loader.IsLoading);
    Assert.False(loader.Failed);
  }

  [Fact]
  public async Task LateSuccessCannotHideTheRetryFailure()
  {
    var held = new TaskCompletionSource<MembershipPlansResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var calls = 0;
    var loader = new MembershipPlanLoader(_ => ++calls == 1 ? held.Task : throw new HttpRequestException());
    var old = loader.LoadAsync();
    loader.Cancel();
    Assert.Null(await loader.LoadAsync());
    held.SetResult(Plans);
    Assert.Null(await old);
    Assert.True(loader.Failed);
    loader.Cancel();
    Assert.False(loader.Failed);
  }

  [Fact]
  public async Task ATransportThatHonorsCancellationDoesNotShowAnError()
  {
    var loader = new MembershipPlanLoader(async token =>
    {
      var response = new TaskCompletionSource<MembershipPlansResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
      using var registration = token.Register(() => response.TrySetCanceled(token));
      return await response.Task;
    });
    var pending = loader.LoadAsync();
    loader.Cancel();
    Assert.Null(await pending.WaitAsync(CompletionDeadline, TestContext.Current.CancellationToken));
    Assert.False(loader.IsLoading);
    Assert.False(loader.Failed);
  }
}
