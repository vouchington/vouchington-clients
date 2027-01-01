namespace Voucha.Client.Core.Settings;

public sealed partial class NotificationPreferencesViewModel
{
  private bool daysRefreshFailed;
  public bool DaysRefreshFailed { get => daysRefreshFailed; private set => SetProperty(ref daysRefreshFailed, value); }

  public async Task LoadAsync(CancellationToken cancellationToken = default)
  {
    var generation = ++loadGeneration;
    var fieldVersions = new Dictionary<string, long>(fieldGenerations);
    foreach (var field in mutations.Keys) fieldVersions[field] = -1;
    IsLoading = true;
    try
    {
      var response = await service.FetchEmailPreferencesAsync(cancellationToken).ConfigureAwait(true);
      if (generation != loadGeneration) return;
      Apply(response.EmailPreferences, fieldVersions);
      HasLoadedPreferences = true;
      await InitializeTimezoneAsync(fieldVersions.GetValueOrDefault("timezone"), cancellationToken).ConfigureAwait(true);
    }
    catch
    {
      if (generation == loadGeneration && DaysNeedRefresh && !cancellationToken.IsCancellationRequested)
        DaysRefreshFailed = true;
      throw;
    }
    finally
    {
      if (generation == loadGeneration) IsLoading = false;
    }
  }
}
