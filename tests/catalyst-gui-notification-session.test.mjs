import assert from 'node:assert/strict'
import { describe, it } from 'node:test'

import { assertNotificationControls } from '../dotnet-clients/tooling/catalyst-gui-notification-session.mjs'
import { nativeSession } from './catalyst-gui-notification-driver.mjs'
import { validateNotificationAppEvidence } from '../scripts/catalyst-notification-app-evidence.mjs'

const sectionWithHeading =
  "//*[@identifier='notification-preferences-section'][.//*[@identifier='notification-preferences-heading']]"

describe('notification Mac2 native gestures and persisted acceptance', () => {
  it('rejects a PATCH for the first hour digit', async () => {
    await assert.rejects(
      nativeSession({ persistWhileTyping: true }).run(),
      /time saved before confirmation/u,
    )
  })

  it('drives all eight controls and audits each exact PATCH', async () => {
    const session = nativeSession()
    const checks = await session.run()
    assert.deepEqual(
      checks.map(check => check.name),
      [
        'heading-exposed',
        'engagement-mutation-persisted',
        'news-digest-mutation-persisted',
        'community-digest-mutation-persisted',
        'cadence-mutation-persisted',
        'days-mutation-persisted',
        'time-mutation-persisted',
        'timezone-mutation-persisted',
        'moderation-visibility-and-hidden-preservation',
        'canonical-route-focus-and-announcement-dispatched',
      ],
    )
    assert.ok(checks.every(check => check.status === 'passed'))
    validateNotificationAppEvidence(session.evidence, {
      preferences: session.evidence.initialPreferences,
      announcement: 'Notification settings opened',
    })
    assert.deepEqual(
      session.calls
        .filter(call => call.body?.script === 'macos: deepLink')
        .map(call => call.body.args[0].url),
      [
        'voucha://my/notification-settings',
        'voucha://my/preferences',
        'voucha://my/notification-settings',
      ],
    )
  })
  it('supports saved disabled moderation without losing any schedule values', async () => {
    const preferences = nativeSession().evidence.initialPreferences
    preferences.is_moderation_emails_enabled = false
    const session = nativeSession({}, { preferences })
    await session.run()
    validateNotificationAppEvidence(session.evidence, {
      preferences,
      announcement: 'Notification settings opened',
    })
    assert.equal(session.evidence.patches.length, 10)
  })
  it('queries the native wheel and Done button once per sheet', async () => {
    const session = nativeSession()
    await session.run()
    const wheels = session.calls.filter(call => call.body?.value === 'XCUIElementTypePickerWheel')
    assert.equal(wheels.length, 4)
    for (const wheel of wheels) {
      const next = session.calls.indexOf(wheel) + 1
      assert.equal(
        session.calls[next].body.script,
        wheel === wheels.at(-1) ? 'macos: swipe' : 'macos: scroll',
      )
      assert.equal(session.calls[next + 1].body.using, 'predicate string')
      assert.ok(session.calls[next + 2].url.endsWith('/picker-done/click'))
    }
  })
  it('waits for the MAUI selection after a single timezone swipe before confirming', async () => {
    const session = nativeSession({ timezoneSelectionReads: 3 })
    await session.run()
    assert.equal(session.calls.filter(call => call.body?.script === 'macos: swipe').length, 1)
    assert.equal(
      session.evidence.patches.filter(patch => patch.fields.includes('moderation_email_timezone'))
        .length,
      1,
    )
  })
  it('rejects a timezone PATCH for a different zone than the accepted wheel row', async () => {
    const session = nativeSession()
    await assert.rejects(
      session.run({
        readEvidence: () => {
          const report = session.readEvidence()
          const ready = report.pickerEvents.find(event => event.kind === 'wheel-ready')
          if (ready) ready.value = 'UTC'
          return report
        },
      }),
      /timezone PATCH changed an unrelated field or failed to persist/u,
    )
  })
  it('does not confirm a timezone wheel that never delivered its selection', async () => {
    const session = nativeSession({ timezoneSelectionReads: Infinity })
    session.evidence.pickerEvents.push({
      field: 'moderation_email_timezone',
      kind: 'wheel-ready',
      value: 'UTC',
    })
    await assert.rejects(session.run(), /timezone wheel selection did not settle/u)
    assert.equal(session.calls.filter(call => call.url.endsWith('/picker-done/click')).length, 3)
  })
  it('rejects a save caused by scrolling before clicking Done', async () => {
    const session = nativeSession({ persistWhileScrolling: true })
    await assert.rejects(session.run(), /news saved before picker confirmation/u)
    assert.ok(!session.calls.some(call => call.url.endsWith('/picker-done/click')))
  })
  for (const [fault, message] of [
    [{ stale: true }, /stale element reference/u],
    [{ unsupported: true }, /Mac2 unknown command/u],
    [{ wrongField: true }, /exactly its API field/u],
    [{ corruptUnrelated: true }, /changed an unrelated field/u],
    [{ hiddenScheduleVisible: true }, /applied notification controls did not settle/u],
    [{ hiddenSelectedDays: true }, /applied notification controls did not settle/u],
    [{ staleTimeOnReturn: true }, /canonical notification route activation did not settle/u],
    [
      { lostPickerScroll: 'news_digest_frequency' },
      /news persisted PATCH did not settle before the deadline; picker events: \[\{"field":"news_digest_frequency","kind":"closed","value":"weekly"\}\]$/u,
    ],
    [
      { lostPickerScroll: 'moderation_email_timezone' },
      /timezone persisted PATCH did not settle before the deadline; picker events: \[\{"field":"moderation_email_timezone","kind":"wheel-ready","value":"Africa\/Addis_Ababa"\},\{"field":"moderation_email_timezone","kind":"closed","value":"America\/Los_Angeles"\}\]$/u,
    ],
    [{ noDeparture: true }, /departure from notification settings did not settle/u],
    [{ duplicate: true }, /multiple PATCH requests/u],
    [{ noPatch: true }, /engagement persisted PATCH did not settle/u],
    [{ focusFailure: true }, /Expected values to be strictly equal/u],
    [{ wrongAnnouncement: true }, /generated localization/u],
    [{ duplicateAnnouncement: true }, /exactly one announcement/u],
  ]) {
    it(`fails closed for ${JSON.stringify(fault)}`, async () => {
      await assert.rejects(nativeSession(fault).run(), message)
    })
  }
  it('retries only a transient missing native element during initial load', async () => {
    const session = nativeSession({ missingOnce: true })
    assert.equal((await session.run()).length, 10)
    const attempts = session.calls.filter(call => call.body?.value === sectionWithHeading)
    assert.equal(attempts.length, 3)
    assert.ok(attempts.every(call => call.url === '/session/native/element'))
  })
  it('requires a persisted report instead of accepting clicks alone', async () => {
    await assert.rejects(
      nativeSession().run({ readEvidence: undefined }),
      /readEvidence is required/u,
    )
  })
  it('reacquires the live session label when authentication rebuilds the shell', async () => {
    const session = nativeSession({ replaceSessionLabel: true })
    await session.run()
    assert.ok(session.calls.some(call => call.url.endsWith('/identity-2/attribute/value')))
    assert.equal(session.evidence.activations.length, 2)
  })
  it('uses one session budget instead of adding startup waits for every control', async () => {
    await assert.rejects(nativeSession({ noPatch: true }).run({ timeoutMs: 500 }), /deadline/u)
  })
  it('rejects an unknown report schema before sending any mutation gesture', async () => {
    const session = nativeSession()
    await assert.rejects(
      session.run({ readEvidence: async () => ({ schemaVersion: 1 }) }),
      /unsupported notification app report/u,
    )
    assert.equal(
      session.calls.some(call => call.url.endsWith('/click')),
      false,
    )
  })
})

// A completed HTTP response cannot turn an expired session into passing evidence.
it('cancels in-flight native requests and rejects a response that arrives past the budget', async () => {
  const session = nativeSession()
  let clock = 0
  let signal
  await assert.rejects(
    assertNotificationControls(
      async (...args) => {
        signal = args[3].signal
        const result = await session.request(...args)
        clock = 501
        return result
      },
      'native',
      {
        readEvidence: async () => session.evidence,
        expectedAnnouncement: 'Notification settings opened',
        username: 'alice',
        now: () => clock,
        timeoutMs: 500,
      },
    ),
    /deadline/u,
  )
  assert.ok(signal instanceof AbortSignal)
})

it('refuses to absorb any startup PATCH for a fixture with saved preferences', async () => {
  const session = nativeSession()
  const before = structuredClone(session.evidence.initialPreferences)
  session.evidence.patches.push({
    fields: ['is_engagement_emails_enabled'],
    before,
    after: { ...before, is_engagement_emails_enabled: !before.is_engagement_emails_enabled },
  })
  await assert.rejects(session.run(), /load must not mutate saved preferences/u)
  assert.equal(session.calls.filter(call => call.url.endsWith('/click')).length, 0)
})

for (const phase of ['observation', 'final report']) {
  it(`rejects success when the ${phase} crosses the shared deadline`, async () => {
    const session = nativeSession()
    let clock = 0
    let observing = false
    await assert.rejects(
      session.run({
        timeoutMs: 500,
        now: () => clock,
        sleep: async ms => {
          if (ms === 250 && session.evidence.activations.length === 2) {
            observing = true
            if (phase === 'observation') clock = 501
          }
        },
        readEvidence: async () => {
          if (observing && phase === 'final report') clock = 501
          return structuredClone(session.evidence)
        },
      }),
      /shared deadline/u,
    )
    assert.equal(observing, true)
  })
}

it('uses the applied-route audit when the shared Settings page retains its heading', async () => {
  const session = nativeSession({ retainedHeading: true })
  await session.run()
  const departure = session.calls.findIndex(
    call => call.body?.args?.[0]?.url === 'voucha://my/preferences',
  )
  const returning = session.calls.findLastIndex(
    call => call.body?.args?.[0]?.url === 'voucha://my/notification-settings',
  )
  assert.ok(departure >= 0 && returning > departure)
  assert.equal(
    session.calls.slice(departure + 1, returning).length,
    0,
    'departure uses file audit only, without native snapshots',
  )
})

it('never schedules a negative delay after an evidence read crosses its poll deadline', async () => {
  const session = nativeSession({ noPatch: true })
  let clock = 0
  let crossed = false
  const delays = []
  await assert.rejects(
    session.run({
      now: () => clock,
      readEvidence: async () => {
        if (!crossed && session.calls.at(-1)?.url.endsWith('/click')) {
          clock = 10_045
          crossed = true
        }
        return structuredClone(session.evidence)
      },
      sleep: async ms => {
        delays.push(ms)
        clock += ms
      },
    }),
    /engagement persisted PATCH did not settle/u,
  )
  assert.deepEqual(delays, [])
})

for (const [phase, matches, duration] of [
  ['readiness', call => call.url.endsWith('/element'), 75_001],
  ['mutations', call => /notification-engagement-\d+\/click$/u.test(call.url), 165_001],
  ['departure', call => call.body?.args?.[0]?.url === 'voucha://my/preferences', 10_001],
  [
    'return',
    (call, evidence) =>
      call.body?.args?.[0]?.url === 'voucha://my/notification-settings' &&
      evidence.activations.length === 2,
    10_001,
  ],
]) {
  it(`enforces the ${phase} budget before the shared deadline`, async () => {
    const session = nativeSession()
    let clock = 0
    await assert.rejects(
      assertNotificationControls(
        async (...args) => {
          const response = await session.request(...args)
          if (matches(session.calls.at(-1), session.evidence)) clock += duration
          return response
        },
        'native',
        {
          now: () => clock,
          sleep: async ms => {
            assert.ok(ms > 0)
            clock += ms
          },
          readEvidence: async () => structuredClone(session.evidence),
          expectedAnnouncement: 'Notification settings opened',
          username: 'alice',
        },
      ),
      new RegExp(`${phase} phase exceeded its deadline`, 'u'),
    )
  })
}

it('waits for initial route, delayed applied controls, and return readiness before scoped native calls', async () => {
  const session = nativeSession({ initialDelayReads: 3, uiDelayReads: 3, returnDelayReads: 3 })
  assert.equal((await session.run()).length, 10)
  const globals = session.calls.filter(call => call.url === '/session/native/element')
  assert.deepEqual(
    globals.map(call => call.body.value),
    [
      'auth-session-label',
      sectionWithHeading,
      ...Array.from({ length: 4 }, () => [
        'XCUIElementTypePickerWheel',
        "amType == 'XCUIElementTypeButton' AND label == 'Done'",
      ]).flat(),
      sectionWithHeading,
    ],
  )
  assert.equal(
    session.calls.some(call => call.url.endsWith('/elements') || call.url.endsWith('/displayed')),
    false,
  )
  assert.equal(
    session.calls.filter(call => call.body?.value === 'notification-moderation-schedule').length,
    1,
    'do not repeat the final visibility scan',
  )
})

it('does not send another gesture while persisted controls still reject events', async () => {
  const session = nativeSession({ eventsBlocked: true })
  await assert.rejects(session.run(), /applied notification controls did not settle/u)
  assert.equal(session.evidence.patches.length, 1)
  assert.equal(session.calls.filter(call => call.url.endsWith('/click')).length, 1)
})

it('names the stalled Mac2 command and last completed check', async t => {
  const session = nativeSession()
  const controller = new AbortController()
  const cause = new Error('Mac2 timed out')
  t.mock.method(AbortSignal, 'timeout', () => controller.signal)
  await assert.rejects(
    assertNotificationControls(
      async (...args) => {
        if (args[1].endsWith('/click')) {
          controller.abort(cause)
          args[3].signal.throwIfAborted()
        }
        return session.request(...args)
      },
      'native',
      {
        readEvidence: session.readEvidence,
        expectedAnnouncement: 'Notification settings opened',
        username: 'alice',
      },
    ),
    {
      message: 'notification mutations deadline expired during click after heading-exposed',
      cause,
    },
  )
  assert.equal(session.evidence.patches.length, 0)
})

it('allows the hosted time editor latency without dropping the timezone or return checks', async () => {
  const session = nativeSession()
  // Job 161784337219 up to the timezone lookup, then the remaining requests
  // from job 161781223290. The driver resolves identity in one attribute read.
  const durations = [
    4310,
    2626 + 2677,
    93,
    2829,
    3610,
    2429,
    4203,
    4091,
    1272,
    2873,
    1682,
    4762,
    3585,
    3423,
    1391,
    2677,
    1663,
    4531,
    4146,
    3979,
    2873,
    1591,
    2750,
    1501,
    4577,
    4780,
    3699,
    4966,
    10968,
    6125,
    13081,
    8791,
    6212,
    4989,
    2677,
    1318,
    3646,
    1189,
    3689,
    2860,
    2147,
    2275,
    1916,
    99,
    39,
    2854,
  ]
  let clock = 0
  const checks = await assertNotificationControls(
    async (...args) => {
      const response = await session.request(...args)
      clock += durations[session.calls.length - 1]
      return response
    },
    'native',
    {
      now: () => clock,
      sleep: async ms => {
        clock += ms
      },
      readEvidence: session.readEvidence,
      expectedAnnouncement: 'Notification settings opened',
      username: 'alice',
    },
  )
  assert.equal(session.calls.length, durations.length)
  assert.equal(session.evidence.patches.length, 9)
  assert.equal(checks.length, 10)
  assert.ok(clock < 190_000)
})

it('finishes within the shared session budget at the observed 3-second native call cost', async () => {
  const session = nativeSession()
  let clock = 0
  const checks = await assertNotificationControls(
    async (...args) => {
      const result = await session.request(...args)
      clock += 3000
      return result
    },
    'native',
    {
      now: () => clock,
      sleep: async ms => {
        assert.ok(ms > 0)
        clock += ms
      },
      readEvidence: session.readEvidence,
      expectedAnnouncement: 'Notification settings opened',
      username: 'alice',
    },
  )
  assert.equal(checks.length, 10)
  assert.equal(session.evidence.patches.length, 9)
  assert.ok(clock < 170_000)
  assert.ok(session.calls.length <= 46)
})
