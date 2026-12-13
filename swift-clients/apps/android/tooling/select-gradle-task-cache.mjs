import { createHash } from 'node:crypto'
import { appendFileSync } from 'node:fs'
import { isAbsolute } from 'node:path'
import { pathToFileURL } from 'node:url'

const digest = /^[0-9a-f]{64}$/u
const runnerPart = /^[A-Za-z0-9._-]+$/u

export function selectGradleTaskCache(env, path) {
  if (!isAbsolute(path) || /[\r\n\0]/u.test(path)) {
    throw new Error('Gradle task-output cache requires a single absolute path')
  }
  if (!runnerPart.test(env.RUNNER_OS ?? '') || !runnerPart.test(env.RUNNER_ARCH ?? '')) {
    throw new Error('Runner OS and architecture are required for Gradle task-output cache')
  }
  if (!digest.test(env.TASK_CACHE_CONFIG_HASH ?? '') || !digest.test(env.TASK_CACHE_INPUT_HASH ?? '')) {
    throw new Error('Gradle task-output cache requires verified config and input hashes')
  }
  if (!['app', 'kotlin-libraries'].includes(env.TASK_CACHE_KIND)) {
    throw new Error('Gradle task-output cache requires an app or kotlin-libraries kind')
  }
  const pathHash = createHash('sha256').update(path).digest('hex')
  const prefix = `${env.RUNNER_OS}-${env.RUNNER_ARCH}-android-gradle-tasks-v1-${pathHash}-${env.TASK_CACHE_CONFIG_HASH}-`
  if (
    env.GITHUB_EVENT_NAME !== 'pull_request' &&
    env.GITHUB_EVENT_NAME !== 'merge_group' &&
    !(env.GITHUB_EVENT_NAME === 'push' && env.GITHUB_REF === 'refs/heads/main')
  ) {
    throw new Error('Gradle task-output cache only accepts pull requests, merge groups, or main pushes')
  }
  return {
    path,
    pathHash,
    cacheKey: `${prefix}${env.TASK_CACHE_INPUT_HASH}-${env.TASK_CACHE_KIND}`,
    compatiblePrefix: prefix,
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [, , path, output] = process.argv
  if (!output) throw new Error('Pass selected Gradle cache path and GITHUB_OUTPUT')
  const selected = selectGradleTaskCache(process.env, path)
  appendFileSync(
    output,
    `path=${selected.path}\npath-hash=${selected.pathHash}\ncache-key=${selected.cacheKey}\ncompatible-prefix=${selected.compatiblePrefix}\n`,
  )
}
