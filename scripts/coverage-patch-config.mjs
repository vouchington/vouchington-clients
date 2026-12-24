// Patch coverage gates, one no-mistakes `coverage-patch` entry for each CI job, because a job
// downloads only its own LCOV reports. An exempt path is an `exclude`: an entry with `min: 0` would
// still fail a changed file that has no LCOV record.
export const coveragePatchAreas = {
  'dotnet-core': {
    include: ['dotnet-clients/src/Voucha.Client.Core/**/*.cs'],
    exclude: [
      // Wrapped in `#if DEBUG`; coverage runs in Release, so no report can hold these files.
      'dotnet-clients/src/Voucha.Client.Core/Auth/AuthViewModel.Development.cs',
      'dotnet-clients/src/Voucha.Client.Core/Auth/SessionCookieJar.Development.cs',
    ],
    lcovFiles: ['dotnet-clients/TestResults/core/lcov.info'],
    min: 80,
  },
  swift: {
    include: ['swift-clients/**/*.swift'],
    exclude: [
      'swift-clients/apps/**',
      'swift-clients/**/Package.swift',
      // Integration suites require external services and are validated by pass/fail behavior.
      'swift-clients/**/Tests/VouchaIntegrationTests/**',
      // Descriptor counts run only when SystemLanguageModel.default is available. Hosted Xcode 26.6
      // prints the unavailability reason and skips; the local measurement stays on the pull request.
      'swift-clients/ui/Tests/VouchaUITests/NativeChatFoundationModelsPinnedSDKAdmissionTests.swift',
      // Fixture-registry closures run only in testRegisteredFixturesRoundTripThroughTheirDTO, which
      // the coverage job skips and runs separately without coverage (native-contract-tests.yml).
      'swift-clients/core/Tests/VouchaCoreTests/ApiFixtureCoverage.*.swift',
      // A separate test target that no coverage run includes.
      'swift-clients/test-support/Tests/**',
      // Wholly `#if os(iOS)`; coverage runs on macOS, so no report can hold this file.
      'swift-clients/ui/Sources/VouchaFeatures/NativeParity/MutationChallengePresenter.swift',
    ],
    lcovFiles: ['coverage/core/lcov.info', 'coverage/ui/lcov.info'],
    min: 90,
  },
}

export function coveragePatchConfig(area, { advisory = false, base, head, lcovFiles, root }) {
  const { include, exclude, min, lcovFiles: reports } = coveragePatchAreas[area]
  return {
    rules: [
      {
        rule: 'coverage-patch',
        scope: 'repository',
        ...(advisory && { severity: 'advisory' }),
        include,
        exclude,
        options: {
          base,
          head,
          lcovFiles: lcovFiles ?? reports,
          min,
          // Fail on a missing or empty report even when no file in scope changed.
          requireRecords: !advisory,
          // Coverlet writes absolute paths.
          stripPrefixes: [`${root}/`],
        },
      },
    ],
  }
}
