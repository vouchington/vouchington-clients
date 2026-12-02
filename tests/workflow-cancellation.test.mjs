import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import { spawnSync } from 'node:child_process'
import { describe, it } from 'node:test'
import { readEntryWorkflow, readReusableWorkflow } from './native-workflows.mjs'
import { jobBlock } from './workflow-job-block.mjs'

const native = readEntryWorkflow()
const android = readReusableWorkflow('native-android')
const dotnetApps = readReusableWorkflow('native-dotnet-apps')
const validate = await readFile(
  new URL('../.github/workflows/validate.yml', import.meta.url),
  'utf8',
)
const command = block => {
  const script = block.match(/        run: \|\n([\s\S]+)/u)?.[1]
  assert.ok(script, 'aggregate must retain its executable result checks')
  return script.replace(/^ {10}/gmu, '')
}
const execute = (script, env) => {
  const result = spawnSync('bash', ['-e', '-o', 'pipefail', '-c', script], {
    env: { ...process.env, ...env },
    encoding: 'utf8',
  })
  assert.ifError(result.error)
  assert.equal(result.signal, null)
  return result.status
}

// Workflow wiring controls only; GitHub owns the Actions runtime semantics.
// Read the real predicate so regressions to always()/success() change these controls.
const statusPredicate = (expression, cancelled, success) => {
  const predicate = expression
    .trim()
    .replace(/^\$\{\{\s*|\s*\}\}$/gu, '')
    .replace(/\s+/gu, '')
    // Main pushes only warm caches; the status predicate that remains is what is under test.
    .replace(/^github\.event_name!='push'&&/u, '')
    // A docs-only change skips the job outright; the status predicate is what is under test.
    .replace(/&&(?:needs\.verify\.outputs|inputs)\.docs-only!='true'$/u, '')
  switch (predicate) {
    case '!cancelled()':
      return !cancelled
    case 'always()':
      return true
    case 'success()':
      return success
    default:
      assert.fail(`unsupported workflow status predicate: ${expression}`)
  }
}
const assertCancellationGate = block => {
  const expression = block.match(/^\s+if: (.+)$/mu)?.[1]
  assert.ok(expression)
  assert.equal(statusPredicate(expression, true, false), false, 'cancelled run must stop')
  assert.equal(statusPredicate(expression, false, false), true, 'real failure must be reported')
  assert.equal(statusPredicate(expression, false, true), true, 'successful run must report')
}

describe('cancellation-aware native reporting', () => {
  for (const [name, workflow] of [
    ['test-swift-android-cookie', android],
    ['tests', native],
    ['dotnet-apps-gate', dotnetApps],
    ['validate', validate],
  ]) {
    it(`${name} respects cancellation while still reporting upstream failure`, () => {
      assertCancellationGate(jobBlock(workflow, name))
    })
  }

  for (const id of ['dotnet-dto-fixture-parity', 'swift-dto-fixture-parity']) {
    it(`${id} avoids running nonessential DTO work after cancellation`, () => {
      const block = native.slice(native.indexOf(`        id: ${id}\n`))
      assert.ok(block.length < native.length)
      assertCancellationGate(block.slice(0, block.indexOf('        run:')))
    })
  }

  it('DTO advisory reports actual failures and skips incomplete outcomes', () => {
    const block = jobBlock(native, 'native-dto-fixture-parity')
    const script = command(block)
    const guard = block.match(/^    if: (.+)$/mu)?.[1]
    const dotnetOutcome = 'needs.dotnet-portable.outputs.dto-fixture-parity-outcome'
    const swiftOutcome = 'needs.test-swift-core.outputs.dto-fixture-parity-outcome'
    assert.equal(
      guard,
      [
        "${{ github.event_name != 'push' && !cancelled() && needs.verify.outputs.docs-only != 'true' &&",
        `(${dotnetOutcome} == 'failure' || ${swiftOutcome} == 'failure' ||`,
        `(${dotnetOutcome} == 'success' && ${swiftOutcome} == 'success')) }}`,
      ].join(' '),
    )
    for (const [dotnet, swift, expected] of [
      ['success', 'success', 0],
      ['failure', '', 1],
      ['', 'failure', 1],
      ['success', 'failure', 1],
      ['', '', 0],
      ['success', 'skipped', 0],
    ]) {
      assert.equal(execute(script, { DOTNET_OUTCOME: dotnet, SWIFT_OUTCOME: swift }), expected)
    }
  })

  it('validate aggregate rejects failure or missing results from every declared dependency', () => {
    const block = jobBlock(validate, 'validate')
    const script = command(block)
    const declared = block
      .match(/    needs: \[(.*?)\]/u)?.[1]
      .split(',')
      .map(name => name.trim())
    assert.ok(declared?.length)
    const mappings = [
      ...block.matchAll(/^          ([A-Z_]+): \$\{\{ needs\.([\w-]+)\.result \}\}$/gmu),
    ]
    assert.deepEqual(mappings.map(match => match[2]).sort(), declared.sort())
    const keys = mappings.map(match => match[1])
    const env = Object.fromEntries(keys.map(key => [key, 'success']))
    assert.equal(execute(script, env), 0)
    for (const key of keys) {
      for (const result of ['failure', 'skipped', 'cancelled', '']) {
        assert.notEqual(execute(script, { ...env, [key]: result }), 0)
      }
    }
  })

  it('Tests preserves strict prerequisites and the docs-only route', () => {
    const block = jobBlock(native, 'tests')
    const script = command(block)
    const dependencies = block.match(/    needs:\n([\s\S]*?)    runs-on:/u)?.[1]
    assert.ok(dependencies)
    const keys = [...dependencies.matchAll(/^      - ([\w-]+)$/gmu)].map(m => m[1])
    assert.ok(keys.length > 0)
    const needs = Object.fromEntries(keys.map(key => [key, { result: 'success' }]))
    const invoke = (results, docs = 'false') =>
      execute(script, { DOCS_ONLY_ROUTE: docs, NEEDS_JSON: JSON.stringify(results) })
    assert.equal(invoke(needs), 0)
    for (const key of keys) {
      for (const result of ['failure', 'skipped', 'cancelled', '']) {
        assert.notEqual(invoke({ ...needs, [key]: { result } }), 0)
      }
    }
  })

  it('the .NET apps gate preserves strict prerequisites and route-gated skips', () => {
    const block = jobBlock(dotnetApps, 'dotnet-apps-gate')
    const script = command(block)
    const dependencies = block.match(/    needs:\n([\s\S]*?)    runs-on:/u)?.[1]
    assert.ok(dependencies)
    const keys = [...dependencies.matchAll(/^      - ([\w-]+)$/gmu)].map(m => m[1])
    assert.deepEqual(
      [...keys].sort(),
      [
        'dotnet-catalyst-gui',
        'dotnet-maui',
        'dotnet-maui-tests',
        'dotnet-windows-image-preview',
        'dotnet-windows-language-model-surface',
        'dotnet-windows-maui',
      ].sort(),
    )
    const needs = Object.fromEntries(keys.map(key => [key, { result: 'success' }]))
    const invoke = (
      results,
      preview = 'true',
      maui = 'true',
      surface = 'true',
      docs = 'false',
      event = 'merge_group',
    ) =>
      execute(script, {
        DOCS_ONLY_ROUTE: docs,
        EVENT_NAME: event,
        NEEDS_JSON: JSON.stringify(results),
        WINDOWS_IMAGE_PREVIEW_ROUTE: preview,
        WINDOWS_LANGUAGE_MODEL_SURFACE_ROUTE: surface,
        WINDOWS_MAUI_ROUTE: maui,
      })
    assert.equal(invoke(needs), 0)
    for (const key of keys) {
      for (const result of ['failure', 'skipped', 'cancelled', '']) {
        assert.notEqual(invoke({ ...needs, [key]: { result } }), 0)
      }
    }
    const optional = {
      ...needs,
      'dotnet-windows-image-preview': { result: 'skipped' },
      'dotnet-windows-language-model-surface': { result: 'skipped' },
      'dotnet-windows-maui': { result: 'skipped' },
    }
    assert.equal(invoke(optional, 'false', 'false', 'false'), 0)
    assert.notEqual(invoke(optional, 'true', 'false', 'false'), 0)
    assert.notEqual(invoke(optional, 'false', 'true', 'false'), 0)
    assert.notEqual(invoke(optional, 'false', 'false', 'true'), 0)
    const prSkip = { ...needs, 'dotnet-maui': { result: 'skipped' } }
    assert.equal(invoke(prSkip, 'true', 'true', 'true', 'false', 'pull_request'), 0)
    assert.notEqual(invoke(prSkip), 0)
  })

  it('the .NET apps gate accepts skipped jobs only for a docs-only route', () => {
    const block = jobBlock(dotnetApps, 'dotnet-apps-gate')
    const script = command(block)
    const dependencies = block.match(/ {4}needs:\n([\s\S]*?) {4}runs-on:/u)?.[1]
    const keys = [...dependencies.matchAll(/^ {6}- ([\w-]+)$/gmu)].map(m => m[1])
    const docs = Object.fromEntries(keys.map(key => [key, { result: 'skipped' }]))
    const invoke = (results, route) =>
      execute(script, {
        DOCS_ONLY_ROUTE: route,
        EVENT_NAME: 'merge_group',
        NEEDS_JSON: JSON.stringify(results),
        WINDOWS_IMAGE_PREVIEW_ROUTE: 'true',
        WINDOWS_LANGUAGE_MODEL_SURFACE_ROUTE: 'true',
        WINDOWS_MAUI_ROUTE: 'true',
      })
    assert.equal(invoke(docs, 'true'), 0)
    for (const route of ['false', '', 'True']) assert.notEqual(invoke(docs, route), 0, route)
    for (const key of keys) {
      for (const result of ['failure', 'cancelled', '']) {
        assert.notEqual(invoke({ ...docs, [key]: { result } }, 'true'), 0, `${key} ${result}`)
      }
    }
  })

  it('Tests accepts skipped native jobs only for a docs-only route', () => {
    const block = jobBlock(native, 'tests')
    const script = command(block)
    const dependencies = block.match(/ {4}needs:\n([\s\S]*?) {4}runs-on:/u)?.[1]
    const keys = [...dependencies.matchAll(/^ {6}- ([\w-]+)$/gmu)].map(m => m[1])
    const required = ['produce', 'verify']
    const docs = Object.fromEntries(
      keys.map(key => [key, { result: required.includes(key) ? 'success' : 'skipped' }]),
    )
    const invoke = (results, route) =>
      execute(script, { DOCS_ONLY_ROUTE: route, NEEDS_JSON: JSON.stringify(results) })
    assert.equal(invoke(docs, 'true'), 0)
    for (const route of ['false', '', 'True']) assert.notEqual(invoke(docs, route), 0, route)
    for (const key of keys) {
      for (const result of ['failure', 'cancelled', '']) {
        assert.notEqual(invoke({ ...docs, [key]: { result } }, 'true'), 0, `${key} ${result}`)
      }
    }
    for (const key of required) {
      assert.notEqual(invoke({ ...docs, [key]: { result: 'skipped' } }, 'true'), 0, key)
    }
    const mixed = Object.fromEntries(keys.map(key => [key, { result: 'success' }]))
    assert.equal(invoke(mixed, 'false'), 0)
  })
})
