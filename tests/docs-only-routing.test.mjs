import assert from 'node:assert/strict'
import { execFileSync, spawnSync } from 'node:child_process'
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { describe, it } from 'node:test'
import { fileURLToPath } from 'node:url'
import { mergeGroupChangedPaths } from '../scripts/changed-file-route.mjs'
import { isDocsOnly } from '../scripts/docs-only-routing.mjs'
import {
  readEntryWorkflow,
  readReusableWorkflow,
  reusableWorkflowFiles,
} from './native-workflows.mjs'
import { jobBlock } from './workflow-job-block.mjs'

const native = readEntryWorkflow()
const script = fileURLToPath(new URL('../scripts/docs-only-routing.mjs', import.meta.url))
const jobsOf = workflow =>
  [...workflow.slice(workflow.search(/^jobs:/mu)).matchAll(/^ {2}([a-z0-9-]+):$/gmu)].map(
    match => match[1],
  )
const header = (workflow, name) => jobBlock(workflow, name).split('\n    steps:')[0]
const needsOf = (workflow, name) => {
  const text = header(workflow, name)
  const inline = text.match(/^ {4}needs: (.+)$/mu)?.[1]
  if (inline)
    return inline
      .replace(/[[\]]/gu, '')
      .split(',')
      .map(item => item.trim())
  const list = text.match(/^ {4}needs:\n((?: {6}- .+\n?)+)/mu)?.[1] ?? ''
  return [...list.matchAll(/- ([\w-]+)/gu)].map(match => match[1])
}
// Entry-workflow jobs read the verify route directly; jobs inside a reusable workflow read the
// `docs-only` input their caller passes from that same verify output.
const gate = "needs.verify.outputs.docs-only != 'true'"
const inputGate = "inputs.docs-only != 'true'"
const passesRoute = 'docs-only: ${{ needs.verify.outputs.docs-only }}'
// produce and verify must keep running; push-only jobs never see a docs-only route.
const exempt = new Set(['produce', 'verify'])
// These aggregates fold the route into their own result expression instead of an `if:` gate.
const aggregates = new Set(['tests', 'dotnet-apps-gate'])
const reusable = Object.fromEntries(
  reusableWorkflowFiles.map(file => [file, readReusableWorkflow(file)]),
)
// Every job in the native CI with the gate text that applies to it.
const allJobs = [
  ...jobsOf(native).map(name => ({ workflow: native, name, gate })),
  ...Object.values(reusable).flatMap(workflow =>
    jobsOf(workflow).map(name => ({ workflow, name, gate: inputGate })),
  ),
]

describe('docs-only routing', () => {
  it('is docs-only only when every path is Markdown or under docs/', () => {
    for (const paths of [
      ['README.md'],
      ['swift-clients/AGENTS.md', 'docs/development/ci-runners.md'],
      ['docs/diagram.png'],
      ['a/b/c.md', 'CONTRIBUTING.md'],
    ])
      assert.equal(isDocsOnly(paths), true, paths.join())
  })

  it('runs the full suite for a mixed or non-Markdown change', () => {
    for (const paths of [
      [],
      ['README.md', 'swift-clients/ui/Package.swift'],
      ['docs/a.md', '.github/workflows/native-contract-tests.yml'],
      ['contracts/vouchington.json'],
      ['dotnet-clients/src/Voucha.Client.App/README.txt'],
      ['README.md.bak'],
      ['docs.md.swift'],
      ['mydocs/file.cs'],
      ['README.MD'],
    ])
      assert.equal(isDocsOnly(paths), false, paths.join())
  })

  it('fails safe to not docs-only when the diff cannot be computed', () => {
    const output = join(mkdtempSync(join(tmpdir(), 'docs-only-')), 'output')
    const result = spawnSync(process.execPath, [script, 'main', 'HEAD'], {
      env: { ...process.env, GITHUB_OUTPUT: output },
      encoding: 'utf8',
    })
    assert.equal(result.status, 0)
    assert.equal(readFileSync(output, 'utf8'), 'docs-only=false\n')
  })

  it('routes a merge group on the whole queued ref over main, not one entry', () => {
    const root = mkdtempSync(join(tmpdir(), 'docs-only-queue-'))
    const env = {
      ...process.env,
      GIT_AUTHOR_NAME: 't',
      GIT_AUTHOR_EMAIL: 't@example.com',
      GIT_COMMITTER_NAME: 't',
      GIT_COMMITTER_EMAIL: 't@example.com',
    }
    const run = (cwd, ...args) =>
      execFileSync('git', args, {
        cwd,
        env,
        encoding: 'utf8',
        stdio: ['ignore', 'pipe', 'pipe'],
      }).trim()
    const origin = join(root, 'origin.git')
    const work = join(root, 'work')
    run(root, 'init', '-q', '--bare', '-b', 'main', origin)
    run(root, 'clone', '-q', origin, work)
    const commit = (file, message) => {
      writeFileSync(join(work, file), message)
      run(work, 'add', file)
      run(work, 'commit', '-q', '-m', message)
      return run(work, 'rev-parse', 'HEAD')
    }
    commit('README.md', 'base')
    run(work, 'push', '-q', 'origin', 'HEAD:main')
    run(work, 'checkout', '-q', '-b', 'queue')
    const codeEntry = commit('App.swift', 'code entry')
    // The docs entry's merge_group.base_sha is the code entry's group commit.
    const docsEntry = commit('NOTES.md', 'docs entry')
    run(work, 'push', '-q', 'origin', 'queue')
    const consumer = join(root, 'consumer')
    run(root, 'clone', '-q', '--depth=1', `file://${origin}`, consumer)
    const route = revision =>
      isDocsOnly(mergeGroupChangedPaths({ repositoryRoot: consumer, revision }))
    assert.deepEqual(
      mergeGroupChangedPaths({ repositoryRoot: consumer, revision: docsEntry }).sort(),
      ['App.swift', 'NOTES.md'],
    )
    assert.equal(route(docsEntry), false, 'docs entry on top of a code entry must run native jobs')
    assert.equal(isDocsOnly(['NOTES.md']), true, 'entry-only diff would have skipped them')
    assert.equal(route(codeEntry), false)
    assert.throws(() =>
      mergeGroupChangedPaths({ repositoryRoot: consumer, revision: 'b'.repeat(40) }),
    )
    run(work, 'checkout', '-q', '-b', 'docs-queue', 'main')
    const docsOnly = commit('docs-note.md', 'docs only')
    run(work, 'push', '-q', 'origin', 'docs-queue')
    assert.equal(route(docsOnly), true)
  })

  it('computes the route from the verified candidate range and never on a push', () => {
    const verify = jobBlock(native, 'verify')
    assert.ok(
      verify.includes(
        `docs-only: \${{ contains(fromJSON('["pull_request","merge_group"]'), github.event_name) && steps.docs-only-route.outputs.docs-only == 'true' }}`,
      ),
    )
    const step = verify.slice(verify.indexOf('- name: Route docs-only changes'))
    const body = step.split(/\n {6}- name:/u)[0]
    assert.ok(body.includes('BASE_SHA: ${{ steps.identity.outputs.base_sha }}'))
    assert.ok(body.includes('REVISION_SHA: ${{ steps.identity.outputs.revision_sha }}'))
    assert.ok(body.includes('EVENT_NAME: ${{ github.event_name }}'))
    assert.ok(body.includes('node scripts/docs-only-routing.mjs "$BASE_SHA" "$REVISION_SHA"'))
    assert.ok(verify.includes('${{ github.event.merge_group.base_sha }}'))
  })

  it('skips every native job on a docs-only change while produce and verify keep running', () => {
    const gated = new Set()
    for (const { workflow, name, gate: jobGate } of allJobs) {
      if (exempt.has(name)) continue
      if (header(workflow, name).includes(jobGate)) gated.add(name)
    }
    for (const { workflow, name } of allJobs) {
      if (exempt.has(name) || aggregates.has(name)) continue
      const isCaller = workflow === native && header(native, name).includes('\n    uses: ./')
      const reaches =
        gated.has(name) ||
        needsOf(workflow, name).some(need => gated.has(need)) ||
        (isCaller && header(native, name).includes(passesRoute))
      assert.ok(reaches, `${name} must be skipped on a docs-only change`)
    }
    for (const name of ['produce', 'verify', 'tests']) {
      assert.ok(!header(native, name).includes(gate), name)
    }
    // A gate is a pure addition: the push-only and cancellation conditions stay intact.
    for (const { workflow, name, gate: jobGate } of allJobs) {
      if (!gated.has(name)) continue
      const condition = header(workflow, name).match(/^ {4}if: (.+)$/mu)[1]
      assert.ok(condition.includes(jobGate), name)
    }
  })

  it('keeps jobs that run through a skipped dependency from running on a docs-only change', () => {
    for (const { workflow, name, gate: jobGate } of allJobs) {
      const condition = header(workflow, name).match(/^ {4}if: (.+)$/mu)?.[1] ?? ''
      if (!condition.includes('!cancelled()') || aggregates.has(name)) continue
      assert.ok(condition.includes(jobGate), `${name} would run despite skipped needs`)
      // Inside a reusable workflow the route arrives as an input; in the entry workflow the
      // job reads it from the verify job it needs.
      if (workflow === native) {
        assert.ok(needsOf(workflow, name).includes('verify'), `${name} must read the verify route`)
      }
    }
  })
})
