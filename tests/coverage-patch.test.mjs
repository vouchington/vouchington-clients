import assert from 'node:assert/strict'
import { execFile } from 'node:child_process'
import { existsSync } from 'node:fs'
import { mkdir, mkdtemp, realpath, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { delimiter, dirname, join, resolve } from 'node:path'
import { promisify } from 'node:util'
import test from 'node:test'

import { coveragePatchAreas } from '../scripts/coverage-patch-config.mjs'

const execFileAsync = promisify(execFile)
const repositoryRoot = resolve(import.meta.dirname, '..')
const runner = join(repositoryRoot, 'scripts/coverage-patch.mjs')
const binaries = join(repositoryRoot, 'node_modules/.bin')

const corePath = 'dotnet-clients/src/Voucha.Client.Core/Sample.cs'
const swiftPath = 'swift-clients/core/Sources/VouchaCore/Example.swift'
const areas = {
  'dotnet-core': { changed: corePath, script: 'coverage:dotnet-core' },
  swift: { changed: swiftPath, script: 'coverage:swift' },
}
const exemptPaths = {
  'dotnet-core': [
    'dotnet-clients/src/Voucha.Client.App/Page.cs',
    'dotnet-clients/src/Voucha.Client.Core/Auth/AuthViewModel.Development.cs',
  ],
  swift: [
    'swift-clients/apps/macOS/App.swift',
    'swift-clients/core/Package.swift',
    'swift-clients/core/Tests/VouchaIntegrationTests/Example.swift',
    'swift-clients/core/Tests/VouchaCoreTests/ApiFixtureCoverage.Example.swift',
    'swift-clients/test-support/Tests/ExampleTests.swift',
    'swift-clients/ui/Sources/VouchaFeatures/NativeParity/MutationChallengePresenter.swift',
    'swift-clients/ui/Tests/VouchaUITests/NativeChatFoundationModelsPinnedSDKAdmissionTests.swift',
  ],
}

// Ten changed statements on lines 3 to 12, in either language.
function source(path, value) {
  const body = Array.from({ length: 10 }, (_, index) => `        _ = ${value + index}`)
  const [open, close] = path.endsWith('.cs')
    ? [
        ['static class Sample {', '    static void Run() {'],
        ['    }', '}'],
      ]
    : [
        ['struct Sample {', '    func run() {'],
        ['    }', '}'],
      ]
  const statements = path.endsWith('.cs') ? body.map(line => `${line};`) : body
  return `${[...open, ...statements, ...close].join('\n')}\n`
}

const record = (path, covered) =>
  `SF:${path}\n${Array.from({ length: 10 }, (_, index) => `DA:${index + 3},${index < covered ? 1 : 0}`).join('\n')}\nend_of_record\n`

async function fixture(t, area, changedPaths = [areas[area].changed]) {
  const root = await realpath(await mkdtemp(join(tmpdir(), 'voucha-coverage-patch-test-')))
  t.after(() => rm(root, { recursive: true, force: true }))
  const git = async (...args) => {
    const identity = ['-c', 'user.name=Coverage', '-c', 'user.email=coverage@example.test']
    return (await execFileAsync('git', [...identity, ...args], { cwd: root })).stdout.trim()
  }
  const write = async (path, contents) => {
    await mkdir(dirname(join(root, path)), { recursive: true })
    await writeFile(join(root, path), contents)
  }
  await git('init', '--quiet', '-b', 'main')
  // An entry that selects no file reads no report, and the real tree always holds one.
  await write(areas[area].changed.replace(/(?=\.\w+$)/u, 'Unchanged'), '// unchanged\n')
  const commit = async value => {
    for (const path of changedPaths) await write(path, source(path, value))
    await git('add', '.')
    await git('commit', '--quiet', '--allow-empty', '-m', `value ${value}`)
    return git('rev-parse', 'HEAD')
  }
  const base = await commit(1)
  await commit(100)
  // Coverlet writes absolute paths; write-lcov.sh writes repository-relative ones.
  const changed = changedPaths.map(path => (area === 'dotnet-core' ? join(root, path) : path))
  const writeReports = async covered => {
    const [first, second] = coveragePatchAreas[area].lcovFiles
    await write(first, changed.map(path => record(path, covered)).join(''))
    if (second) await write(second, record('swift-clients/ui/Sources/Unrelated.swift', 10))
  }
  const run = async (args = [], environment = {}) => {
    const env = {
      ...process.env,
      BASE_SHA: base,
      COVERAGE_BASE: base,
      COVERAGE_HEAD: 'HEAD',
      GITHUB_ACTIONS: 'false',
      PATH: `${binaries}${delimiter}${process.env.PATH}`,
      ...environment,
    }
    try {
      const options = { cwd: root, env }
      const result = await execFileAsync(process.execPath, [runner, area, ...args], options)
      return { code: 0, output: result.stdout + result.stderr }
    } catch (error) {
      return { code: error.code, output: error.stdout + error.stderr }
    }
  }
  return { root, run, write, writeReports }
}

test('keeps the thresholds and names only existing files as exempt', () => {
  assert.equal(coveragePatchAreas['dotnet-core'].min, 80)
  assert.equal(coveragePatchAreas.swift.min, 90)
  const literal = Object.values(coveragePatchAreas)
    .flatMap(area => area.exclude)
    .filter(path => !path.includes('*'))
  for (const path of literal) assert.ok(existsSync(join(repositoryRoot, path)), path)
})

for (const [area, { changed, script }] of Object.entries(areas)) {
  const { min } = coveragePatchAreas[area]

  test(`${script} fails below ${min}% of changed lines and passes at it`, async t => {
    const { run, writeReports } = await fixture(t, area)
    await writeReports(min / 10 - 1)
    const uncovered = await run()
    assert.equal(uncovered.code, 1, uncovered.output)
    assert.ok(uncovered.output.includes(changed), uncovered.output)
    assert.match(uncovered.output, new RegExp(`at least ${min}% required`, 'u'))

    await writeReports(min / 10)
    const covered = await run()
    assert.equal(covered.code, 0, covered.output)
  })

  test(`${script} fails when a report is missing or empty`, async t => {
    // Nothing in scope changes, so only requireRecords makes the reports matter.
    const { run, write } = await fixture(t, area, ['docs/unrelated.md'])
    const missing = await run()
    assert.equal(missing.code, 1, missing.output)
    assert.match(missing.output, /lcov\.info/u)

    for (const path of coveragePatchAreas[area].lcovFiles) await write(path, '')
    const empty = await run()
    assert.equal(empty.code, 1, empty.output)
    assert.match(empty.output, /lcov\.info/u)
  })

  test(`${script} exempts paths that no coverage run gates`, async t => {
    const { run, writeReports } = await fixture(t, area, exemptPaths[area])
    await writeReports(0)
    const result = await run()
    assert.equal(result.code, 0, result.output)
  })

  test(`${script}:local reports a shortfall without failing`, async t => {
    const { run, writeReports } = await fixture(t, area)
    const skipped = await run(['--advisory'])
    assert.equal(skipped.code, 0, skipped.output)
    assert.match(skipped.output, /skipping the advisory check/u)

    await writeReports(0)
    const advised = await run(['--advisory'])
    assert.equal(advised.code, 0, advised.output)
    assert.ok(advised.output.includes(changed), advised.output)
  })
}

test('the Swift gate requires both LCOV artifacts', async t => {
  const { root, run, writeReports } = await fixture(t, 'swift')
  await writeReports(10)
  await rm(join(root, 'coverage/ui/lcov.info'))
  const result = await run()
  assert.equal(result.code, 1, result.output)
  assert.match(result.output, /coverage\/ui\/lcov\.info/u)
})

test('the Swift gate requires the pull-request base SHA', async t => {
  const { run } = await fixture(t, 'swift')
  for (const [sha, message] of [
    ['not-a-sha', /BASE_SHA must be the 40-character pull-request base SHA/u],
    ['0'.repeat(40), /BASE_SHA must identify a commit in the repository/u],
  ]) {
    const result = await run([], { BASE_SHA: sha })
    assert.notEqual(result.code, 0)
    assert.match(result.output, message)
  }
})
