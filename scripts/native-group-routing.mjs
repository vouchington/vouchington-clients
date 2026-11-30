import { resolve } from 'node:path'
import { runChangedFileRoute, writeRoute } from './changed-file-route.mjs'
import { isDocsOnly } from './docs-only-routing.mjs'
import { nativeGroups, routeRules } from './native-group-route-rules.mjs'

export { nativeGroups }

const matchesPattern = (path, pattern) =>
  pattern.endsWith('/') || pattern.endsWith('-') ? path.startsWith(pattern) : path === pattern

// Markdown anywhere and everything under docs/ is read by no native job (see docs-only-routing).
export function groupsForPath(path) {
  if (isDocsOnly([path])) return []
  const rule = routeRules.find(candidate =>
    candidate.paths.some(pattern => matchesPattern(path, pattern)),
  )
  return rule === undefined ? nativeGroups : rule.groups
}

// Output key per group, in the shape the verify job exposes.
export const routeOutputKey = group => `route-${group}`

const routeOutputs = selected =>
  Object.fromEntries(nativeGroups.map(group => [routeOutputKey(group), selected.has(group)]))

export const allGroupsRoute = Object.freeze(routeOutputs(new Set(nativeGroups)))

// A push to main warms caches, so every group runs. An empty diff is anomalous, so it also runs
// everything. Otherwise a group runs when any changed path selects it.
export function routeNativeGroups(paths, eventName) {
  if (eventName === 'push' || paths.length === 0) return { ...allGroupsRoute }
  return routeOutputs(new Set(paths.flatMap(groupsForPath)))
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  const logLabel = 'Native group changed-file route'
  try {
    runChangedFileRoute({
      repositoryRoot: resolve(import.meta.dirname, '..'),
      select: paths => routeNativeGroups(paths, process.env.EVENT_NAME),
      logLabel,
      fallback: { ...allGroupsRoute },
    })
  } catch (error) {
    // Fail safe: malformed or missing arguments run every group instead of failing verify.
    writeRoute(logLabel, allGroupsRoute, ` (route unavailable: ${error.message})`)
  }
}
