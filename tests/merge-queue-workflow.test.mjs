import assert from 'node:assert/strict'
import { createHash } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { describe, it } from 'node:test'
import {
  jobIds,
  nativeJobBlock as jobBlockOf,
  nativeWorkflowFiles,
  readAllNativeWorkflows,
  readEntryWorkflow,
  readWorkflowFile,
} from './native-workflows.mjs'

const read = name => readFile(new URL(`../.github/workflows/${name}`, import.meta.url), 'utf8')
const validate = await read('validate.yml')
// `native` is the entry workflow; `allNative` also holds the reusable workflows it calls.
const native = readEntryWorkflow()
const allNative = readAllNativeWorkflows()
const mergeGroupTrigger = /\n {2}merge_group:\n {4}types: \[checks_requested\]\n/u
const pushOnlyMain = "github.event_name == 'push' && github.ref == 'refs/heads/main'"
// Caller jobs only forward to a reusable workflow; the jobs that do the work are the ones inside.
const callers = new Set(jobIds(native).filter(name => jobBlockOf(name).includes('\n    uses: ./')))
const jobs = nativeWorkflowFiles
  .flatMap(file => jobIds(readWorkflowFile(file)))
  .filter(name => !callers.has(name))
const jobBlock = (_workflow, name) => jobBlockOf(name)
const header = name => jobBlockOf(name).split('\n    steps:')[0]
const stepBlock = (job, step) => {
  const block = jobBlockOf(job)
  const start = block.indexOf(`- name: ${step}\n`)
  assert.notEqual(start, -1, `${job}: ${step}`)
  return block.slice(start).split(/\n {6}- /u)[0]
}

describe('merge queue CI (#705)', () => {
  it('runs validate for merge groups instead of main pushes', () => {
    assert.match(validate, mergeGroupTrigger)
    assert.doesNotMatch(validate, /^ {2}push:/mu)
    assert.doesNotMatch(validate, /github\.event\.before/u)
    assert.ok(
      validate.includes(
        'BASE_SHA: ${{ github.event.pull_request.base.sha || github.event.merge_group.base_sha }}',
      ),
    )
    assert.match(validate, /\n {2}validate:\n {4}name: validate\n/u)
    assert.match(validate, /cancel-in-progress: \$\{\{ github\.event_name == 'pull_request' \}\}/u)
  })

  it('triggers native tests for pull requests, merge groups, and main pushes', () => {
    assert.match(native, mergeGroupTrigger)
    assert.match(native, /push:\n\s+branches: \[main\]/u)
    assert.ok(native.includes("github.event_name == 'merge_group' && format('merge queue at {0}'"))
    assert.match(native, /cancel-in-progress: \$\{\{ github\.event_name == 'pull_request' \}\}/u)
  })

  it('binds merge-group identity to the queue ref and payload SHAs in produce and verify', () => {
    for (const job of ['produce', 'verify']) {
      const block = jobBlock(native, job)
      assert.ok(
        block.includes('MERGE_GROUP_BASE_SHA: ${{ github.event.merge_group.base_sha }}'),
        job,
      )
      assert.ok(
        block.includes('MERGE_GROUP_HEAD_SHA: ${{ github.event.merge_group.head_sha }}'),
        job,
      )
      assert.ok(block.includes('refs/heads/gh-readonly-queue/main/'), job)
    }
    const produce = jobBlock(native, 'produce')
    assert.match(produce, /candidate_event=merge_group\n\s+candidate_number=\n/u)
    assert.ok(produce.includes('base_sha="$MERGE_GROUP_BASE_SHA"'))
    assert.ok(produce.includes('head_sha="$MERGE_GROUP_HEAD_SHA"'))
    assert.ok(produce.includes('[ "$EVENT_SHA" = "$MERGE_GROUP_HEAD_SHA" ]'))
    assert.ok(produce.includes('Unsupported native test event'))
    const verify = jobBlock(native, 'verify')
    assert.ok(verify.includes("manifest.candidate.event !== 'merge_group'"))
    assert.ok(verify.includes('manifest.candidate.base !== process.env.MERGE_GROUP_BASE_SHA'))
    assert.ok(verify.includes('unsupported native test event'))
  })

  it('uses the merge-group base as the Gradle task cache base revision', () => {
    assert.ok(
      jobBlock(native, 'build-swift-android').includes(
        'PR_BASE_REVISION: ${{ github.event.pull_request.base.sha || github.event.merge_group.base_sha }}',
      ),
    )
  })

  it('reads github.event.before only where a main push supplies it', () => {
    const users = jobs.filter(name => jobBlock(native, name).includes('github.event.before'))
    assert.deepEqual(users, ['produce', 'verify', 'build-swift-android'])
  })

  it('verifies the standalone reporter before running it without checkout', async () => {
    const job = jobBlockOf('report-main-failure')
    const script = await readFile(new URL('../scripts/report-main-failure.mjs', import.meta.url))
    const digest = createHash('sha256').update(script).digest('hex')
    assert.ok(!job.includes('actions/checkout'))
    assert.ok(job.includes(`REPORTER_SHA256: ${digest}`))
    const verify = job.indexOf(
      'echo "$REPORTER_SHA256  scripts/report-main-failure.mjs" | sha256sum --check',
    )
    assert.ok(verify >= 0)
    assert.ok(job.indexOf('run: node scripts/report-main-failure.mjs') > verify)
  })

  it('runs every native suite on main, including cached builds', () => {
    for (const job of jobs.filter(name => name !== 'report-main-failure')) {
      assert.doesNotMatch(header(job), /github.event_name (?:!= 'push'|== 'merge_group')/u, job)
    }
    assert.doesNotMatch(allNative, /steps.warm|warm-only|github.event_name != 'push'/u)
    assert.match(native, /group: native-contract-tests-.*github.ref/u)
    assert.match(header('report-main-failure'), /failure\(\).*github.event_name == 'push'/u)
  })

  it('runs test steps on pushes', () => {
    const steps = [
      ['dotnet-portable', 'Test portable solution with coverage'],
      ['dotnet-portable', 'Enforce Core patch coverage'],
      ['build-android-core', 'Build Android core package'],
      ['build-macos-app', 'Launch macOS root shell, sidebar feeds, and email sign-in'],
      ['build-ios-tests', 'Build selected iPhone test products'],
      ['dotnet-catalyst-gui', 'Exercise Catalyst email sign-in and News controls'],
      ['dotnet-windows-image-preview', 'Test the Windows image decoder'],
      ['dotnet-windows-language-model-surface', 'Probe the pinned Windows language-model surface'],
    ]
    for (const [job, step] of steps) {
      assert.ok(!stepBlock(job, step).includes("if: ${{ github.event_name != 'push'"), step)
    }
  })

  it('saves caches only from a main push, never a merge group', () => {
    const saves = allNative
      .split(/\n(?= {6}- )/u)
      .filter(step => step.includes('actions/cache/save'))
    assert.ok(saves.length >= 6)
    for (const step of saves) {
      assert.ok(
        step.includes(pushOnlyMain) || step.includes('android-task-cache-save.outputs.save'),
        step,
      )
    }
    assert.doesNotMatch(allNative, /VOUCHA_SENTRY_[A-Z_]+: .*merge_group/u)
  })
})
