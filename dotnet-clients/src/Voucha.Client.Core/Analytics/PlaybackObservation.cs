namespace Voucha.Client.Core.Analytics;

/// <summary>One observation per loaded source. Only the player can confirm playback.</summary>
public sealed class PlaybackObservation
{
  private Action? report;

  internal PlaybackObservation(Action report) => this.report = report;

  public void StateChanged(string state)
  {
    if (state == "Playing") Interlocked.Exchange(ref report, null)?.Invoke();
    else if (state == "Failed") Cancel();
  }

  public void Cancel() => Interlocked.Exchange(ref report, null);
}
