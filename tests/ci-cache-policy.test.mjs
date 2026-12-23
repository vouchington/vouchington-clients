import assert from 'node:assert/strict'
import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import test from 'node:test'

const root = new URL('..', import.meta.url).pathname

function workflowFiles(dir) {
  return readdirSync(join(root, dir), { recursive: true, withFileTypes: true })
    .filter(entry => entry.isFile() && /\.ya?ml$/u.test(entry.name))
    .map(entry => join(entry.parentPath, entry.name).slice(root.length))
}

// Every workflow and composite action, so a new file is covered without being listed here.
const files = [...workflowFiles('.github/workflows'), ...workflowFiles('.github/actions')]

function stepContaining(lines, index) {
  let start = index
  while (start > 0 && !/^\s*- /u.test(lines[start])) start -= 1
  return lines.slice(start, index + 1).join('\n')
}

test('no workflow uses the combined cache step, which also saves on pull-request refs', () => {
  const offenders = files.filter(file =>
    /uses: actions\/cache@/u.test(readFileSync(join(root, file), 'utf8')),
  )
  assert.deepEqual(offenders, [])
})

test('every cache restore is a miss on failure, never a job failure', () => {
  const offenders = []
  for (const file of files) {
    const lines = readFileSync(join(root, file), 'utf8').split('\n')
    lines.forEach((line, index) => {
      if (!/uses: actions\/cache\/restore@/u.test(line)) return
      if (!/continue-on-error: true/u.test(stepContaining(lines, index)))
        offenders.push(`${file}:${index + 1}`)
    })
  }
  assert.deepEqual(offenders, [])
})
