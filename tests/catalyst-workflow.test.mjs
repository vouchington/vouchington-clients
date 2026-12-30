import assert from 'node:assert/strict'
import test from 'node:test'
import { jobBlock, stepBlock } from './workflow-job-block.mjs'
import { readReusableWorkflow } from './native-workflows.mjs'

const workflow = readReusableWorkflow('native-dotnet-apps')
const rendered = jobBlock(workflow, 'dotnet-maui-tests')
const app = jobBlock(workflow, 'dotnet-maui')
const step = (job, name) => stepBlock(job, name, name)

test('rendered pages and full Catalyst build run independently and both remain required', () => {
  for (const job of [rendered, app]) {
    assert.doesNotMatch(job, /\n {4}needs:/u)
    assert.match(job, /runs-on: macos-latest/u)
    assert.doesNotMatch(job, /needs: \[|^    continue-on-error:/mu)
  }
  assert.match(rendered, /timeout-minutes: 10\n/u)
  assert.doesNotMatch(app, /matrix:/u)
  assert.match(app, /timeout-minutes: 30\n/u)
  const aggregate = jobBlock(workflow, 'dotnet-apps-gate')
  assert.match(aggregate, /- dotnet-maui-tests\n\s+- dotnet-maui\n/u)
  assert.match(aggregate, /- dotnet-catalyst-gui/u)
  for (const job of [rendered, app]) {
    assert.doesNotMatch(
      job,
      /CoreBuild|compile-state|source-state|materialize-sdk-version|consumer-tooling-root/u,
    )
  }
})

test('Release and Debug are independent required legs with isolated diagnostics and one build each', () => {
  assert.ok(rendered.includes('name: ${{ matrix.check }}'))
  assert.match(rendered, /fail-fast: false\n      matrix:\n        include:\n/u)
  assert.deepEqual(
    [...rendered.matchAll(/- configuration: (\w+)\n +check: ([^\n]+)/gu)].map(match =>
      match.slice(1),
    ),
    [
      ['Release', '.NET MAUI rendered pages'],
      ['Debug', '.NET MAUI Debug fixtures'],
    ],
  )
  const plan = rendered.indexOf('uses: ./.github/actions/native-test-plan')
  assert.ok(plan > 0)
  for (const name of [
    'Verify all twelve committed NuGet locks',
    'Build rendered MAUI page tests',
    'Test rendered MAUI pages',
  ]) {
    assert.ok(step(rendered, name).includes("if: matrix.configuration == 'Release'"))
  }
  const restore = step(rendered, 'Restore the locked Debug MAUI test graph')
  assert.ok(restore.includes("if: matrix.configuration == 'Debug'"))
  assert.match(
    restore,
    /dotnet restore .*Voucha\.Client\.App\.Tests\.csproj\n +-p:Configuration=Debug --locked-mode/u,
  )
  const build = step(rendered, 'Build Debug MAUI page tests')
  assert.ok(build.includes("if: matrix.configuration == 'Debug'"))
  assert.ok(build.includes('--configuration Debug --no-restore'))
  for (const name of [
    'Test Debug notification fixture support',
    'Test Debug Catalyst fixtures and session isolation',
    'Test Debug auth and News fixture backend',
  ]) {
    const testStep = step(rendered, name)
    assert.ok(testStep.includes("if: matrix.configuration == 'Debug'"))
    assert.ok(testStep.includes('--configuration Debug --no-restore --no-build'))
    assert.doesNotMatch(testStep, /continue-on-error|\|\| true/u)
  }
  for (const name of ['Test Debug notification fixture support', 'Test rendered MAUI pages']) {
    assert.ok(rendered.indexOf('name: ' + name) > plan)
    assert.ok(
      step(rendered, name).includes('${NATIVE_TEST_FILTER:+--filter "$NATIVE_TEST_FILTER"}'),
    )
  }
  assert.ok(
    step(rendered, 'Upload failed MAUI test diagnostics').includes(
      'maui-test-diagnostics-${{ matrix.configuration }}-',
    ),
  )
})

test('the rendered shard preserves the planned suite, locked dependencies and failure diagnostics', () => {
  assert.ok(
    step(rendered, 'Verify all twelve committed NuGet locks').includes('restore-locks.sh verify'),
  )
  const build = step(rendered, 'Build rendered MAUI page tests')
  assert.ok(
    build.includes(
      'dotnet build dotnet-clients/tests/Voucha.Client.App.Tests/Voucha.Client.App.Tests.csproj',
    ),
  )
  assert.match(build, /--configuration Release --no-restore/u)
  const tests = step(rendered, 'Test rendered MAUI pages')
  assert.ok(
    tests.includes(
      'dotnet test dotnet-clients/tests/Voucha.Client.App.Tests/Voucha.Client.App.Tests.csproj',
    ),
  )
  assert.match(tests, /--configuration Release --no-build/u)
  assert.match(tests, /--blame-hang --blame-hang-timeout 2m --blame-hang-dump-type mini/u)
  assert.doesNotMatch(tests, /continue-on-error|\|\| true/u)
  const diagnostics = step(rendered, 'Upload failed MAUI test diagnostics')
  assert.ok(diagnostics.includes('if: ${{ failure() || cancelled() }}'))
  assert.doesNotMatch(app, /Build rendered MAUI page tests|Test rendered MAUI pages/u)
})

test('Debug Catalyst fixture regressions run separately and require all four cases to pass', () => {
  const fixture = step(rendered, 'Test Debug Catalyst fixtures and session isolation')
  assert.match(fixture, /--configuration Debug --no-restore/u)
  assert.match(fixture, /--filter FullyQualifiedName~CatalystFixture/u)
  assert.match(fixture, /catalyst-fixture\.trx/u)
  assert.match(
    fixture,
    /"total": "4", "executed": "4", "passed": "4", "failed": "0", "notExecuted": "0"/u,
  )
  assert.doesNotMatch(fixture, /continue-on-error|\|\| true/u)
})

test('the app shard retains the original full Release Build, pinned tools and locked project graph', () => {
  assert.ok(
    step(app, 'Verify all twelve committed NuGet locks').includes('restore-locks.sh verify'),
  )
  assert.match(step(app, 'Select compatible Xcode'), /select-xcode\.sh 26\.6/u)
  assert.match(
    step(app, 'Detect host Mac Catalyst RID'),
    /maccatalyst-arm64[\s\S]*maccatalyst-x64/u,
  )
  const graph = step(app, 'Restore the shared MAUI project-reference graph')
  assert.ok(graph.includes('dotnet-clients/src/Voucha.Client.App/Voucha.Client.App.csproj'))
  assert.ok(graph.includes('dotnet-clients/src/Voucha.Client.Core/Voucha.Client.Core.csproj'))
  assert.equal(graph.match(/--locked-mode/gu)?.length, 2)
  const build = step(app, 'Build MAUI Mac Catalyst app')
  assert.ok(
    build.includes('dotnet build dotnet-clients/src/Voucha.Client.App/Voucha.Client.App.csproj'),
  )
  assert.match(build, /--configuration Release --framework net10\.0-maccatalyst/u)
  assert.ok(build.includes('-p:VouchaTurnstileSiteKey=0x4AAAAAAAAexample'))
  for (const command of [graph, build]) {
    assert.match(
      command,
      /RUNTIME_IDENTIFIER: \$\{\{ steps\.rid\.outputs\.runtime_identifier \}\}/u,
    )
    assert.ok(command.includes('"-p:RuntimeIdentifier=$RUNTIME_IDENTIFIER"'))
  }
  assert.match(build, /--no-restore -clp:PerformanceSummary/u)
  assert.doesNotMatch(build, /-t:|Skip|BuildProjectReferences=false|continue-on-error|\|\| true/u)
})

test('each shard independently verifies its candidate and tools, with no NuGet writes', () => {
  for (const job of [rendered, app]) {
    assert.ok(job.includes('uses: ./.github/actions/prepare-native-contract'))
    assert.ok(job.includes('candidate-revision-sha: ${{ inputs.revision-sha }}'))
    assert.ok(job.includes('producer-run-attempt: ${{ inputs.contract-run-attempt }}'))
    assert.ok(job.includes('producer-run-id: ${{ github.run_id }}'))
    assert.ok(job.includes('uses: ./.github/actions/setup-mise-toolchain'))
    assert.ok(job.includes('client-root: candidate-clients'))
    assert.ok(job.includes('tool: dotnet'))
    assert.match(job, /dotnet workload install maui-maccatalyst/u)
    assert.match(job, /--configfile dotnet-clients\/NuGet\.config/u)
    assert.doesNotMatch(job, /consumer-tooling\/|compile-state|source-state/u)
  }
  assert.doesNotMatch(rendered, /actions\/cache\/save@/u)
  assert.doesNotMatch(app, /actions\/cache\/save@/u)
  assert.doesNotMatch(rendered, /Restore NuGet packages/u)
  assert.doesNotMatch(app, /Restore NuGet packages/u)
})
