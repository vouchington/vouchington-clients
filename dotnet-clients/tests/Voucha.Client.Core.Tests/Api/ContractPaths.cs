namespace Voucha.Client.Core.Tests.Api;

internal static class ContractPaths
{
  private const string ContractRootEnvironmentVariable = "VOUCHA_CONTRACT_ROOT";

  private const string Pull =
      $"Run `pnpm run contracts:pull` from the repository root and export its printed root as {ContractRootEnvironmentVariable}.";
  private const string Recovery =
      $"Restore the staged root or unset {ContractRootEnvironmentVariable} to use the pin. " +
      "If the cache is incomplete, set VOUCHA_CONTRACT_CACHE_DIR to a new absolute directory. " + Pull;

  internal static string ApiFixturesV1Root(string? contractRoot) =>
      DataV1Root(contractRoot, "api-fixtures");

  internal static string ApiContractsV1Root() =>
      ApiContractsV1Root(Environment.GetEnvironmentVariable(ContractRootEnvironmentVariable));

  internal static string ApiContractsV1Root(string? contractRoot) =>
      DataV1Root(contractRoot, "api-contracts");

  private static string DataV1Root(string? contractRoot, string directory)
  {
    if (string.IsNullOrWhiteSpace(contractRoot))
    {
      throw new InvalidOperationException(
          $"{ContractRootEnvironmentVariable} is required. {Pull}");
    }

    var root = Path.GetFullPath(contractRoot);
    var apiFixturesRoot = Path.Combine(root, directory, "v1");
    if (!Directory.Exists(apiFixturesRoot))
    {
      throw new DirectoryNotFoundException(
          $"{ContractRootEnvironmentVariable} must contain {directory}/v1: {root}. {Recovery}");
    }

    RejectSymbolicLink(root);
    RejectSymbolicLink(Path.Combine(root, directory));
    RejectSymbolicLink(apiFixturesRoot);
    return apiFixturesRoot;
  }

  internal static string ApiFixture(string relativePath) =>
      ApiFixture(Environment.GetEnvironmentVariable(ContractRootEnvironmentVariable), relativePath);

  internal static string ApiFixture(string? contractRoot, string relativePath)
  {
    var path = ApiFixtureAtRoot(ApiFixturesV1Root(contractRoot), relativePath);
    if (relativePath == "manifest.json" && !File.Exists(path))
    {
      throw new FileNotFoundException($"Missing api-fixtures/v1/manifest.json at {path}. {Recovery}", path);
    }
    return path;
  }

  internal static string ApiContract(string relativePath) =>
      ApiFixtureAtRoot(ApiContractsV1Root(), relativePath);

  internal static string ApiContract(string contractRoot, string relativePath) =>
      ApiFixtureAtRoot(ApiContractsV1Root(contractRoot), relativePath);

  private static string ApiFixtureAtRoot(string apiFixturesRoot, string relativePath)
  {
    var segments = FixturePathSegments(relativePath);
    var fixturePath = Path.GetFullPath(Path.Combine([apiFixturesRoot, .. segments]));
    if (!IsStrictDescendant(apiFixturesRoot, fixturePath))
    {
      throw new InvalidOperationException($"Fixture path escapes its data root: {relativePath}");
    }

    var current = apiFixturesRoot;
    foreach (var segment in segments)
    {
      current = Path.Combine(current, segment);
      RejectSymbolicLink(current);
    }

    return fixturePath;
  }

  private static string[] FixturePathSegments(string relativePath)
  {
    if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
    {
      throw new InvalidOperationException($"Fixture path must be relative: {relativePath}");
    }

    var segments = relativePath.Split(['/', '\\'], StringSplitOptions.None);
    if (segments.Any(segment =>
            string.IsNullOrEmpty(segment) || segment is "." or ".." || segment.Contains(':')))
    {
      throw new InvalidOperationException($"Fixture path contains an unsafe segment: {relativePath}");
    }

    return segments;
  }

  internal static bool IsStrictDescendant(string root, string path)
  {
    var normalizedRoot = Path.GetFullPath(root);
    var normalizedPath = Path.GetFullPath(path);
    var rootWithSeparator = Path.EndsInDirectorySeparator(normalizedRoot)
        ? normalizedRoot
        : $"{normalizedRoot}{Path.DirectorySeparatorChar}";
    var comparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    return normalizedPath.StartsWith(rootWithSeparator, comparison);
  }

  private static void RejectSymbolicLink(string path)
  {
    if (new FileInfo(path).LinkTarget is not null || new DirectoryInfo(path).LinkTarget is not null)
    {
      throw new InvalidOperationException($"Fixture path contains a symbolic link: {path}");
    }

    try
    {
      if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
      {
        throw new InvalidOperationException($"Fixture path contains a symbolic link: {path}");
      }
    }
    catch (FileNotFoundException)
    {
      // A missing fixture is reported by the caller that reads it.
    }
    catch (DirectoryNotFoundException)
    {
      // A missing fixture is reported by the caller that reads it.
    }
  }
}
