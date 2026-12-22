namespace Voucha.Client.App;

internal readonly record struct CatalystGuiLaunchOptions(bool IsActive)
{
  internal const string RootShellArgument = "--ui-testing-root-shell-smoke";

  internal static CatalystGuiLaunchOptions FromArguments(IReadOnlyList<string> arguments)
  {
    ArgumentNullException.ThrowIfNull(arguments);
    return new(arguments.Contains(RootShellArgument));
  }
}
