import assert from 'node:assert/strict'
import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import test from 'node:test'

const root = new URL('..', import.meta.url).pathname

function yamlFiles(dir) {
  return readdirSync(join(root, dir), { recursive: true, withFileTypes: true })
    .filter(entry => entry.isFile() && /\.ya?ml$/u.test(entry.name))
    .map(entry => join(entry.parentPath, entry.name).slice(root.length))
}

// Every workflow and composite action, so a new file is covered without being listed here.
const files = [...yamlFiles('.github/workflows'), ...yamlFiles('.github/actions')]

// Each step of a file as text, without comment lines, so a commented-out key never counts.
function steps(file) {
  const lines = readFileSync(join(root, file), 'utf8')
    .split('\n')
    .map(line => (/^\s*#/u.test(line) ? '' : line))
  const found = []
  lines.forEach((line, index) => {
    const start = /^(\s*)- /u.exec(line)
    if (!start) return
    const indent = start[1].length
    let end = index + 1
    while (end < lines.length) {
      const next = /^(\s*)\S/u.exec(lines[end])
      if (next && next[1].length <= indent) break
      end += 1
    }
    found.push({ file, line: index + 1, text: lines.slice(index, end).join('\n') })
  })
  return found
}

const allSteps = files.flatMap(steps)
const usesAction = (step, action) =>
  new RegExp(`\\buses:\\s*["']?actions/${action}@`, 'u').test(step.text)
const where = step => `${step.file}:${step.line}`
const condition = step => /\n\s*if:\s*(.*)/u.exec(step.text)?.[1] ?? ''
// An || could let a non-main event through, so it never counts as main-only.
const mainOnly = text => text.includes("github.ref == 'refs/heads/main'") && !text.includes('||')

test('no workflow uses the combined cache step, which also saves on pull-request refs', () => {
  assert.deepEqual(allSteps.filter(step => usesAction(step, 'cache')).map(where), [])
})

test('every cache restore is a miss on failure, never a job failure', () => {
  const offenders = allSteps
    .filter(step => usesAction(step, 'cache/restore'))
    .filter(step => !/\n\s*continue-on-error:\s*true\b/u.test(step.text))
  assert.deepEqual(offenders.map(where), [])
})

test('every cache save runs only from main', () => {
  const offenders = allSteps
    .filter(step => usesAction(step, 'cache/save'))
    .filter(step => {
      const gate = condition(step)
      if (mainOnly(gate)) return false
      // A composite's save-cache input: each caller must pass a main-only expression or false.
      if (gate.includes('inputs.save-cache')) return false
      // A save gated on an earlier step's output: that step must itself run only from main.
      const id = /steps\.([\w-]+)\.outputs\.save\b/u.exec(gate)?.[1]
      const gating = id && allSteps.find(s => s.file === step.file && s.text.includes(`id: ${id}`))
      return !(gating && mainOnly(condition(gating)))
    })
  assert.deepEqual(offenders.map(where), [])

  // Composites whose save depends only on the input leave the main-only check to each caller.
  const inputGated = allSteps
    .filter(step => usesAction(step, 'cache/save'))
    .filter(step => condition(step).includes('inputs.save-cache') && !mainOnly(condition(step)))
    .map(step => step.file.split('/').at(-2))
  const callers = allSteps.flatMap(step => {
    const action = /uses:\s*\.\/\.github\/actions\/([\w-]+)/u.exec(step.text)?.[1]
    const value = /\n\s*save-cache:\s*(.*)/u.exec(step.text)?.[1]
    return inputGated.includes(action) && value !== undefined ? [{ step, value }] : []
  })
  const safeValue = value => /^'?false'?$/u.test(value) || mainOnly(value)
  const unsafe = callers.filter(({ value }) => !safeValue(value))
  assert.deepEqual(
    unsafe.map(({ step }) => where(step)),
    [],
  )
  // A caller that omits save-cache gets the composite's default.
  for (const action of new Set(inputGated)) {
    const definition = readFileSync(join(root, '.github/actions', action, 'action.yml'), 'utf8')
    const fallback = /\n {2}save-cache:\n(?: {4}.*\n)*? {4}default:\s*(.*)/u.exec(definition)?.[1]
    assert.ok(fallback !== undefined && safeValue(fallback), `${action} save-cache default is safe`)
  }
})

test('callers of one platform share a Swift package clones path, so they share one cache entry', () => {
  // actions/cache versions an entry by its path: two paths for one key are two entries.
  const byPlatform = new Map()
  for (const step of allSteps.filter(s => s.text.includes('actions/resolve-swift-packages'))) {
    const platform = /\n\s*platform:\s*(\S+)/u.exec(step.text)?.[1]
    const clones = /\n\s*clones-dir:\s*(.+)/u.exec(step.text)?.[1]?.trim()
    assert.ok(platform && clones, `${where(step)} passes platform and clones-dir`)
    byPlatform.set(platform, [...(byPlatform.get(platform) ?? []), clones])
  }
  assert.ok(byPlatform.size > 0, 'found no resolve-swift-packages callers')
  for (const [platform, paths] of byPlatform) {
    assert.equal(
      new Set(paths).size,
      1,
      `${platform} callers use ${[...new Set(paths)].join(', ')}`,
    )
  }
})

test('every workflow cache restore has a step timeout, so a hung restore cannot hold the job', () => {
  // A composite's inner steps cannot carry one; the next test covers the steps that call them.
  const offenders = allSteps
    .filter(step => step.file.startsWith('.github/workflows/'))
    .filter(step => usesAction(step, 'cache/restore'))
    .filter(step => !/\n\s*timeout-minutes:\s*\d+/u.test(step.text))
  assert.deepEqual(offenders.map(where), [])
})

// Composites that contain a cache restore, directly or through another local composite.
function restoringComposites() {
  const composites = new Map(
    readdirSync(join(root, '.github/actions'), { withFileTypes: true })
      .filter(entry => entry.isDirectory())
      .map(entry => {
        const text = readFileSync(join(root, '.github/actions', entry.name, 'action.yml'), 'utf8')
        const code = text.replace(/^\s*#.*$/gmu, '')
        return [
          entry.name,
          {
            restores: /\buses:\s*["']?actions\/cache\/restore@/u.test(code),
            calls: [...code.matchAll(/\buses:\s*["']?\.\/\.github\/actions\/([\w-]+)/gu)].map(
              match => match[1],
            ),
          },
        ]
      }),
  )
  const found = new Set([...composites].filter(([, value]) => value.restores).map(([name]) => name))
  for (let grew = true; grew;) {
    grew = false
    for (const [name, { calls }] of composites) {
      if (!found.has(name) && calls.some(call => found.has(call))) {
        found.add(name)
        grew = true
      }
    }
  }
  return found
}

test('every workflow step that calls a composite with a cache restore has a step timeout', () => {
  // A composite cannot set timeout-minutes on its inner restore step, so its caller must bound it.
  const composites = restoringComposites()
  assert.ok(composites.size > 0, 'found no composite with a cache restore')
  const offenders = allSteps
    .filter(step => step.file.startsWith('.github/workflows/'))
    .filter(step => {
      const action = /\buses:\s*["']?\.\/\.github\/actions\/([\w-]+)/u.exec(step.text)?.[1]
      return action !== undefined && composites.has(action)
    })
    .filter(step => !/\n\s*timeout-minutes:\s*\d+/u.test(step.text))
  assert.deepEqual(offenders.map(where), [])
})
