using System.Net;
using System.Reflection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityModmailReplyTests
{
  [Fact]
  public async Task ReopeningAResolvedThreadInTheInboxAllowsSendingTheRetainedDraft()
  {
    SetUpPage();
    var session = new SessionStore();
    var service = DispatchProxy.Create<ICommunitiesService, ReplyService>();
    var replies = (ReplyService)(object)service;
    using var model = new CommunityDetailViewModel(service, session);
    var page = new CommunityModmailPage(model, session) { Slug = "builders" };
    await model.LoadSurfaceAsync("builders", CommunityDetailSurfaceSection.Modmail, TestContext.Current.CancellationToken);
    var fields = VisualTreeElements.Descendants<Entry>(page);
    fields.Single(entry => entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesConversationId)).Text = "thread";
    var text = fields.Single(entry => entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesMessage));
    var send = ButtonFor(page, UiMessageKey.NativeDotnetCsharpCommunitiesSend);
    text.Text = "Hello";
    replies.Resolved = true;
    send.SendClicked();
    Assert.False(send.IsEnabled);

    VisualTreeElements.Descendants<Picker>(page).Single().SelectedIndex = 2;
    ButtonFor(page, UiMessageKey.NativeDotnetCsharpCommunitiesUpdate).SendClicked();
    Assert.False(replies.Resolved);
    Assert.True(send.IsEnabled);
    send.SendClicked();
    Assert.Equal(2, replies.Sends);
    Assert.Equal(string.Empty, text.Text);
  }

  [Fact]
  public async Task FailedInboxRefreshAfterConfirmedSendRetriesOnlyTheInbox()
  {
    SetUpPage();
    var session = new SessionStore();
    var service = DispatchProxy.Create<ICommunitiesService, ReplyService>();
    var replies = (ReplyService)(object)service;
    using var model = new CommunityDetailViewModel(service, session);
    var page = new CommunityModmailPage(model, session) { Slug = "builders" };
    await model.LoadSurfaceAsync("builders", CommunityDetailSurfaceSection.Modmail, TestContext.Current.CancellationToken);
    var fields = VisualTreeElements.Descendants<Entry>(page);
    fields.Single(entry => entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesConversationId)).Text = "thread";
    var text = fields.Single(entry => entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesMessage));
    text.Text = "Hello";
    replies.FailInbox = true;
    ButtonFor(page, UiMessageKey.NativeDotnetCsharpCommunitiesSend).SendClicked();
    var retry = ButtonFor(page, UiMessageKey.NativeCommonRetry);
    Assert.True(retry.IsVisible);
    Assert.Equal(string.Empty, text.Text);

    replies.FailInbox = false;
    retry.SendClicked();
    Assert.False(retry.IsVisible);
    Assert.Equal(3, replies.InboxReads);
    Assert.Equal([true], replies.Reads);
    Assert.Equal(1, replies.Sends);
  }

  [Theory]
  [InlineData(true, false)]
  [InlineData(false, false)]
  [InlineData(false, true)]
  public async Task RecreatedPageBlocksAnotherReplyUntilTheOriginalSendFinishes(bool accepted, bool resolved)
  {
    SetUpPage();
    var session = new SessionStore();
    var service = DispatchProxy.Create<ICommunitiesService, ReplyService>();
    var replies = (ReplyService)(object)service;
    async Task<CommunityModmailPage> OpenAsync(CommunityDetailViewModel model, string id)
    {
      var page = new CommunityModmailPage(model, session) { Slug = "builders", InitialModmailThreadId = id };
      await model.LoadModmailThreadSurfaceAsync("builders", id, TestContext.Current.CancellationToken);
      VisualTreeElements.Descendants<Entry>(page)
          .Single(entry => entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesMessage)).Text = "Hello";
      return page;
    }
    using var firstModel = new CommunityDetailViewModel(service, session);
    var first = await OpenAsync(firstModel, "thread");
    replies.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
    ButtonFor(first, UiMessageKey.NativeDotnetCsharpCommunitiesSend).SendClicked();
    using var otherModel = new CommunityDetailViewModel(service, session);
    var other = await OpenAsync(otherModel, "other");
    Assert.True(ButtonFor(other, UiMessageKey.NativeDotnetCsharpCommunitiesSend).IsEnabled);
    replies.Resolved = resolved;
    using var returnedModel = new CommunityDetailViewModel(service, session);
    var returned = await OpenAsync(returnedModel, "thread");
    var send = ButtonFor(returned, UiMessageKey.NativeDotnetResidualPending);
    Assert.False(send.IsEnabled);
    send.SendClicked();
    Assert.Equal(1, replies.Sends);

    if (accepted) replies.Pending.SetResult();
    else if (resolved) replies.Pending.SetException(new VouchaApiException(HttpStatusCode.Conflict, "{}"));
    else replies.Pending.SetException(new HttpRequestException());
    await PageTestWait.WaitUntilAsync(() => send.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesSend));
    Assert.Equal(!resolved, send.IsEnabled);
    Assert.Same(send, ButtonFor(returned, UiMessageKey.NativeDotnetCsharpCommunitiesSend));
    Assert.Equal(1, replies.Sends);
  }

  [Fact]
  public async Task ReloadDuringSendClearsTheConfirmedDraftAndRetriesOnlyThePrimaryRead()
  {
    SetUpPage();
    var session = new SessionStore();
    var service = DispatchProxy.Create<ICommunitiesService, ReplyService>();
    var replies = (ReplyService)(object)service;
    using var model = new CommunityDetailViewModel(service, session);
    var page = new CommunityModmailPage(model, session) { Slug = "builders", InitialModmailThreadId = "thread" };
    Task OpenThread() => model.LoadModmailThreadSurfaceAsync("builders", "thread", TestContext.Current.CancellationToken);
    await OpenThread();
    var text = VisualTreeElements.Descendants<Entry>(page)
        .Single(entry => entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesMessage));
    text.Text = "Hello";
    replies.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var send = ButtonFor(page, UiMessageKey.NativeDotnetCsharpCommunitiesSend);
    send.SendClicked();
    Assert.False(send.IsEnabled);
    Assert.Same(send, ButtonFor(page, UiMessageKey.NativeDotnetResidualPending));
    await OpenThread();
    Assert.False(send.IsEnabled);
    send.SendClicked();
    Assert.Equal(1, replies.Sends);
    replies.FailRead = true;
    replies.Pending.SetResult();
    await PageTestWait.WaitUntilAsync(() => text.Text == string.Empty && send.IsEnabled);
    Assert.Same(send, ButtonFor(page, UiMessageKey.NativeDotnetCsharpCommunitiesSend));
    Assert.Equal([false, false, true], replies.Reads);
    var retry = ButtonFor(page, UiMessageKey.NativeCommonRetry);
    Assert.True(retry.IsVisible);

    replies.FailRead = false;
    retry.SendClicked();
    Assert.Equal([false, false, true, true], replies.Reads);
    Assert.Equal("message", Assert.Single(model.Moderation).Id);
    Assert.Equal(1, replies.Sends);
  }

  private static void SetUpPage()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task RetryReadsLatestMessagesAndOnlyConfirmedSendsClearText(bool resolved)
  {
    SetUpPage();
    var session = new SessionStore();
    var service = DispatchProxy.Create<ICommunitiesService, ReplyService>();
    var replies = (ReplyService)(object)service;
    using var model = new CommunityDetailViewModel(service, session);
    var page = new CommunityModmailPage(model, session) { Slug = "builders", InitialModmailThreadId = "thread" };
    await model.LoadModmailThreadSurfaceAsync("builders", "thread", TestContext.Current.CancellationToken);
    var text = VisualTreeElements.Descendants<Entry>(page)
        .Single(entry => entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesMessage));
    var send = ButtonFor(page, UiMessageKey.NativeDotnetCsharpCommunitiesSend);
    var retry = ButtonFor(page, UiMessageKey.NativeCommonRetry);
    text.Text = "Hello";
    replies.Resolved = resolved;
    replies.FailRead = true;

    send.SendClicked();

    Assert.Equal(resolved ? "Hello" : string.Empty, text.Text);
    Assert.Equal(!resolved, send.IsEnabled);
    Assert.True(retry.IsVisible);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page),
        label => label.IsVisible && label.Text == "Could not load the latest messages.");
    replies.FailRead = false;
    retry.SendClicked();
    Assert.False(retry.IsVisible);
    Assert.Equal("message", Assert.Single(model.Moderation).Id);
    Assert.Equal(1, replies.Sends);
    Assert.Equal([false, true, true], replies.Reads);
  }

  private static Button ButtonFor(CommunityModmailPage page, UiMessageKey key) =>
      VisualTreeElements.Descendants<Button>(page).Single(button => button.Text == UiLocalization.English.Localize(key));

  private sealed class SessionStore : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; } = new(new User("user-1", "viewer", Roles: ["user"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  public class ReplyService : CommunityServiceProxy
  {
    public TaskCompletionSource? Pending { get; set; }
    private async Task<CommunityModmailMessage> ConfirmAsync(CommunityModmailMessage message)
    {
      if (Pending is not null) await Pending.Task;
      return message;
    }

    public bool Resolved { get; set; }
    public bool FailRead { get; set; }
    public bool FailInbox { get; set; }
    public int InboxReads { get; private set; }
    public int Sends { get; private set; }
    public List<bool> Reads { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
      var now = DateTimeOffset.UnixEpoch;
      var message = new CommunityModmailMessage("message", "thread", "Hello", "user-1", "viewer", now);
      CommunityModmailThread Thread() => new("thread", "modmail", "", "builders", "user-1",
          null, null, Resolved ? now : null, null, "user-1", now, now);
      switch (targetMethod?.Name)
      {
        case nameof(ICommunitiesService.FetchModmailAsync):
          InboxReads++;
          if (FailInbox) return Task.FromException<CommunityModmailThreadListResponse>(new TaskCanceledException());
          return Task.FromResult(new CommunityModmailThreadListResponse([], new PageInfo(null, false, null)));
        case nameof(ICommunitiesService.UpdateModmailThreadAsync):
          Resolved = ((UpdateCommunityModmailThreadRequest)args![2]!).Resolved ?? Resolved;
          return Task.FromResult(Thread());
        case nameof(ICommunitiesService.FetchModmailThreadAsync):
          return Task.FromResult(Thread());
        case nameof(ICommunitiesService.FetchModmailMessagesAsync):
          Reads.Add((bool)args![2]!);
          if (FailRead) return Task.FromException<CommunityModmailMessageListResponse>(new TaskCanceledException());
          return Task.FromResult(new CommunityModmailMessageListResponse(Sends == 0 || Pending?.Task.IsCompleted == false ? [] : [message], new PageInfo(null, false, null)));
        case nameof(ICommunitiesService.SendModmailMessageAsync):
          Sends++;
          if (Resolved) return Task.FromException<CommunityModmailMessage>(new VouchaApiException(HttpStatusCode.Conflict, "{}"));
          return ConfirmAsync(message);
        default:
          return base.Invoke(targetMethod, args);
      }
    }
  }
}
