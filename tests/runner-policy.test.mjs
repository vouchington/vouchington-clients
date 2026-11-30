import assert from 'node:assert/strict'
import { readdir, readFile } from 'node:fs/promises'
import { join, relative, resolve } from 'node:path'
import { describe, it } from 'node:test'
import { workflowTextForJob } from './native-workflows.mjs'
import { jobBlock } from './workflow-job-block.mjs'

const repositoryRoot = resolve(import.meta.dirname, '..')
const githubRoot = join(repositoryRoot, '.github')
const workflowRoot = join(githubRoot, 'workflows')
const allowedLabels = new Set(['ubuntu-slim', 'ubuntu-latest', 'macos-latest', 'windows-latest'])
// The Android emulator is the one versioned hosted image this policy allows.
// no-mistakes-disable-next-line test-no-dependency-pins
const androidEmulatorRunner = 'ubuntu-24.04'

async function readWorkflows() {
  const names = (await readdir(workflowRoot)).filter(name => name.endsWith('.yml')).sort()
  return Promise.all(
    names.map(async name => [name, await readFile(join(workflowRoot, name), 'utf8')]),
  )
}

async function readGithubYamlFiles(directory = githubRoot) {
  const entries = await readdir(directory, { withFileTypes: true })
  const files = await Promise.all(
    entries.map(async entry => {
      const fullPath = join(directory, entry.name)
      if (entry.isDirectory()) return readGithubYamlFiles(fullPath)
      if (!entry.name.endsWith('.yml') && !entry.name.endsWith('.yaml')) return []
      return [[relative(repositoryRoot, fullPath), await readFile(fullPath, 'utf8')]]
    }),
  )
  return files.flat()
}

function assertRunner(workflow, job, runner) {
  assert.match(jobBlock(workflow, job), new RegExp(`runs-on: ${runner}`, 'u'))
}

// Native jobs live in the entry workflow or in the reusable workflow it calls.
function assertNativeRunner(job, runner) {
  assertRunner(workflowTextForJob(job), job, runner)
}

describe('GitHub-hosted runner policy', () => {
  it('rejects self-hosted labels and unlisted hosted images', async () => {
    for (const [name, workflow] of await readWorkflows()) {
      assert.doesNotMatch(workflow, /\bself-hosted\b/u, `${name} selects a self-hosted runner`)
      const labels = [...workflow.matchAll(/^\s+runs-on:\s*(.+)$/gmu)].map(match => match[1].trim())
      // A router delegates runner selection to its repository-local worker.
      // That worker is included in this same scan and must satisfy the allowlist.
      if (labels.length === 0) {
        assert.match(
          workflow,
          /^    uses: \.\/\.github\/workflows\/[\w-]+\.yml$/mu,
          `${name} must declare runs-on or call a local workflow`,
        )
      }
      for (const label of labels) {
        if (label === androidEmulatorRunner) {
          if (name === 'paired-native-contract-attestation.yml') {
            const emulator = jobBlock(workflow, 'native-android-emulator')
            assert.match(emulator, /runs-on: ubuntu-24\.04/u)
            assert.match(emulator, /if: \$\{\{ inputs\.run_native_tests \}\}/u)
            assert.match(emulator, /name: Candidate instrumentation on API 35 ARM64 bridge/u)
            assert.match(emulator, /timeout-minutes: 45/u)
            assert.match(emulator, /test -c \/dev\/kvm/u)
          } else {
            assert.equal(
              name,
              'native-android.yml',
              `${androidEmulatorRunner} is reserved for the native Android jobs`,
            )
          }
        } else {
          assert.ok(allowedLabels.has(label), `${name} uses disallowed runs-on ${label}`)
        }
      }
      if (name === 'paired-native-contract-attestation.yml')
        assert.equal(labels.filter(label => label === androidEmulatorRunner).length, 1)
      if (name === 'native-contract-tests.yml') {
        assert.equal(labels.filter(label => label === androidEmulatorRunner).length, 0)
        assert.equal(labels.filter(label => label === 'windows-latest').length, 0)
      }
      if (name === 'native-android.yml') {
        // The Android emulator needs one pinned public Linux image; no other job may use it.
        assert.equal(labels.filter(label => label === androidEmulatorRunner).length, 1)
        assertRunner(workflow, 'test-swift-android-cookie', androidEmulatorRunner)
      }
      if (name === 'native-dotnet-apps.yml') {
        assert.equal(labels.filter(label => label === 'windows-latest').length, 3)
        const windowsJob = jobBlock(workflow, 'dotnet-windows-image-preview')
        assert.match(
          windowsJob,
          /if: \$\{\{ inputs\.windows-image-preview == 'true' && inputs\.docs-only != 'true' \}\}/u,
        )
        assert.match(windowsJob, /timeout-minutes: 15/u)
        const surfaceJob = jobBlock(workflow, 'dotnet-windows-language-model-surface')
        assert.match(
          surfaceJob,
          /if: \$\{\{ inputs\.windows-language-model-surface == 'true' && inputs\.docs-only != 'true' \}\}/u,
        )
        assert.match(surfaceJob, /timeout-minutes: 30/u)
        const mauiJob = jobBlock(workflow, 'dotnet-windows-maui')
        assert.match(
          mauiJob,
          /if: \$\{\{ github\.event_name != 'push' && inputs\.windows-maui == 'true' && inputs\.docs-only != 'true' \}\}/u,
        )
        assert.match(mauiJob, /timeout-minutes: 30/u)
      }
    }
  })

  it('maps former self-hosted jobs onto the closed hosted allowlist', async () => {
    const workflows = Object.fromEntries(await readWorkflows())
    for (const [job, runner] of [
      ['contract-tests', 'ubuntu-latest'],
      ['dotnet-core', 'ubuntu-latest'],
      ['swift-core', 'ubuntu-latest'],
      ['swift-lint', 'ubuntu-latest'],
      ['tooling-lint', 'ubuntu-latest'],
      ['gitleaks', 'ubuntu-slim'],
      ['validate', 'ubuntu-slim'],
    ])
      assertRunner(workflows['validate.yml'], job, runner)
    assertNativeRunner('produce', 'ubuntu-latest')
    assertNativeRunner('verify', 'ubuntu-latest')
    assertNativeRunner('tests', 'ubuntu-slim')
    assertNativeRunner('native-dto-fixture-parity', 'ubuntu-slim')
    assertNativeRunner('dotnet-apps-gate', 'ubuntu-slim')
    assertNativeRunner('dotnet-portable', 'ubuntu-latest')
    assertNativeRunner('dotnet-windows-image-preview', 'windows-latest')
    assertNativeRunner('dotnet-windows-language-model-surface', 'windows-latest')
    assertNativeRunner('test-swift-core', 'macos-latest')
    assertNativeRunner('build-swift-android', 'macos-latest')
    assertNativeRunner('test-swift-android-cookie', androidEmulatorRunner)
    assertRunner(workflows['dependabot-swift-android-repair.yml'], 'prepare', 'ubuntu-slim')
    assertRunner(
      workflows['dependabot-swift-android-repair.yml'],
      'publish-swift-android',
      'ubuntu-slim',
    )
    assertRunner(workflows['repair-dependabot-dotnet-locks.yml'], 'prepare', 'macos-latest')
    assertRunner(workflows['repair-dependabot-dotnet-locks.yml'], 'publish', 'ubuntu-slim')

    const swiftManifest = jobBlock(workflows['validate.yml'], 'swift-core')
    assert.match(swiftManifest, /docker run --rm/u)
    assert.match(swiftManifest, /--read-only/u)
    assert.match(swiftManifest, /--network none/u)
    assert.match(swiftManifest, /--volume "\$PWD:\/workspace:ro"/u)
    assert.match(swiftManifest, /--workdir \/workspace/u)
    assert.match(swiftManifest, /swift:6\.4\.0-noble@sha256:[0-9a-f]{64}/u)
    assert.match(swiftManifest, /swift package --package-path swift-clients\/core dump-package/u)
    assert.doesNotMatch(swiftManifest, /swift (?:build|test)/u)
  })

  it('does not run persistent-workspace cleanup or shared-host isolation', async () => {
    for (const [name, source] of await readGithubYamlFiles()) {
      assert.doesNotMatch(source, /clean-workspace/u, `${name} still cleans a persistent workspace`)
      assert.doesNotMatch(source, /with-host-lock/u, `${name} still acquires a host lock`)
      assert.doesNotMatch(
        source,
        /with-build-lock/u,
        `${name} still wraps a shared-host build lock`,
      )
      assert.doesNotMatch(source, /clean: false/u, `${name} still preserves a persistent checkout`)
    }
  })
})
