import assert from 'node:assert/strict'
import { assertNotificationControls } from '../dotnet-clients/tooling/catalyst-gui-notification-session.mjs'
import { inputs } from './catalyst-notification-app-fixture.mjs'

const switches = {
  'notification-engagement': 'is_engagement_emails_enabled',
  'notification-moderation': 'is_moderation_emails_enabled',
}
const pickers = {
  'notification-news-digest': ['news_digest_frequency', 'daily', 32],
  'notification-community-digest': ['community_digest_frequency', 'daily', 32],
  'notification-cadence': ['moderation_email_cadence', 'selected_days', -32],
  'notification-timezone': ['moderation_email_timezone', 'Africa/Addis_Ababa'],
}

function assertWheelGesture(control, script, args) {
  if (control === 'notification-timezone') {
    assert.equal(script, 'macos: swipe')
    assert.deepEqual(args, { elementId: 'picker-wheel', direction: 'up' })
  } else {
    assert.equal(script, 'macos: scroll')
    assert.deepEqual(args, { elementId: 'picker-wheel', deltaX: 0, deltaY: pickers[control][2] })
  }
}

export function nativeSession(fault = {}, fixture = {}) {
  let clock = 0
  let sectionGeneration = 0
  let controlSequence = 0
  const controls = new Map()
  let pendingReads = 0
  let departed = false
  let editor = null
  let missingOnce = fault.missingOnce
  let identityLookups = 0
  const calls = []
  const initialPreferences = structuredClone(fixture.preferences ?? inputs.preferences)
  const announcement = fixture.announcement ?? 'Notification settings opened'
  let state = structuredClone(initialPreferences)
  const evidence = {
    schemaVersion: 5,
    notificationRouteActive: false,
    controls: null,
    initialPreferences,
    patches: [],
    activations: [],
    accessibilityDispatches: [],
    pickerEvents: [],
  }

  function applyControls() {
    evidence.controls = {
      preferences: structuredClone(state),
      scheduleVisible: Boolean(fault.hiddenScheduleVisible || state.is_moderation_emails_enabled),
      daysVisible:
        !fault.hiddenSelectedDays &&
        state.is_moderation_emails_enabled &&
        state.moderation_email_cadence === 'selected_days',
      ready: !(fault.eventsBlocked && evidence.patches.length > 0),
    }
    if (sectionGeneration === 2 && fault.staleTimeOnReturn)
      evidence.controls.preferences.moderation_email_time_of_day =
        initialPreferences.moderation_email_time_of_day
  }
  // Synchronous, like the hosted reader in catalyst-gui-preflight.mjs.
  function readEvidence() {
    if (pendingReads > 0 && --pendingReads === 0) applyControls()
    if (
      editor?.control === 'notification-timezone' &&
      editor.scrolled &&
      !editor.accepted &&
      --editor.reads <= 0
    ) {
      const [field, value] = pickers[editor.control]
      evidence.pickerEvents.push({ field, kind: 'wheel-ready', value })
      editor.accepted = true
    }
    return structuredClone(evidence)
  }
  function persist(field, value) {
    if (fault.noPatch) return
    const before = structuredClone(state)
    state = { ...state, [field]: value }
    evidence.patches.push({
      fields: fault.wrongField ? ['unrelated'] : [field],
      before,
      after: structuredClone(state),
    })
    if (fault.corruptUnrelated) evidence.patches.at(-1).after.news_digest_frequency = 'none'
    if (fault.duplicate) evidence.patches.push(structuredClone(evidence.patches.at(-1)))
    evidence.controls.ready = false
    pendingReads = fault.uiDelayReads ?? 0
    if (pendingReads === 0) applyControls()
  }

  function activate() {
    const activationId = ++sectionGeneration
    pendingReads = (activationId === 1 ? fault.initialDelayReads : fault.returnDelayReads) ?? 0
    evidence.notificationRouteActive = true
    evidence.controls = { ready: false }
    if (pendingReads === 0) applyControls()
    evidence.activations.push({ activationId, canonicalPath: '/my/notification-settings' })
    evidence.accessibilityDispatches.push(
      {
        activationId,
        kind: 'focus',
        automationId: 'notification-preferences-heading',
        succeeded: activationId === 1 || !fault.focusFailure,
      },
      {
        activationId,
        kind: 'announcement',
        text: activationId === 2 && fault.wrongAnnouncement ? 'Unrelated' : announcement,
      },
    )
    if (activationId === 2 && fault.duplicateAnnouncement)
      evidence.accessibilityDispatches.push({
        activationId,
        kind: 'announcement',
        text: 'Notifications',
      })
  }

  function movePicker(script, args) {
    assert.ok(Object.hasOwn(pickers, editor?.control))
    assertWheelGesture(editor.control, script, args)
    editor.scrolled = true
    if (editor.control === 'notification-timezone') {
      editor.reads = fault.timezoneSelectionReads ?? 1
      readEvidence()
    }
    if (fault.persistWhileScrolling) persist(...pickers[editor.control].slice(0, 2))
  }

  function confirmPicker() {
    assert.ok(editor?.scrolled)
    const [field, selected] = pickers[editor.control]
    if (
      fault.lostPickerScroll === field ||
      (editor.control === 'notification-timezone' && !editor.accepted)
    ) {
      evidence.pickerEvents.push({ field, kind: 'closed', value: state[field] })
    } else {
      evidence.pickerEvents.push({ field, kind: 'selected', value: selected })
      evidence.pickerEvents.push({ field, kind: 'closed', value: selected })
      persist(field, selected)
    }
    editor = null
    return { value: null }
  }

  const request = async (method, url, body) => {
    calls.push({ method, url, body })
    assert.ok(url.startsWith('/session/native/'))
    const path = url.slice('/session/native'.length)
    if (fault.stale && path.endsWith('/click')) throw new Error('stale element reference')
    if (path === '/element') {
      assert.equal(method, 'POST')
      if (editor) {
        assert.ok(Object.hasOwn(pickers, editor.control))
        if (!editor.scrolled) {
          assert.deepEqual(body, { using: 'class name', value: 'XCUIElementTypePickerWheel' })
          return { value: { ELEMENT: 'picker-wheel' } }
        }
        assert.deepEqual(body, {
          using: 'predicate string',
          value: "amType == 'XCUIElementTypeButton' AND label == 'Done'",
        })
        return { value: { ELEMENT: 'picker-done' } }
      }
      if (body.value === 'auth-session-label') {
        assert.equal(body.using, 'accessibility id')
        assert.equal(sectionGeneration, 0)
        return { value: { ELEMENT: 'identity-' + ++identityLookups } }
      }
      assert.equal(body.using, 'xpath')
      assert.equal(
        body.value,
        "//*[@identifier='notification-preferences-section'][.//*[@identifier='notification-preferences-heading']]",
      )
      assert.equal(evidence.notificationRouteActive, true)
      assert.equal(evidence.controls.ready, true)
      if (missingOnce) {
        missingOnce = false
        return { value: { error: 'no such element', message: 'section loading' } }
      }
      return { value: { ELEMENT: 'section-' + sectionGeneration } }
    }
    if (path === '/element/identity-1/attribute/value' && fault.replaceSessionLabel)
      return { value: { error: 'stale element reference' } }
    if (/^\/element\/identity-\d+\/attribute\/value$/u.test(path))
      return { value: 'Signed in as alice' }
    if (path === '/element/picker-done/click') return confirmPicker()
    const match = /^\/element\/([^/]+)\/(.*)$/u.exec(path)
    if (match) {
      const [, id, command] = match
      assert.equal(evidence.controls.ready, true, 'no native snapshots during transitions')
      if (editor?.control === 'notification-time') {
        assert.equal(id, editor.id)
        assert.equal(command, 'click')
        editor = { control: 'hours' }
        return { value: null }
      }
      assert.equal(editor, null, 'no additional snapshots while an editor is open')
      if (command === 'element') {
        assert.equal(id, 'section-' + sectionGeneration, 'refresh scope after route transitions')
        assert.equal(body.using, 'accessibility id')
        if (body.value === 'notification-moderation-schedule')
          assert.equal(evidence.controls.scheduleVisible, true)
        const reference = body.value + '-' + ++controlSequence
        controls.set(reference, body.value)
        return { value: { ELEMENT: reference } }
      }
      const control = controls.get(id)
      assert.ok(control, 'never reuse a descendant across mutation or layout changes')
      if (control === 'notification-time') {
        assert.equal(command, 'clear')
        controls.clear()
        editor = { control, id }
        return { value: null }
      }
      assert.equal(command, 'click')
      controls.clear()
      if (Object.hasOwn(switches, control)) {
        const field = switches[control]
        persist(field, !state[field])
      } else if (control === 'notification-time-save') {
        persist('moderation_email_time_of_day', '10:00')
      } else if (control === 'notification-day-6') {
        assert.equal(evidence.controls.daysVisible, true)
        persist('moderation_email_days_of_week', [...state.moderation_email_days_of_week, 6])
      } else {
        assert.ok(Object.hasOwn(pickers, control), 'unexpected clicked control')
        editor = { control, scrolled: false }
      }
      return { value: null }
    }
    if (path === '/execute/sync') {
      const args = body.args[0]
      if (['macos: scroll', 'macos: swipe'].includes(body.script)) {
        movePicker(body.script, args)
        return { value: null }
      }
      if (body.script === 'macos: keys') {
        assert.equal(editor?.control, 'hours')
        assert.deepEqual(args.keys, ['1', '0', ':', '0', '0'])
        if (fault.persistWhileTyping) persist('moderation_email_time_of_day', '01:00')
        editor = null
        return { value: null }
      }
      assert.equal(body.script, 'macos: deepLink')
      if (fault.unsupported)
        return { value: { error: 'unknown command', message: 'deepLink unavailable' } }
      if (args.url === 'voucha://my/preferences') {
        if (!fault.noDeparture) {
          evidence.controls.ready = false
          departed = true
          evidence.notificationRouteActive = false
        }
      } else {
        assert.equal(args.url, 'voucha://my/notification-settings')
        assert.ok(sectionGeneration === 0 || departed, 'require departure before reactivation')
        activate()
      }
      return { value: null }
    }
    assert.fail('unexpected protocol request ' + method + ' ' + path)
  }
  return {
    calls,
    evidence,
    request,
    readEvidence,
    run: overrides =>
      assertNotificationControls(request, 'native', {
        readEvidence,
        now: () => clock,
        sleep: async ms => {
          clock += ms
        },
        expectedAnnouncement: announcement,
        username: 'alice',
        ...overrides,
      }),
  }
}
