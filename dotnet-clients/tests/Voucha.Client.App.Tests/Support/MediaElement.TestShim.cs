using Microsoft.Maui.Controls;

[assembly: XmlnsDefinition("http://schemas.microsoft.com/dotnet/2022/maui/toolkit", "CommunityToolkit.Maui.Views")]

namespace CommunityToolkit.Maui.Views
{
  // Keep the production page lifecycle and XAML subscriptions. Only the native decoder is simulated.
  public sealed class MediaElement : View, IDisposable
  {
    public event EventHandler? StateChanged;
    public event EventHandler? MediaOpened;
    public event EventHandler? MediaFailed;
    public event EventHandler? MediaEnded;
    public event EventHandler? PositionChanged;
    public bool ShouldAutoPlay { get; set; }
    public bool ShouldShowPlaybackControls { get; set; }
    public bool ShouldKeepScreenOn { get; set; }
    public Uri? Source { get; set; }
    public string? MetadataTitle { get; set; }
    public string? MetadataArtist { get; set; }
    public string? MetadataArtworkUrl { get; set; }
    public double Speed { get; set; }
    public TimeSpan Duration => TimeSpan.FromMinutes(2);
    public TimeSpan Position { get; private set; }
    public string CurrentState { get; private set; } = "None";

    public void Publish(string state)
    {
      CurrentState = state;
      StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Open() => MediaOpened?.Invoke(this, EventArgs.Empty);
    public void Fail() => MediaFailed?.Invoke(this, EventArgs.Empty);
    public void End() => MediaEnded?.Invoke(this, EventArgs.Empty);
    public void Pause() => Publish("Paused");
    public void Stop() => Publish("Stopped");
    public void Play() { }
    public void Dispose() { }

    public Task SeekTo(TimeSpan position)
    {
      Position = position;
      PositionChanged?.Invoke(this, EventArgs.Empty);
      return Task.CompletedTask;
    }
  }

  public static class MediaSource
  {
    public static Uri FromUri(Uri uri) => uri;
  }
}

namespace Voucha.Client.App.Controls
{
  public sealed class ProviderEmbedWebView : View
  {
    public void Load(Uri uri) { }
    public void Unload() { }
  }
}
