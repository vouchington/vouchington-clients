const pickerFields = new Set([
  'news_digest_frequency',
  'community_digest_frequency',
  'moderation_email_cadence',
  'moderation_email_timezone',
])

// A moving UIKit wheel can report a new row while MAUI still holds the saved
// selection. Done commits the MAUI source, so wait for its callback first.
export async function waitForPickerSelection(field, state, start, poll, report) {
  if (field !== 'moderation_email_timezone') return undefined
  return poll('timezone wheel selection', async () => {
    const events = (await report()).pickerEvents.slice(start)
    return events.findLast(event => event.field === field && event.kind === 'wheel-ready')?.value
  }, value => typeof value === 'string' && value.length > 0 && value !== state[field])
}

// Preserve the original deadline error if the hosted report cannot be read.
export async function withPickerEvents(error, readEvidence, field, start) {
  if (pickerFields.has(field)) {
    try {
      const latest = await readEvidence()
      const events = latest?.pickerEvents?.slice(start).filter(event => event.field === field)
      if (events) error.message += `; picker events: ${JSON.stringify(events)}`
    } catch {
      // Report the timeout without the diagnostic.
    }
  }
  throw error
}
