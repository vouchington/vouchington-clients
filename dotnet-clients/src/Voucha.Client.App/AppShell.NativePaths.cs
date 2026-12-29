using Voucha.Client.Core.Navigation;

namespace Voucha.Client.App;

public sealed partial class AppShell
{
  public Task OpenNativePathAsync(NativeRoutePath targetPath) => OpenEncodedNativePathAsync(targetPath.Value);

  public Task OpenNativePathAsync(string targetPath)
  {
    if (string.IsNullOrWhiteSpace(targetPath)) return Task.CompletedTask;
    var target = targetPath.Trim();
    // Unix interprets a leading slash as an absolute file URI. Server paths are app routes.
    if (target.StartsWith("//", StringComparison.Ordinal) || target.Contains('\\')) return Task.CompletedTask;
    if (target.StartsWith('/')) return OpenEscapedNativePathAsync(target[1..]);
    if (Uri.TryCreate(target, UriKind.Absolute, out var absoluteUrl))
    {
      return absoluteUrl.Scheme == "voucha" ? HandleAppLinkAsync(absoluteUrl) : Task.CompletedTask;
    }

    return OpenEscapedNativePathAsync(target);
  }

  private Task OpenEncodedNativePathAsync(string targetPath) =>
      OpenNativeUriAsync(targetPath.Trim().TrimStart('/'));

  private Task OpenEscapedNativePathAsync(string normalizedTarget)
  {
    if (string.IsNullOrEmpty(normalizedTarget)) return Task.CompletedTask;
    var queryStart = normalizedTarget.IndexOf('?', StringComparison.Ordinal);
    var normalizedPath = queryStart >= 0 ? normalizedTarget[..queryStart] : normalizedTarget;
    var query = queryStart >= 0 ? normalizedTarget[queryStart..] : string.Empty;
    var escapedPath = string.Join(
        '/',
        normalizedPath.Split('/', StringSplitOptions.None).Select(Uri.EscapeDataString));
    return OpenNativeUriAsync($"{escapedPath}{query}");
  }

  private Task OpenNativeUriAsync(string target)
  {
    return Uri.TryCreate($"voucha://{target}", UriKind.Absolute, out var appLink)
        ? HandleAppLinkAsync(appLink)
        : Task.CompletedTask;
  }
}
