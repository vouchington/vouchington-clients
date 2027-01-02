using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed class PersonalEvalViewModel : ObservableObject, IDisposable
{
  private readonly VouchaApiClient client;
  private readonly ISessionStore sessions;
  private readonly (string? AccountId, long Epoch) member;
  private readonly SynchronizationContext? context = SynchronizationContext.Current;
  private readonly CancellationTokenSource lifetime = new();
  private readonly string? community;
  private readonly CursorPaginationState<PersonalEvalSuite, string> suites = new(row => row.Id);
  private readonly CursorPaginationState<PersonalEvalCase, string> cases = new(row => row.Id);
  private readonly HashSet<string> seenSuites = [];
  private readonly HashSet<string> seenCases = [];

  public PersonalEvalViewModel(VouchaApiClient client, ISessionStore sessions, string? community = null)
  {
    this.client = client ?? throw new ArgumentNullException(nameof(client));
    this.sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
    this.community = community;
    member = sessions.Current.MemberBinding;
    sessions.SessionChanged += SessionChanged;
  }

  public bool IsCurrent => !Ended && member.AccountId is not null && sessions.Current.MemberBinding == member;
  public bool Busy { get; private set; }
  public bool Ended { get; private set; }
  public string? Selected { get; private set; }
  public string? Queued { get; private set; }
  public PersonalEvalOptions? Options { get; private set; }
  public UiMessageKey? Notice { get; private set; }
  public UiMessageKey? Error { get; private set; }
  public IReadOnlyList<PersonalEvalSuite> Suites => suites.Items;
  public IReadOnlyList<PersonalEvalCase> Cases => cases.Items;
  public IReadOnlyList<PersonalEvalKey> Keys { get; private set; } = [];
  public bool MoreSuites => suites.HasLoadedPage && suites.HasMore;
  public bool MoreCases => cases.HasLoadedPage && cases.HasMore;

  private Task<T> SendAsync<T>(ApiRequest request) =>
      client.SendAsync<T>(request with { ExpectedSessionEpoch = member.Epoch }, lifetime.Token);

  public Task RefreshAsync(bool older = false) =>
      older && !MoreSuites ? Task.CompletedTask : PerformAsync(() => LoadAsync(older));

  private async Task LoadAsync(bool older)
  {
    if (!older) Clear();
    if (community is null)
    {
      var result = await SendAsync<PersonalEvalKeys>(VouchaApiEndpoints.MyEvalKeys()).ConfigureAwait(true);
      if (IsCurrent) Keys = result.Results;
      return;
    }
    if (suites.BeginNextPage() is not { } page) return;
    var options = await SendAsync<PersonalEvalOptions>(
        VouchaApiEndpoints.PersonalEvals(community, page.Cursor)).ConfigureAwait(true);
    if (!IsCurrent) return;
    Options = options;
    Keys = options.Keys;
    suites.Complete(page, options.Sets, options.NextCursor,
        !string.IsNullOrWhiteSpace(options.NextCursor) && seenSuites.Add(options.NextCursor));
  }

  public Task LoadCasesAsync(string id, bool older = false)
  {
    if (!Suites.Any(row => row.Id == id) || (older && (!MoreCases || Selected != id))) return Task.CompletedTask;
    return PerformAsync(async () =>
    {
      if (!older)
      {
        cases.Reset();
        seenCases.Clear();
      }
      if (cases.BeginNextPage() is not { } page) return;
      var result = await SendAsync<PersonalEvalCases>(
          VouchaApiEndpoints.PersonalEvalCases(id, page.Cursor)).ConfigureAwait(true);
      if (!IsCurrent) return;
      Selected = id;
      var cursor = result.PageInfo.EndCursor;
      cases.Complete(page, result.Results, cursor,
          result.PageInfo.HasNextPage && !string.IsNullOrWhiteSpace(cursor) && seenCases.Add(cursor));
    });
  }

  public Task SaveAsync(string provider, string key) =>
      Options is null || community is null || key is not { Length: >= 12 and <= 512 } ? Task.CompletedTask :
      PerformAsync(() => SendAsync<PersonalEvalSavedKey>(VouchaApiEndpoints.SaveEvalKey(community, provider, key)),
          UiMessageKey.ExtractedCommunitiesPersonalEvalsSaved);

  public Task RemoveAsync(string id) => !Keys.Any(row => row.Id == id) ? Task.CompletedTask :
      PerformAsync(async () =>
      {
        var result = await SendAsync<PersonalEvalRemovedKey>(VouchaApiEndpoints.RemoveEvalKey(id)).ConfigureAwait(true);
        if (!result.Removed) throw new InvalidOperationException();
      }, UiMessageKey.ExtractedCommunitiesPersonalEvalsRemoved);

  public Task RunAsync(string setId, string keyId)
  {
    if (community is null || !Keys.Any(key => key.Id == keyId &&
        Suites.Any(set => set.Id == setId && key.Supports(set)))) return Task.CompletedTask;
    return PerformAsync(async () =>
    {
      var result = await SendAsync<PersonalEvalAdmission>(
          VouchaApiEndpoints.RunPersonalEval(community, setId, keyId)).ConfigureAwait(true);
      if (IsCurrent) Queued = result.Id;
    }, UiMessageKey.ExtractedCommunitiesPersonalEvalsQueued);
  }

  public Task CreateAsync(string rule, string sample, bool matches, string? action) =>
      community is null || Options is null || string.IsNullOrWhiteSpace(rule) || rule.Length > 10000 ||
      string.IsNullOrWhiteSpace(sample) || sample.Length > 10000 || action is null || !CommunityRuleActions.IsSelectable(action)
          ? Task.CompletedTask
          : PerformAsync(() => SendAsync<PersonalEvalAdmission>(
              VouchaApiEndpoints.CreateEvalSuite(community, rule, sample, matches, action)),
              UiMessageKey.ExtractedCommunitiesPersonalEvalsCreated);

  private async Task PerformAsync(Func<Task> operation, UiMessageKey? success = null)
  {
    if (Busy || !IsCurrent) return;
    Busy = true;
    if (success is not null) (Notice, Queued) = (null, null);
    Error = null;
    OnPropertyChanged(nameof(Busy));
    try
    {
      await operation().ConfigureAwait(true);
      if (!IsCurrent || success is null) return;
      Notice = success;
      await LoadAsync(false).ConfigureAwait(true);
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or IOException)
    {
      if (!IsCurrent) return;
      if (success is not null && Notice is null && ex is VouchaApiException api &&
          Refusal(api, success == UiMessageKey.ExtractedCommunitiesPersonalEvalsSaved) is { } refusal)
      {
        Error = refusal;
        return;
      }
      Clear();
      Error = success is not null && Notice is null ? UiMessageKey.ExtractedCommunitiesPersonalEvalsFailed :
          community is null ? UiMessageKey.ExtractedCommunitiesPersonalEvalsRetryKeys :
          UiMessageKey.ExtractedCommunitiesPersonalEvalsRefreshFailed;
    }
    finally
    {
      Busy = false;
      OnPropertyChanged(nameof(Busy));
    }
  }

  private static UiMessageKey? Refusal(VouchaApiException error, bool saving) =>
      (int?)error.StatusCode switch
      {
        400 when error.ErrorCode == "EVAL_CASES_RULE_ACTION_CHANGED" => UiMessageKey.EvalsCasesRuleActionChanged,
        400 when saving => UiMessageKey.NativePersonalEvalsKeyRejected,
        400 or 409 or 422 => UiMessageKey.ExtractedCommunitiesPersonalEvalsFailed,
        429 => UiMessageKey.SharedRateLimitRetryLater,
        503 => UiMessageKey.ExtractedCommunitiesPersonalEvalsUnavailable,
        _ => null,
      };

  private void Clear()
  {
    Options = null;
    Selected = null;
    Keys = [];
    suites.Reset();
    cases.Reset();
    seenCases.Clear();
    seenSuites.Clear();
  }

  private void SessionChanged(object? sender, SessionChangedEventArgs args)
  {
    if (args.Snapshot.MemberBinding == member) return;
    if (context is null || SynchronizationContext.Current == context) Dispose();
    else context.Post(_ => Dispose(), null);
  }

  public void Dispose()
  {
    if (Ended) return;
    Ended = true;
    sessions.SessionChanged -= SessionChanged;
    lifetime.Cancel();
    lifetime.Dispose();
    Clear();
    Queued = null;
    Notice = Error = null;
    OnPropertyChanged(nameof(Ended));
  }
}
