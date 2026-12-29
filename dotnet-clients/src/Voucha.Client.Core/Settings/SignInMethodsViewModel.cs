using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Settings;

public sealed partial class SignInMethodsViewModel : ObservableObject, IDisposable
{
  private readonly VouchaApiClient client;
  private readonly ISessionStore sessions;
  private readonly (string? AccountId, long Epoch) member;
  private readonly SynchronizationContext? context = SynchronizationContext.Current;
  private readonly CursorPaginationState<SignInMethod, string> page = new(row => row.Id);
  private readonly CancellationTokenSource lifetime = new();
  private bool busy;
  private volatile bool disposed;
  private UiMessageKey? status;
  private bool loadFailed;

  public SignInMethodsViewModel(VouchaApiClient client, ISessionStore sessions, bool passkeys,
      PasskeyRegistrationRecovery? recovery = null)
  {
    this.client = client ?? throw new ArgumentNullException(nameof(client));
    this.sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
    member = sessions.Current.MemberBinding;
    Passkeys = passkeys;
    if (passkeys && recovery is not null && member.AccountId is { } accountId)
    {
      this.recovery = recovery;
      recoveryKey = PasskeyRegistrationRecovery.Key(client.ApiOrigin, accountId);
      try { checkRequired = recovery.Pending(recoveryKey) is not null; }
      catch (Exception error) when (IsStorageFailure(error)) { CheckFailed(); }
    }
    sessions.SessionChanged += SessionChanged;
  }

  public bool Passkeys { get; }
  public bool CanAct => !busy && IsCurrent();
  public bool IsBusy => busy;
  public IReadOnlyList<SignInMethod> Methods => page.Items;
  public bool CanLoadMore => page.HasMore && page.HasLoadedPage && !loadFailed;
  public bool IsEmpty => page.HasLoadedPage && Methods.Count == 0 && !page.HasMore;
  public bool LoadFailed => loadFailed;
  public UiMessageKey? Status
  {
    get => status;
    private set
    {
      ShowPasskeyLimit = false;
      SetProperty(ref status, value);
    }
  }

  private bool IsCurrent() => !disposed && member.AccountId is not null && sessions.Current.MemberBinding == member;

  public async Task LoadMoreAsync()
  {
    if (!CanAct) return;
    CursorPageRequest? request = null;
    SetBusy(true);
    loadFailed = false;
    Status = null;
    try
    {
      if (await CheckRegistrationAsync().ConfigureAwait(true) || !IsCurrent()) return;
      request = page.BeginNextPage();
      if (request is null) return;
      while (IsCurrent())
      {
        var endpoint = VouchaApiEndpoints.SignInMethods(Passkeys, request.Cursor) with
        {
          ExpectedSessionEpoch = member.Epoch,
        };
        var result = await client.SendAsync<SignInMethodPage>(endpoint, lifetime.Token).ConfigureAwait(true);
        if (!IsCurrent()) return;
        page.Complete(request, result.Results, result.PageInfo.EndCursor, result.PageInfo.HasMorePages);
        if (page.ContinueThroughEmptyPage() is not { } next) break;
        request = next;
      }
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or IOException)
    {
      if (IsCurrent() && request is not null) loadFailed = page.Cancel(request);
    }
    finally
    {
      SetBusy(false);
    }
  }

  private void SetBusy(bool value)
  {
    busy = value;
    OnPropertyChanged(nameof(CanAct));
    OnPropertyChanged(nameof(CanAddPasskey));
    OnPropertyChanged(nameof(IsBusy));
    OnPropertyChanged(nameof(Methods));
    OnPropertyChanged(nameof(CanLoadMore));
    OnPropertyChanged(nameof(IsEmpty));
    OnPropertyChanged(nameof(LoadFailed));
  }

  private void SessionChanged(object? sender, SessionChangedEventArgs args)
  {
    if (args.Snapshot.MemberBinding == member) return;
    if (context is null || SynchronizationContext.Current == context) Dispose();
    else context.Post(_ => Dispose(), null);
  }

  public void Dispose()
  {
    if (disposed) return;
    disposed = true;
    unusedRegistration = null;
    sessions.SessionChanged -= SessionChanged;
    lifetime.Cancel();
    lifetime.Dispose();
    ClearSetup();
    page.Reset();
    Status = null;
    loadFailed = false;
    SetBusy(false);
  }
}
