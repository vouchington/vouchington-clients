import assert from 'node:assert/strict'
import { isDeepStrictEqual } from 'node:util'
import { notificationCommand } from './catalyst-gui-deadline.mjs'

const headingId = 'notification-preferences-heading'
const fieldNames = {
  engagement: 'is_engagement_emails_enabled',
  news: 'news_digest_frequency',
  moderation: 'is_moderation_emails_enabled',
  community: 'community_digest_frequency',
  cadence: 'moderation_email_cadence',
  days: 'moderation_email_days_of_week',
  time: 'moderation_email_time_of_day',
  timezone: 'moderation_email_timezone',
}

// Mac2 commands: https://appium.github.io/appium-mac2-driver/latest/reference/execute-methods/
export async function assertNotificationControls(request, sessionId, options = {}) {
  if (typeof options.readEvidence !== 'function') throw new Error('readEvidence is required for persisted notification acceptance')
  assert.ok(typeof options.expectedAnnouncement === 'string' && options.expectedAnnouncement.length > 0, 'expectedAnnouncement from generated localization is required')
  assert.ok(typeof options.username === 'string' && options.username.length > 0, 'fixture username is required')
  const now = options.now ?? Date.now
  const sleep = options.sleep ?? (ms => new Promise(resolve => setTimeout(resolve, ms)))
  // The hosted five-minute step also starts two Mac2 sessions and checks the root shell.
  const deadline = now() + (options.timeoutMs ?? 190_000)
  let phase = 'readiness'
  let phaseDeadline = Math.min(deadline, now() + 75_000)
  let operationDeadline = deadline
  const assertDeadline = () => {
    if (now() >= deadline) throw new Error('notification session exceeded its shared deadline')
    if (now() >= phaseDeadline) throw new Error(`notification ${phase} phase exceeded its deadline`)
  }
  const beginPhase = (name, budget) => {
    phase = name
    phaseDeadline = Math.min(deadline, now() + budget)
    assertDeadline()
  }
  const checks = []
  const passed = name => checks.push({ name, status: 'passed' })
  const command = async (method, path, body) => {
    assertDeadline()
    const remaining = Math.min(deadline, phaseDeadline, operationDeadline) - now()
    if (remaining <= 0) throw new Error(`notification ${phase} request deadline expired`)
    const response = await notificationCommand(request, method, `/session/${sessionId}${path}`, body, {
      remaining, phase, checks,
    })
    assertDeadline()
    if (response?.value?.error) throw new Error(`Mac2 ${response.value.error}: ${response.value.message ?? path}`)
    return response?.value
  }
  const poll = async (description, read, accept, budget = 10_000) => {
    const end = Math.min(deadline, phaseDeadline, operationDeadline, now() + budget)
    const previous = operationDeadline
    operationDeadline = end
    try {
      while (now() < end) {
        const result = await read()
        if (now() >= end) break
        if (accept(result)) return result
        const remaining = Math.max(0, end - now())
        if (remaining === 0) break
        await sleep(Math.min(250, remaining))
      }
      throw new Error(`${description} did not settle before the deadline`)
    } finally {
      operationDeadline = previous
    }
  }
  const sectionId = 'notification-preferences-section'
  let section
  const path = (element, suffix) => `/element/${encodeURIComponent(element)}/${suffix}`
  const findOnce = async (id, scope, using) => {
    try {
      const value = await command('POST', scope ? path(scope, 'element') : '/element', { using, value: id })
      return value?.['element-6066-11e4-a52e-4f735466cecf'] ?? value?.ELEMENT
    } catch (error) {
      if (/no such element/iu.test(error.message)) return undefined
      throw error
    }
  }
  const find = (id, scope = section, using = 'accessibility id') =>
    poll(id, () => findOnce(id, scope, using), Boolean)
  const click = element => command('POST', path(element, 'click'), {})
  const attribute = (element, name) => command('GET', path(element, `attribute/${name}`))
  const execute = (script, args) => command('POST', '/execute/sync', { script: `macos: ${script}`, args: [args] })
  const deepLink = route => execute('deepLink', { url: `voucha://my/${route}`, ...(options.bundleId ? { bundleId: options.bundleId } : {}) })
  const report = async () => {
    assertDeadline()
    const value = await options.readEvidence()
    assertDeadline()
    assert.equal(value?.schemaVersion, 5, 'unsupported notification app report')
    assert.ok(value.initialPreferences && Array.isArray(value.patches), 'missing notification app report data')
    return value
  }
  let state
  let patchCount
  const pickerFields = new Set(['news', 'community', 'cadence', 'timezone'])
  // A missing picker PATCH names what the app saw: no close (lost Done), a close
  // with the old value (lost scroll), or a new selection that sent nothing.
  const withPickerEvents = async (error, field, start) => {
    if (pickerFields.has(field)) {
      try {
        // The hosted reader is synchronous; a failed read keeps the original error.
        const latest = await options.readEvidence()
        const events = latest?.pickerEvents?.slice(start).filter(event => event.field === fieldNames[field])
        if (events) error.message += `; picker events: ${JSON.stringify(events)}`
      } catch {
        // Report the PATCH timeout without the diagnostic.
      }
    }
    throw error
  }
  const mutate = async (field, expected, action) => {
    const before = await report()
    assert.equal(before.patches.length, patchCount, 'unexpected or stale PATCH history before gesture')
    const confirmed = await action(before.pickerEvents.length)
    const after = await poll(`${field} persisted PATCH`, report, value => value.patches.length > patchCount)
      .catch(error => withPickerEvents(error, field, before.pickerEvents.length))
    assert.equal(after.patches.length, patchCount + 1, `${field} gesture produced multiple PATCH requests`)
    const patch = after.patches.at(-1)
    const key = fieldNames[field]
    assert.deepEqual(patch.fields, [key], `${field} PATCH must contain exactly its API field`)
    assert.deepEqual(patch.before, state, `${field} PATCH started from stale persisted state`)
    const selected = expected ?? confirmed
    assert.notDeepEqual(selected, state[key], `${field} must persist a new selection`)
    assert.deepEqual(patch.after, { ...state, [key]: selected }, `${field} PATCH changed an unrelated field or failed to persist`)
    state = patch.after
    patchCount += 1
  }
  const controlsMatch = (value, expected) => value.notificationRouteActive === true &&
      value.controls?.ready === true &&
      isDeepStrictEqual(value.controls.preferences, expected) &&
      value.controls.scheduleVisible === expected.is_moderation_emails_enabled &&
      value.controls.daysVisible === (expected.is_moderation_emails_enabled && expected.moderation_email_cadence === 'selected_days')
  const waitControls = () => poll('applied notification controls', report, value => controlsMatch(value, state))
  const exposeHeading = async () => {
    // A fresh section after each route activation bounds every descendant lookup.
    // Verify the heading and acquire its section in one native snapshot.
    section = await find(`//*[@identifier='${sectionId}'][.//*[@identifier='${headingId}']]`, null, 'xpath')
  }
  const toggle = async field => {
    await waitControls()
    const element = await find(`notification-${field}`)
    await mutate(field, !state[fieldNames[field]], () => click(element))
    // Persistence precedes UI synchronization. The app records actual properties
    // after event release; do not snapshot a transitioning control to poll it.
    await waitControls()
  }
  const scrollUp = { script: 'scroll', deltaX: 0, deltaY: 32 }
  const scrollDown = { script: 'scroll', deltaX: 0, deltaY: -32 }
  const pick = async (field, controlId, expected, { script, ...gesture }) => {
    const control = await find(controlId)
    await mutate(field, expected, async start => {
      await click(control)
      const wheel = await find('XCUIElementTypePickerWheel', null, 'class name')
      await execute(script, { elementId: wheel, ...gesture })
      // Resolve only the first matching button. Extra all-elements and
      // displayed queries on the open MAUI sheet exhausted the hosted step.
      const done = await find("amType == 'XCUIElementTypeButton' AND label == 'Done'", null, 'predicate string')
      // A moving UIKit wheel can report a new row while MAUI still holds the saved
      // selection. Done commits the MAUI source, so wait for its callback first.
      let zone
      if (field === 'timezone') {
        zone = await poll('timezone wheel selection', async () => {
          const events = (await report()).pickerEvents.slice(start)
          return events.findLast(event => event.field === fieldNames.timezone && event.kind === 'wheel-ready')?.value
        }, value => typeof value === 'string' && value.length > 0 && value !== state[fieldNames.timezone])
          .catch(error => withPickerEvents(error, field, start))
      }
      assert.equal((await report()).patches.length, patchCount, `${field} saved before picker confirmation`)
      await click(done)
      return zone
    })
    await waitControls()
  }
  const changeTime = async () => {
    const time = await find('notification-time')
    assert.equal(state[fieldNames.time], '09:00', 'fixture must start at 09:00')
    await mutate('time', '10:00', async () => {
      await command('POST', path(time, 'clear'), {})
      await click(time)
      await execute('keys', { keys: ['1', '0', ':', '0', '0'] })
      assert.equal((await report()).patches.length, patchCount, 'time saved before confirmation')
      await click(await find('notification-time-save'))
    })
    await waitControls()
  }
  const assertDispatches = value => {
    assert.ok(Array.isArray(value.activations) && value.activations.length > 0, 'missing canonical route activation')
    for (const activation of value.activations) {
      assert.equal(activation.canonicalPath, '/my/notification-settings')
      const dispatches = value.accessibilityDispatches.filter(item => item.activationId === activation.activationId)
      assert.equal(dispatches.filter(item => item.kind === 'focus' && item.automationId === headingId && item.succeeded === true).length, 1)
      const announcements = dispatches.filter(item => item.kind === 'announcement')
      assert.equal(announcements.length, 1, 'exactly one announcement dispatch is required per activation')
      assert.equal(announcements[0].text, options.expectedAnnouncement, 'announcement dispatch must match generated localization')
    }
  }
  const startup = await poll('notification fixture startup', async () => {
    try { return await report() } catch (error) { if (error.code === 'ENOENT') return undefined; throw error }
  }, Boolean, 75_000)
  assert.equal(startup.activations.length, 0, 'fixture must launch before the notification route is activated')
  await poll('authenticated fixture identity', async () => {
    const identity = await findOnce('auth-session-label', null, 'accessibility id')
    if (!identity) return undefined
    try {
      return await attribute(identity, 'value') || await attribute(identity, 'label')
    } catch (error) {
      // Sign-in can replace the Session page while the native label is queried.
      if (/stale element reference|no such element/iu.test(error.message)) return undefined
      throw error
    }
  }, value => typeof value === 'string' && value.trim().split(/\s+/u).includes(options.username), 75_000)
  assert.equal((await report()).activations.length, 0, 'notification route activated before its deep link')
  await deepLink('notification-settings')
  const initial = await poll('initial canonical notification route activation', report, value =>
    controlsMatch(value, value.initialPreferences) && value.accessibilityDispatches?.some(item => item.kind === 'announcement'), 75_000)
  assert.equal(initial.activations.length, 1, 'initial deep link must activate the route exactly once')
  assertDispatches(initial)
  assert.equal(initial.notificationRouteActive, true, 'initial notification route must be active')
  assert.ok(typeof initial.initialPreferences.moderation_email_timezone === 'string' && initial.initialPreferences.moderation_email_timezone.length > 0, 'canonical fixture must provide a saved timezone')
  assert.equal(initial.patches.length, 0, 'notification load must not mutate saved preferences')
  state = initial.initialPreferences
  patchCount = 0
  await exposeHeading()
  passed('heading-exposed')
  // Mac2 needed 128s just to reach the timezone click in job 161784337219.
  beginPhase('mutations', 165_000)
  await toggle('engagement')
  passed('engagement-mutation-persisted')
  await pick('news', 'notification-news-digest', 'daily', scrollUp)
  passed('news-digest-mutation-persisted')
  await pick('community', 'notification-community-digest', 'daily', scrollUp)
  passed('community-digest-mutation-persisted')
  if (!state.is_moderation_emails_enabled) await toggle('moderation')
  await find('notification-moderation-schedule')
  assert.equal(state[fieldNames.cadence], 'daily', 'fixture must start at daily cadence')
  await pick('cadence', 'notification-cadence', 'selected_days', scrollDown)
  passed('cadence-mutation-persisted')
  const saturday = await find('notification-day-6')
  assert.ok(!state[fieldNames.days].includes(6), 'fixture must start with Saturday unselected')
  await mutate('days', [...state[fieldNames.days], 6], () => click(saturday))
  await waitControls()
  passed('days-mutation-persisted')
  await changeTime()
  passed('time-mutation-persisted')
  // The saved zone is first. Mac2 scroll events sometimes left it selected
  // at both -32 and -96 (#991). Swipe the wheel once since any new zone is valid.
  await pick('timezone', 'notification-timezone', undefined, { script: 'swipe', direction: 'up' })
  passed('timezone-mutation-persisted')
  await toggle('moderation')
  await toggle('moderation')
  passed('moderation-visibility-and-hidden-preservation')
  beginPhase('departure', 10_000)
  await deepLink('preferences')
  // Settings routes share a native page: Mac2 displayed reports existence,
  // not whether the notification section is logically active. Read the app's
  // applied-route audit instead of repeatedly snapshotting a retained heading.
  await poll('departure from notification settings', report, value => value.notificationRouteActive === false)
  beginPhase('return', 10_000)
  await deepLink('notification-settings')
  const activated = await poll('canonical notification route activation', report, value => {
    const latest = value.activations?.at(-1)
    return controlsMatch(value, state) && value.activations.length > initial.activations.length && value.accessibilityDispatches?.some(item => item.activationId === latest.activationId && item.kind === 'announcement')
  })
  await exposeHeading()
  assert.equal(activated.activations.length, initial.activations.length + 1, 'deep link must activate the canonical route exactly once')
  assertDispatches(activated)
  await sleep(250)
  assertDeadline()
  const final = await report()
  assert.equal(final.activations.length, 2, 'notification route must only activate twice')
  assert.ok(controlsMatch(final, state), 'reopened controls must retain the persisted preferences')
  assertDispatches(final)
  assert.equal(final.patches.length, patchCount, 'route activation unexpectedly mutated preferences')
  assertDeadline()
  passed('canonical-route-focus-and-announcement-dispatched')
  return checks
}
