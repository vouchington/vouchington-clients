import { execFileSync } from 'node:child_process'
import { appendFileSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { pathToFileURL } from 'node:url'

// The planner's execution_targets can cover the entire project even for a small file plan.
// Only pass identifiers to the runner. Never execute commands from the plan.
export function testFilter(plan, framework, scope, read = file => readFileSync(file, 'utf8')) {
  if (
    plan.fallback_triggered !== false ||
    plan.warnings?.length !== 0 ||
    !plan.changed_files?.length ||
    !plan.selected_tests?.length
  )
    return ''
  const swift = framework === 'swift'
  const names = new Set()
  for (const { test_file: file, reasons } of plan.selected_tests) {
    if (!resolve(file).startsWith(resolve(scope) + '/') || !file.endsWith(swift ? '.swift' : '.cs'))
      return ''
    const source = read(file)
    const declarations = swift
      ? /\b(?:class|extension)\s+([A-Za-z_]\w*Tests)\b/gu
      : /\bclass\s+([A-Za-z_]\w*Tests)\b/gu
    const matches = [...source.matchAll(declarations)]
    if (!matches.length) {
      // Sampling also picks non-test support files. A changed or impacted helper is uncertain.
      if (
        reasons?.length &&
        reasons.every(r => r.changed_file === '*sample*') &&
        !/\bfunc\s+test|@Test|\[(?:Fact|Theory|Test)/u.test(source)
      )
        continue
      return ''
    }
    for (const [, name] of matches) names.add(name)
  }
  if (!names.size) return ''
  const filter = swift
    ? `[.](${[...names].join('|')})/`
    : [...names].map(name => `FullyQualifiedName~.${name}.`).join('|')
  return filter.length <= 16000 ? filter : ''
}

function select({ FRAMEWORK, SCOPE, BASE_SHA, HEAD_SHA }) {
  const output = execFileSync(
    'pnpm',
    [
      'exec',
      'no-mistakes',
      'tests',
      'plan',
      FRAMEWORK,
      '--json',
      '--base',
      BASE_SHA,
      '--head',
      HEAD_SHA,
      '--include-glob',
      SCOPE + '/**',
      '--timeout',
      '45',
      '--lock-timeout',
      '10',
    ],
    { encoding: 'utf8', timeout: 60000, maxBuffer: 1 << 26 },
  )
  return testFilter(JSON.parse(output), FRAMEWORK, SCOPE)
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
