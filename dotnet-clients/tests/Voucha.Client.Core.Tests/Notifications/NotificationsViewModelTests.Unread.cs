using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Notifications;
using Xunit;

namespace Voucha.Client.Core.Tests.Notifications;

public sealed partial class NotificationsViewModelTests
{
  [Fact]
  public async Task ReadReceiptsWinAgainstOlderPollsAndClearAtZero()
  {
    var token = TestContext.Current.CancellationToken;
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
    var service = new RecordingNotificationsService(Page(["n1", "n2"], false))
    {
      Receipt = new NotificationCount(2, false, 5000000002),
    };
    using var model = new NotificationsViewModel(service);
    await model.LoadAsync(token);
    await model.MarkReadAsync("n1", token);
    Assert.Equal(new UiCappedCount(2, false), model.UnreadBadge);

    var ticks = 0;
    await model.PollUnreadAsync(stop.Token, async (duration, _) =>
    {
      Assert.Equal(TimeSpan.FromSeconds(31), duration);
      if (++ticks == 1)
      {
        Assert.Equal(new UiCappedCount(2, false), model.UnreadBadge);
        service.Receipt = new NotificationCount(0, false, 5000000003);
        await model.MarkAllReadAsync(token);
        return;
      }

      Assert.Null(model.UnreadBadge);
      stop.Cancel();
      throw new OperationCanceledException(stop.Token);
    });
    Assert.Equal(2, ticks);
  }
}
