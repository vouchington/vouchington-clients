import { execFileSync } from 'node:child_process'
import { appendFileSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { pathToFileURL } from 'node:url'

function usable(plan) {
  const accounted = new Set()
  for (const { test_file, reasons } of plan.selected_tests ?? []) {
    accounted.add(test_file)
    for (const reason of reasons ?? []) accounted.add(reason.changed_file)
  }
  return (
    plan.fallback_triggered === false &&
    plan.warnings?.length === 0 &&
    plan.changed_files?.length > 0 &&
    plan.selected_tests?.length > 0 &&
    plan.changed_files.every(file => accounted.has(file) || file.startsWith('docs/'))
  )
}

// The planner's execution_targets can cover the entire project even for a small file plan.
// Only pass identifiers to the runner. Never execute commands from the plan.
export function testFilter(plan, framework, scope, read = file => readFileSync(file, 'utf8')) {
  if (!usable(plan)) return ''
  const swift = framework === 'swift'
  const names = new Set()
  for (const { test_file: file, reasons } of plan.selected_tests) {
    if (!resolve(file).startsWith(resolve(scope) + '/') || !file.endsWith(swift ? '.swift' : '.cs'))
      return ''
    const source = read(file)
    // Include every class in a test file, including nonstandard names alongside *Tests.
    // Extra helper names are harmless. Never narrow on a helper alone.
    const declarations = swift
      ? /\b(?:class|extension)\s+(?!\[|func\b|var\b)([^\s:{<]+)/gu
      : /\bclass\s+([^\s:{<(]+)(?=\s*[:{<(])/gu
    const identifiers = [...source.matchAll(declarations)].map(([, name]) =>
      swift ? name.split('.').at(-1) : name,
    )
    if (swift && /@(?:Suite|Test)\b/u.test(source)) return ''
    const hasTest = swift
      ? /\bfunc\s+test|:\s*(?:XCTest\.)?XCTestCase\b/u
      : /\[(?:\w+\.)*\w*(?:Fact|Theory|Test)\b/u
    if (!identifiers.some(name => name.endsWith('Tests')) && !hasTest.test(source)) {
      if (swift && reasons?.length && !plan.changed_files.includes(file)) continue
      return ''
    }
    if (!identifiers.length || identifiers.some(name => !/^[A-Za-z_]\w*$/u.test(name))) return ''
    for (const name of identifiers) names.add(name)
  }
  if (!names.size) return ''
  const filter = swift
    ? `[.](${[...names].join('|')})/`
    : [...names].map(name => `FullyQualifiedName~.${name}.`).join('|')
  return filter.length <= 16000 ? filter : ''
}

export function nativePlan(FRAMEWORK, SCOPE, changes) {
  const output = execFileSync(
    'pnpm',
    [
      'exec',
      'no-mistakes',
      'tests',
      'plan',
      FRAMEWORK,
      '--json',
      '--environment',
      'ci',
      '--full-suite-threshold',
      'off',
      '--report-size-limit',
      'off',
      ...changes,
      '--include-glob',
      SCOPE + '/**',
      '--timeout',
      '45',
      '--lock-timeout',
      '10',
    ],
    { encoding: 'utf8', timeout: 60000, maxBuffer: 1 << 26 },
  )
  return JSON.parse(output)
}

function planRange({ FRAMEWORK, SCOPE, HEAD_SHA }, base) {
  return nativePlan(FRAMEWORK, SCOPE, ['--base', base, '--head', HEAD_SHA])
}

function mainBase(head) {
  return execFileSync('git', ['merge-base', 'origin/main', head], { encoding: 'utf8' }).trim()
}

// The event base can itself be a queue commit. Retain the per-entry selection and
// include everything selected for the combination, including earlier full-suite triggers.
export function select(env, plan = planRange, commonBase = mainBase, read) {
  const { FRAMEWORK, SCOPE, BASE_SHA, HEAD_SHA, GITHUB_EVENT_NAME } = env
  const entry = plan(env, BASE_SHA)
  if (GITHUB_EVENT_NAME === 'merge_group') {
    const base = commonBase(HEAD_SHA)
    if (!/^[a-f0-9]{40}$/u.test(base)) return ''
    if (base !== BASE_SHA) {
      const combined = plan(env, base)
      if (!usable(combined) || !usable(entry)) return ''
      return testFilter(
        {
          ...entry,
          changed_files: [...entry.changed_files, ...combined.changed_files],
          selected_tests: [...entry.selected_tests, ...combined.selected_tests],
        },
        FRAMEWORK,
        SCOPE,
        read,
      )
    }
  }
  return testFilter(entry, FRAMEWORK, SCOPE, read)
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  let filter = ''
  try {
    filter = select(process.env)
  } catch {
    console.warn('::warning::Native test planning failed')
  }
  console.log(filter || 'Running full suite (fallback, empty or uncertain plan)')
  appendFileSync(process.env.GITHUB_ENV, `NATIVE_TEST_FILTER=${filter}\n`)
}
