using Microsoft.Maui.Controls;
using Voucha.Client.App;

namespace Voucha.Client.App.Tests;

internal sealed class ShellTestApplication : Application, IDisposable
{
  public AppShell Root { get; } = new();
  protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState) => new(Root);

  public void Dispose()
  {
    foreach (var window in Windows) window.Page = null;
  }
}
