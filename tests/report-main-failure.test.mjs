import assert from 'node:assert/strict'
import { it } from 'node:test'
import { reportMainFailure } from '../scripts/report-main-failure.mjs'

const env = {
  GITHUB_SHA: 'a'.repeat(40),
  GITHUB_RUN_ID: '123',
  GITHUB_RUN_ATTEMPT: '2',
  GITHUB_SERVER_URL: 'https://github.com',
  GITHUB_REPOSITORY: 'example/clients',
}
const url = 'https://github.com/example/clients/actions/runs/123/attempts/2'

function report(issues) {
  const calls = []
  reportMainFailure(env, args => {
    calls.push(args)
    if (args[1] === 'list') return JSON.stringify(issues)
    return ''
  })
  assert.equal(calls.length, 2)
  assert.deepEqual(calls[0], [
    'issue',
    'list',
    '--state',
    'open',
    '--author',
    'github-actions[bot]',
    '--json',
    'number,title',
    '--limit',
    '100',
  ])
  return calls[1]
}

it('opens a report when no open bot issue starts with the exact prefix', () => {
  const args = report([{ number: 1, title: 'Follow-up: Native full suite failed on main' }])
  assert.deepEqual(args.slice(0, 5), [
    'issue',
    'create',
    '--title',
    `Native full suite failed on main at ${env.GITHUB_SHA}`,
    '--body',
  ])
  assert.ok(args[5].includes(url))
})

it('comments on the existing report with the new SHA and run attempt', () => {
  const args = report([
    { number: 1, title: 'Other failure' },
    { number: 42, title: 'Native full suite failed on main at previous' },
  ])
  assert.deepEqual(args.slice(0, 4), ['issue', 'comment', '42', '--body'])
  assert.ok(args[4].includes(env.GITHUB_SHA))
  assert.ok(args[4].includes(url))
})
