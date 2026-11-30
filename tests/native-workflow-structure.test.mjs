import assert from 'node:assert/strict'
import { describe, it } from 'node:test'
import {
  jobIds,
  nativeJobBlock,
  nativeWorkflowFiles,
  readEntryWorkflow,
  readReusableWorkflow,
  readWorkflowFile,
  reusableWorkflowFiles,
} from './native-workflows.mjs'
import { jobBlock } from './workflow-job-block.mjs'

const entry = readEntryWorkflow()
const levels = { none: 0, read: 1, write: 2 }

// A job's `key:` header lines, up to its `steps:` (or the whole block for a caller job).
const header = block => block.split('\n    steps:')[0]

// `permissions:` entries as { scope: level } from a block at the given indent.
function permissionsOf(text, indent) {
  const pad = ' '.repeat(indent)
  if (new RegExp(`^${pad}permissions: \\{\\}$`, 'mu').test(text)) return {}
  const body = new RegExp(`^${pad}permissions:\\n((?:${pad} {2}[\\w-]+: \\w+\\n?)+)`, 'mu').exec(
    text,
  )
  if (body === null) return null
  return Object.fromEntries(
    [...body[1].matchAll(/([\w-]+): (\w+)/gu)].map(match => [match[1], match[2]]),
  )
}

// Entry jobs that call a reusable workflow: id -> { file, inputs, permissions, block }.
const callers = Object.fromEntries(
  jobIds(entry)
    .map(id => [id, jobBlock(entry, id)])
    .filter(([, block]) => /^ {4}uses: /mu.test(block))
    .map(([id, block]) => {
      const file = /^ {4}uses: \.\/\.github\/workflows\/([\w-]+\.yml)$/mu.exec(block)?.[1]
      const withBlock = /^ {4}with:\n((?: {6}[\w-]+: .+\n?)+)/mu.exec(block)?.[1] ?? ''
      return [
        id,
        {
          block,
          file,
          inputs: Object.fromEntries(
            [...withBlock.matchAll(/^ {6}([\w-]+): (.+)$/gmu)].map(match => [match[1], match[2]]),
          ),
          permissions: permissionsOf(block, 4),
        },
      ]
    }),
)

const declaredInputs = workflow => {
  const section = /^ {4}inputs:\n((?: {6,}.*\n?)+)/mu.exec(workflow)?.[1] ?? ''
  return Object.fromEntries(
    [...section.matchAll(/^ {6}([\w-]+):\n((?: {8}.+\n?)+)/gmu)].map(match => [match[1], match[2]]),
  )
}
const usedInputs = workflow =>
  new Set([...workflow.matchAll(/\binputs\.([\w-]+)/gu)].map(match => match[1]))

describe('native workflow structure', () => {
  it('splits the platform groups into one reusable workflow per caller job', () => {
    assert.deepEqual(Object.keys(callers).sort(), [
      'android',
      'apple-apps',
      'dotnet-apps',
      'swift-periphery',
      'swift-ui',
    ])
    assert.deepEqual(
      Object.values(callers)
        .map(caller => caller.file)
        .sort(),
      [...reusableWorkflowFiles].sort(),
    )
    for (const [id, caller] of Object.entries(callers)) {
      assert.match(caller.block, /^ {4}needs: verify$/mu, `${id} must wait for verify`)
      // Each caller runs only when the candidate diff can affect its group (native-group-routing.mjs).
      assert.match(
        caller.block,
        new RegExp(
          `^ {4}if: \\$\\{\\{ needs\\.verify\\.outputs\\.route-${id} == 'true' \\}\\}$`,
          'mu',
        ),
        `${id} must run only on its own route`,
      )
    }
  })

  it('keeps the entry workflow jobs that gate and feed the groups', () => {
    for (const job of [
      'produce',
      'verify',
      'dotnet-portable',
      'test-swift-core-linux',
      'test-swift-core',
      'native-dto-fixture-parity',
      'swift-patch-coverage',
      'tests',
    ]) {
      assert.ok(jobIds(entry).includes(job), `${job} stays in the entry workflow`)
    }
    assert.match(jobBlock(entry, 'tests'), /^ {4}name: Tests$/mu)
  })

  for (const file of reusableWorkflowFiles) {
    describe(file, () => {
      const workflow = readReusableWorkflow(file)
      const caller = Object.values(callers).find(item => item.file === file)

      it('is callable and only callable', () => {
        const on = /^on:\n((?: {2,}.*\n|\n)+)/mu.exec(workflow)?.[1] ?? ''
        assert.deepEqual(
          [...on.matchAll(/^ {2}([\w_]+):/gmu)].map(match => match[1]),
          ['workflow_call'],
        )
      })

      it('is called with exactly the inputs it declares', () => {
        const declared = declaredInputs(workflow)
        assert.ok(Object.keys(declared).length > 0, 'the workflow declares its inputs')
        assert.deepEqual(Object.keys(caller.inputs).sort(), Object.keys(declared).sort())
        for (const [name, definition] of Object.entries(declared)) {
          assert.match(definition, /^ {8}required: true$/mu, name)
          assert.match(definition, /^ {8}type: string$/mu, name)
          const expected =
            name === 'verify-result'
              ? '${{ needs.verify.result }}'
              : `\${{ needs.verify.outputs.${name} }}`
          assert.equal(caller.inputs[name], expected, name)
        }
        for (const name of usedInputs(workflow)) {
          assert.ok(name in declared, `${name} is read but not declared`)
        }
        for (const name of Object.keys(declared)) {
          assert.ok(usedInputs(workflow).has(name), `${name} is declared but never read`)
        }
      })

      it('only passes verify outputs that the verify job produces', () => {
        const outputs = /^ {4}outputs:\n((?: {6}.+\n?)+)/mu.exec(jobBlock(entry, 'verify'))[1]
        const produced = new Set([...outputs.matchAll(/^ {6}([\w-]+):/gmu)].map(match => match[1]))
        for (const [name, value] of Object.entries(caller.inputs)) {
          const output = /needs\.verify\.outputs\.([\w-]+)/u.exec(value)?.[1]
          if (output !== undefined) assert.ok(produced.has(output), name)
        }
      })

      it('never reads the verify job or secrets that it does not receive', () => {
        assert.doesNotMatch(workflow, /needs\.verify/u)
        assert.doesNotMatch(workflow, /^ {4}needs:.*\bverify\b/mu)
        assert.doesNotMatch(workflow, /secrets\./u)
        assert.doesNotMatch(workflow, /^ {4}secrets:/mu)
        assert.doesNotMatch(caller.block, /secrets/u)
      })

      it('grants no job more than its caller does', () => {
        const grant = caller.permissions
        assert.ok(grant, 'the caller must declare permissions')
        const workflowLevel = permissionsOf(workflow, 0)
        assert.ok(workflowLevel, 'the reusable workflow declares its default permissions')
        const requested = [
          workflowLevel,
          ...jobIds(workflow).map(id => permissionsOf(header(jobBlock(workflow, id)), 4)),
        ].filter(Boolean)
        for (const permissions of requested) {
          for (const [scope, level] of Object.entries(permissions)) {
            assert.ok(
              levels[level] <= levels[grant[scope] ?? 'none'],
              `${file} requests ${scope}: ${level}, above its caller`,
            )
          }
        }
      })

      it('keeps every moved job id unique across the native workflows', () => {
        for (const id of jobIds(workflow)) {
          const owners = nativeWorkflowFiles.filter(other =>
            jobIds(readWorkflowFile(other)).includes(id),
          )
          assert.deepEqual(owners, [file], id)
        }
      })
    })
  }

  it('makes the Tests gate require every caller and no moved job directly', () => {
    const tests = jobBlock(entry, 'tests')
    const needs = /^ {4}needs:\n((?: {6}- [\w-]+\n)+)/mu.exec(tests)[1]
    const listed = [...needs.matchAll(/- ([\w-]+)/gu)].map(match => match[1])
    for (const id of Object.keys(callers)) assert.ok(listed.includes(id), id)
    const entryJobs = new Set(jobIds(entry))
    for (const id of listed) assert.ok(entryJobs.has(id), `${id} is not an entry-workflow job`)
  })

  it('exposes the Swift UI artifact attempt that patch coverage downloads', () => {
    const ui = readReusableWorkflow('native-swift-ui.yml')
    assert.match(
      ui,
      /^ {4}outputs:\n {6}artifact-attempt:\n(?: {8}.+\n)*? {8}value: \$\{\{ jobs\.test-swift-ui\.outputs\.artifact-attempt \}\}$/mu,
    )
    const coverage = jobBlock(entry, 'swift-patch-coverage')
    assert.match(coverage, /^ {4}needs: \[verify, test-swift-core, swift-ui\]$/mu)
    assert.match(
      coverage,
      /swift-ui-lcov-\$\{\{ github\.run_id \}\}-\$\{\{ needs\.swift-ui\.outputs\.artifact-attempt \}\}/u,
    )
    assert.doesNotMatch(coverage, /needs\.test-swift-ui/u)
  })

  it('keeps the .NET apps gate able to fail a wrongly skipped job', () => {
    const gate = nativeJobBlock('dotnet-apps-gate')
    assert.match(gate, /^ {4}if: \$\{\{ github\.event_name != 'push' && !cancelled\(\) \}\}$/mu)
    assert.match(gate, /^ {4}permissions: \{\}$/mu)
    const needs = /^ {4}needs:\n((?: {6}- [\w-]+\n)+)/mu.exec(gate)[1]
    const gated = [...needs.matchAll(/- ([\w-]+)/gu)].map(match => match[1]).sort()
    const dotnetJobs = jobIds(readReusableWorkflow('native-dotnet-apps.yml'))
      .filter(id => id !== 'dotnet-apps-gate')
      .sort()
    assert.deepEqual(gated, dotnetJobs)
    for (const route of [
      'windows-image-preview',
      'windows-language-model-surface',
      'windows-maui',
    ]) {
      assert.ok(gate.includes(`\${{ inputs.${route} }}`), route)
    }
  })

  it('lets a moved job skip only on a push or a docs-only route outside .NET', () => {
    // The Tests gate no longer sees these jobs one by one: their caller is green when they skip.
    // A skip is therefore safe only when the job's own condition can skip nothing else.
    const allowed = /^(?:github\.event_name != 'push'|!cancelled\(\)|inputs\.docs-only != 'true')$/u
    for (const file of reusableWorkflowFiles.filter(name => name !== 'native-dotnet-apps.yml')) {
      const workflow = readReusableWorkflow(file)
      for (const id of jobIds(workflow)) {
        const condition = /^ {4}if: \$\{\{ (.+) \}\}$/mu.exec(header(jobBlock(workflow, id)))?.[1]
        if (condition === undefined) continue
        for (const term of condition.split(' && ')) {
          assert.match(term, allowed, `${id} may skip for an unrecognised reason: ${term}`)
        }
      }
    }
  })
})
