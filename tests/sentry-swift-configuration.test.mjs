import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import { join, resolve } from 'node:path'
import { describe, it } from 'node:test'

const root = resolve(import.meta.dirname, '..')

describe('Swift Sentry configuration', () => {
  for (const platform of ['iOS', 'macOS']) {
    it(`keeps an empty ${platform} DSN and declares linked crash and performance data`, async () => {
      const project = await readFile(
        join(root, 'swift-clients/apps', platform, 'project.yml'),
        'utf8',
      )
      const info = await readFile(join(root, 'swift-clients/apps', platform, 'Info.plist'), 'utf8')
      const privacy = await readFile(
        join(root, 'swift-clients/apps', platform, 'PrivacyInfo.xcprivacy'),
        'utf8',
      )
      assert.match(project, /VOUCHA_SENTRY_DSN: ''/u)
      assert.match(project, /from: 9\.31\.0/u)
      assert.doesNotMatch(project, /exactVersion:/u)
      assert.match(project, /product: Sentry/u)
      assert.doesNotMatch(project, /sentry-release-dsn/u)
      assert.match(info, /<key>VOUCHA_SENTRY_DSN<\/key>/u)
      for (const key of ['VOUCHA_SENTRY_RELEASE', 'VOUCHA_SENTRY_ENVIRONMENT']) {
        assert.ok(project.includes(`${key}: ''`))
        assert.ok(project.includes(`${key}: '$(${key})'`))
        assert.ok(info.includes(`<key>${key}</key>\n\t<string>$(${key})</string>`))
      }
      for (const dataType of ['CrashData', 'PerformanceData']) {
        const start = privacy.indexOf(`<string>NSPrivacyCollectedDataType${dataType}</string>`)
        assert.notEqual(start, -1)
        const end = privacy.indexOf('</dict>', start)
        assert.notEqual(end, -1)
        const entry = privacy.slice(start, end)
        assert.match(entry, /NSPrivacyCollectedDataTypeLinked<\/key>\s*<true\/>/u)
        assert.match(entry, /NSPrivacyCollectedDataTypeTracking<\/key>\s*<false\/>/u)
      }
    })
  }

  it('pins sentry-cocoa in the generated app package lock', async () => {
    const generator = await readFile(join(root, 'swift-clients/tooling/generate.sh'), 'utf8')
    const pinStart = generator.indexOf('"identity" : "sentry-cocoa",')
    assert.notEqual(pinStart, -1)
    const pin = generator.slice(pinStart, generator.indexOf('"version" : 2', pinStart))
    assert.match(pin, /2f64c77f77514acd01780d1aac86ae75b7fccd04/u)
    assert.match(pin, /"version" : "9\.31\.0"/u)
    const support = await readFile(
      join(root, 'swift-clients/apps/shared-app/SentryAppSupport.swift'),
      'utf8',
    )
    const projection = await readFile(
      join(root, 'swift-clients/apps/shared-app/SentryEventProjection.swift'),
      'utf8',
    )
    assert.match(support, /SentryEventProjection\.accountMarker/u)
    assert.match(projection, /capturedAccountId\(event\)/u)
    assert.match(projection, /voucha\.account/u)
    assert.match(projection, /request\.fragment = nil/u)
    assert.match(projection, /keepsNumericField/u)
    const fields = await readFile(
      join(root, 'swift-clients/core/Sources/VouchaCore/SentryTelemetryFields.swift'),
      'utf8',
    )
    assert.match(fields, /status_code/u)
    assert.match(fields, /request_body_size/u)
    assert.match(fields, /response_body_size/u)
    assert.match(support, /beforeSendSpan/u)
    const spans = await readFile(
      join(root, 'swift-clients/apps/shared-app/SentrySpanProjection.swift'),
      'utf8',
    )
    assert.match(spans, /spanDescription/u)
    assert.match(spans, /removeData\(key:/u)
    assert.match(spans, /scrubField\(key:/u)
    for (const platform of ['iOS', 'macOS']) {
      const app = await readFile(
        join(root, 'swift-clients/apps', platform, 'Sources/VouchaApp.swift'),
        'utf8',
      )
      assert.match(app, /startIfConfigured\(\)[\s\S]*ViewModelFactory\.makeDefault\(\)/u)
    }
    const inventory = await readFile(
      join(root, 'docs/development/apple-privacy-inventory-details.md'),
      'utf8',
    )
    assert.match(inventory, /NSPrivacyCollectedDataTypeCrashData/u)
    assert.match(inventory, /NSPrivacyCollectedDataTypePerformanceData/u)
  })
})
