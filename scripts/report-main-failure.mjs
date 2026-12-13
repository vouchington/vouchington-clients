import { execFileSync } from 'node:child_process'

const prefix = 'Native full suite failed on main'

export function reportMainFailure(env, gh) {
  const { GITHUB_SHA: sha, GITHUB_RUN_ID: run, GITHUB_RUN_ATTEMPT: attempt } = env
  const url = `${env.GITHUB_SERVER_URL}/${env.GITHUB_REPOSITORY}/actions/runs/${run}/attempts/${attempt}`
  const link = `[run ${run}, attempt ${attempt}](${url})`
  // The displayed app/github-actions author is not the login used by the createdBy filter.
  const issues = JSON.parse(
    gh([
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
    ]),
  )
  const existing = issues.find(issue => issue.title.startsWith(prefix))
  if (existing) {
    return gh([
      'issue',
      'comment',
      String(existing.number),
      '--body',
      `Failed again at ${sha}. Investigate ${link}.`,
    ])
  }
  return gh([
    'issue',
    'create',
    '--title',
    `${prefix} at ${sha}`,
    '--body',
    `Investigate ${link}. Check the range since the last green main run for missed tests and add a planner regression case if confirmed.`,
  ])
}

if (import.meta.main) {
  console.log(
    reportMainFailure(process.env, args => execFileSync('gh', args, { encoding: 'utf8' })),
  )
}
